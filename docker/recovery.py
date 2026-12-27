"""Offline backup and fresh-project restore for HeritageTrail's Docker Compose volumes."""
import argparse
import csv
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import tarfile
from datetime import datetime, timezone

VOLUMES = ("database", "objects", "keys")
SERVICES = ("web", "api", "storage", "mongo")
HELPER = "mongo:8.0"  # GNU tar, run offline with exactly one volume mounted


def docker(*args, **kwargs):
    return subprocess.run(["docker", *args], check=True, **kwargs)


def output(*args):
    return docker(*args, stdout=subprocess.PIPE).stdout.decode().strip()


def require(ok, reason):
    if not ok:
        raise RuntimeError(reason)


def volumes(project):
    return {name: f"{project}_{name}" for name in VOLUMES}


def check_offline(names):
    for name in names.values():
        require(not output("ps", "-q", "--filter", f"volume={name}"), f"{name} is still in use")


def helper(volume, *args, writable=False, **kwargs):
    mount = f"type=volume,src={volume},dst=/snapshot,volume-nocopy"
    if not writable:
        mount += ",readonly"
    docker("run", "--rm", "-i", "--network", "none", "--mount", mount,
           "--workdir", "/snapshot", "--entrypoint", args[0], HELPER, *args[1:], **kwargs)


def private_directory(path):
    require(not path.is_relative_to(Path(__file__).resolve().parents[1]), "Keep private backups outside the repository")
    path.mkdir(mode=0o700, parents=True, exist_ok=False)
    if os.name == "nt":
        row = subprocess.check_output(["whoami", "/user", "/fo", "csv", "/nh"])
        sid = next(csv.reader([row.decode(errors="replace").strip()]))[-1]
        require(re.fullmatch(r"S-[0-9-]+", sid), "No Windows account SID")
        subprocess.run(["icacls", str(path), "/inheritance:r", "/grant:r", f"*{sid}:(OI)(CI)F"],
                       check=True, stdout=subprocess.DEVNULL)


def digest(file):
    with file.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def compare(volume, file):
    with file.open("rb") as stream:
        helper(volume, "tar", "--compare", "--numeric-owner", "-zf", "-", stdin=stream)


def backup(project, path):
    names = volumes(project)
    ids = {}
    images = {}
    mounts = set()
    for service in SERVICES:
        cid = output("ps", "-q", "--filter", f"name=^/{project}-{service}-1$",
                     "--filter", f"label=com.docker.compose.project={project}",
                     "--filter", f"label=com.docker.compose.service={service}")
        require(len(cid.splitlines()) == 1, f"Expected running {project}-{service}-1")
        require(output("inspect", "-f", "{{.State.Health.Status}}", cid) == "healthy",
                f"{service} must be healthy before the planned stop")
        ids[service] = cid
        images[service] = output("inspect", "-f", "{{.Image}}", cid)
        mounts.update(x["Name"] for x in json.loads(output("inspect", "-f", "{{json .Mounts}}", cid))
                      if x["Type"] == "volume")
    require(set(names.values()) <= mounts, "Unexpected volume mapping")
    for volume in names.values():
        users = set(output("ps", "-q", "--filter", f"volume={volume}").splitlines())
        require(users <= set(ids.values()), f"Other writers have mounted {volume}")
    docker("image", "inspect", HELPER, stdout=subprocess.DEVNULL)
    private_directory(path)
    hashes = {}
    print("Stopping writers, then both data services.", flush=True)
    try:
        docker("stop", "-t", "90", ids["web"], ids["api"], stdout=subprocess.DEVNULL)
        docker("stop", "-t", "90", ids["storage"], ids["mongo"], stdout=subprocess.DEVNULL)
        check_offline(names)
        for service, cid in ids.items():
            code = output("inspect", "-f", "{{.State.ExitCode}}", cid)
            require(code in (("0",) if service == "mongo" else ("0", "143")), f"Unclean stop of {service}: {code}")
        for name, volume in names.items():
            file = path / (name + ".tar.gz")
            with file.open("xb") as stream:
                helper(volume, "tar", "--numeric-owner", "--sparse", "-czf", "-", ".", stdout=stream)
                os.fsync(stream.fileno())
            compare(volume, file)
            hashes[name] = digest(file)
            print(f"Compared {name} with stopped volume", flush=True)
        check_offline(names)
        manifest = {"version": 2, "source": project, "created": datetime.now(timezone.utc).isoformat(),
                    "images": images, "sha256": hashes}
        tmp = path / "manifest.tmp"
        tmp.write_text(json.dumps(manifest, indent=2), encoding="utf8")
        tmp.replace(path / "manifest.json")
    finally:
        # Restart the original container IDs. Never rebuild, migrate or run storage-init here.
        for service in reversed(SERVICES):
            docker("start", ids[service], stdout=subprocess.DEVNULL)
            for _ in range(90):
                status = output("inspect", "-f", "{{.State.Health.Status}}", ids[service])
                if status == "healthy":
                    break
                time.sleep(1)
            else:
                print(f"Warning: check {service} health", file=sys.stderr)
        require(all(output("inspect", "-f", "{{.State.Health.Status}}", cid) == "healthy"
                    for cid in ids.values()), "Source restart requires attention")
    print("Snapshot complete. Source healthy. Store securely off this machine.")


def verify(path):
    manifest = json.loads((path / "manifest.json").read_text(encoding="utf8"))
    require(manifest["version"] == 2 and set(manifest["sha256"]) == set(VOLUMES), "Expected a three-volume snapshot. Restore older backups with the matching release.")
    for name, expected in manifest["sha256"].items():
        file = path / (name + ".tar.gz")
        require(digest(file) == expected, f"Checksum mismatch in {name}")
        with tarfile.open(file, "r:gz") as archive:
            for entry in archive:
                require((entry.isfile() or entry.isdir()) and not entry.name.startswith("/")
                        and ".." not in entry.name.split("/"), f"Unsafe entry in {name}")
    print("All three archives passed integrity checks.", flush=True)
    return manifest


def restore(project, path):
    manifest = verify(path)
    names = volumes(project)
    require(project != manifest["source"], "Refusing to restore over source project")
    require(not output("ps", "-aq", "--filter", f"label=com.docker.compose.project={project}"),
            "Target already has containers")
    require(not output("volume", "ls", "-q", "--filter", f"label=com.docker.compose.project={project}"),
            "Target already has volumes")
    require(not set(names.values()).intersection(output("volume", "ls", "-q").splitlines()), "Volume name occupied")
    docker("image", "inspect", HELPER, stdout=subprocess.DEVNULL)
    for name, volume in names.items():
        docker("volume", "create", "--label", f"com.docker.compose.project={project}", "--label",
               f"com.docker.compose.volume={name}", volume, stdout=subprocess.DEVNULL)
        check_offline({name: volume})
        helper(volume, "sh", "-ec", 'test -z "$(ls -A)"')
        file = path / (name + ".tar.gz")
        with file.open("rb") as stream:
            helper(volume, "tar", "--overwrite-dir", "--numeric-owner", "-xzpf", "-", stdin=stream, writable=True)
        compare(volume, file)
        print(f"Restored and compared {name}", flush=True)
    print(f"Verified {project}. Volumes remain offline. Check ports, origins and mail settings before startup.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("backup", "verify", "restore"))
    parser.add_argument("directory", type=Path)
    parser.add_argument("--project")
    args = parser.parse_args()
    folder = args.directory.resolve()
    try:
        if args.action == "verify":
            verify(folder)
        else:
            require(re.fullmatch(r"[a-z0-9][a-z0-9_-]*", args.project or ""), "Specify --project explicitly")
            (backup if args.action == "backup" else restore)(args.project, folder)
    except (RuntimeError, OSError, ValueError, KeyError, tarfile.TarError, subprocess.CalledProcessError) as exc:
        sys.exit(f"Recovery operation failed: {exc}")
