"""Install only the credited assets from the last public revision that included them."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
from zipfile import ZipFile

revision = sys.argv[1]
files = {}
for name, source in json.loads(Path("/media-credits.json").read_text(encoding="utf-8")).items():
    files[name] = source["sha256"]
    files.update(source["derivatives"])

objects = json.loads(Path("existing.json").read_text()).get("Contents", [])
present = {item["Key"] for item in objects if item["Size"] > 0}
if f"catalogue/{revision}.ready" in present and all("catalogue" + name in present for name in files):
    print("Using the existing RustFS collection.")
    sys.exit(0)

print("Downloading the media collection...", flush=True)
url = f"https://codeload.github.com/grmxngo/HeritageTrail/zip/{revision}"
subprocess.run(["curl", "-fsSL", "--retry", "3", "-o", "media.zip", url], check=True)
with ZipFile("media.zip") as archive:
    root = archive.namelist()[0] + "backend/src/HeritageTrail.Web/wwwroot"
    for name, expected in files.items():
        path = Path("files" + name)
        if not name.startswith(("/images/", "/videos/")) or ".." in path.parts:
            sys.exit(f"Invalid catalogue path: {name}")
        data = archive.read(root + name)
        if hashlib.sha256(data).hexdigest() != expected:
            sys.exit(f"Media checksum mismatch: {name}")
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
print(f"Verified {len(files)} media files.")
