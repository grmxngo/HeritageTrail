"""Verify the credited files from the pinned media release before uploading them."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
from zipfile import ZipFile

release = sys.argv[1]
files = {}
for name, source in json.loads(Path("/media-credits.json").read_text(encoding="utf-8")).items():
    files[name] = source["sha256"]
    files.update(source["derivatives"])

objects = json.loads(Path("existing.json").read_text()).get("Contents", [])
present = {item["Key"] for item in objects if item["Size"] > 0}
if f"catalogue/{release}.ready" in present and all("catalogue" + name in present for name in files):
    print("Using the existing RustFS collection.")
    sys.exit(0)

url = f"https://github.com/grmxngo/HeritageTrail/releases/download/{release}/heritagetrail-{release}.zip"
# The submission bundles the archive in the existing read-only /init mount.
bundle = Path(f"/init/{release}.zip")
if not bundle.exists():
    bundle = Path(f"/{release}.zip")
if not bundle.is_file():
    print("Downloading the media collection...", flush=True)
    bundle = Path("media.zip")
    subprocess.run(["curl", "-fsSL", "--retry", "3", "-o", str(bundle), url], check=True)
with ZipFile(bundle) as archive:
    for name, expected in files.items():
        path = Path("files" + name)
        if not name.startswith(("/images/", "/videos/")) or ".." in path.parts:
            sys.exit(f"Invalid catalogue path: {name}")
        data = archive.read(name[1:])
        if hashlib.sha256(data).hexdigest() != expected:
            sys.exit(f"Media checksum mismatch: {name}")
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
print(f"Verified {len(files)} media files.")
