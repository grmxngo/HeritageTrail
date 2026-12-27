# HeritageTrail recovery runbook

These instructions cover the Linux containers in this Compose project, one API, MongoDB 8.0 and RustFS 1.0.7. Run commands from the project root. Use Docker Compose v2.24.4 or newer for the drill's port overrides, and Python 3.11 or newer. On Linux use `python3` if needed.

## Take a consistent snapshot

Schedule downtime. Stop external writers and wait for current staff uploads and mail requests to finish. Keep the Docker engine running. Use a new directory outside the repository each time.

```powershell
$snapshot = Join-Path $HOME ("HeritageTrail-Backups/" + (Get-Date -Format "yyyyMMdd-HHmmss"))
$source = docker compose config --format json | ConvertFrom-Json | Select-Object -ExpandProperty name
if (!$source -or $LASTEXITCODE) { throw "Cannot identify Compose project" }
docker compose ps
Write-Host "Snapshot will stop and restart $source. Check its name and ports before the next command."
python docker/recovery.py backup $snapshot --project $source
if ($LASTEXITCODE) { throw "Backup failed. Check the source services." }
python docker/recovery.py verify $snapshot
docker compose ps
```

The tool checks the four running services and volume mounts, stops the web and API writers, then shuts down storage and MongoDB. It copies the following volumes while they are offline. It compares each archive with its stopped volume, records SHA-256 checksums and Docker image IDs, then restarts the original containers in dependency order. A backup is incomplete until the final manifest exists and verification succeeds. A failed backup attempts to restart the original containers. If the machine stopped mid-copy, check Docker and start the original containers in the order MongoDB, storage, API, web. Do not restore from a partial directory.

| Volume | What would be lost without it |
| --- | --- |
| database | Users and password hashes, catalogue, registrations, messages, indexes, replica state and queued cleanup work |
| objects | RustFS bucket data, catalogue media, staff uploads and storage metadata |
| keys | Application data protection keys, existing sessions |

Keep HT_S3_SECRET in your private environment separately. Use the same value for restore. Older four-volume backups require the matching version of this tool and Compose file.

Storage logs, Gmail settings, application source and Docker images are separate. Retain the matching source or delivery package, configuration and exact image versions. The tool records image IDs for comparison. It does not download or pin them on restore. Check IDs with `docker image inspect --format '{{.Id}}' mongo:8.0` and the equivalent for each service. Restore physical database files with compatible versions. Keep the original single member hostname `mongo:27017`, database name and bucket. New uploads use `/images/uploads/` through the API. For older uploads or pending jobs with absolute URLs, also preserve the original `HT_S3_PUBLIC` until those records have been retired.

**Private data.** The snapshot contains personal data and keys. The script removes inherited permissions and grants the current account access on Windows. System and administrator access can remain. On Unix it creates the directory with owner-only permissions. It does not encrypt the archives. Keep an encrypted copy off the host under separate access control. Never include the archives in coursework, a repository, email or test evidence. Verify only trusted backups. An unsigned checksum detects accidental corruption but cannot authenticate an archive if somebody replaces the manifest too.

## Upgrade from the standalone release

Take the snapshot first. Never run the old API alongside the new version. Keep the database volume. The Mongo health probe initializes a replica set only when the node has no configuration, then waits for a writable primary. Existing content is preserved. The new application creates `catalogueWrites` and `assetDeletions`. To upgrade an existing stack whose storage is already initialized, run each command only if the preceding command succeeded.

```powershell
docker compose build
docker compose stop web api
docker compose up -d --no-deps --wait mongo storage
docker compose exec -T mongo mongosh --quiet --eval 'print(db.hello().setName,db.hello().isWritablePrimary)'
docker compose up -d --no-deps --no-build --wait api
docker compose up -d --no-deps --no-build --wait web
docker compose ps
```

Expect `heritage true`. Single member operation supports transactions with no failover. Never try to fix a bad upgrade by dropping volumes or resetting the replica set. Restore the pre-upgrade snapshot under a fresh project using the matching application and configuration if rollback is necessary. Preserve subsequent writes separately before any cutover.

## Restore safely

The restore command rejects the source name, an occupied project, and existing target volumes. It verifies all three archives before allocation, restores numeric ownership and permissions, then compares every archive against its new volume. On interruption, keep partially restored volumes offline. Retry with a new empty name. Never attach a partially restored database to the live API.

Use an isolated Docker host or stop the source to free the original ports. Keep mail disabled on the restored copy. For a same-host drill the original service must be stopped before starting the copy. Keep one authoritative writer. For a delivery package, load the matching images first, including mongo:8.0 as the offline archive helper. The commands below keep the image prefix from the source manifest even when the target project has a different name. Run them from the original package folder.

```powershell
$target = "htrestore" + (Get-Date -Format "yyyyMMddHHmmss")
$env:HT_MAIL_FILE = Join-Path $HOME ("HeritageTrail-Backups/no-mail-" + [guid]::NewGuid())
if (!(Test-Path -LiteralPath './docker/Dockerfile.api') -and !$env:HT_IMAGE_PREFIX) {
    $env:HT_IMAGE_PREFIX = (docker compose config --format json | ConvertFrom-Json).name
}
python docker/recovery.py restore $snapshot --project $target
if ($LASTEXITCODE) { throw "Restore failed. Do not start this project." }
if (Test-Path -LiteralPath './docker/Dockerfile.api') {
    docker compose -p $target build
    if ($LASTEXITCODE) { throw "Build failed" }
}
docker compose -p $target up --no-build --no-deps -d --wait mongo storage
docker compose -p $target exec -T mongo mongosh --quiet heritagetrail --eval 'for (const n of db.getCollectionNames().sort()) print(n,db.getCollection(n).countDocuments({}))'
docker compose -p $target up --no-build --no-deps -d --wait api
docker compose -p $target up --no-build --no-deps -d --wait web
docker compose -p $target ps
```

Stop immediately on any nonzero exit. Check the target name in every command. Use a fresh terminal for ordinary work so the mail override stays local to the drill. This startup skips the catalogue importer. Compare the source record IDs, indexes and media files captured at the backup point, then verify sign-in, the saved programme, a staff reply or member question and an actual uploaded photograph. Verify one new upload on the restored copy. Confirm `/healthz` on the API and `/events` on the website. Switching traffic to a snapshot discards later changes unless they are reconciled first. A snapshot is not per-record undo.

## Check the cleanup queue

The dashboard shows pending physical removals. For counts without exposing member data or URLs, run

```powershell
docker compose exec -T mongo mongosh --quiet heritagetrail --eval 'print("active uploads or abandoned stages",db.assetDeletions.countDocuments({Staged:true}),"pending removal",db.assetDeletions.countDocuments({Staged:false}),"retried",db.assetDeletions.countDocuments({Attempts:{$gt:1}}))'
docker compose logs --tail 80 api
```

Published files disappear from the staging queue in the same transaction as publication. Unpublished stages become eligible after one hour. A failed removal is eligible again after 30 seconds and the worker polls every ten seconds. Check storage health, public origin, authenticated list and delete permissions, and the HT_S3_SECRET setting if the count persists. Do not clear the queue manually. An old raw URL may work while removal is pending. The worker does not invalidate browser or CDN caches.

## Reproduce the failure drill

Run `npm ci` in `frontend`, then use `npx playwright install chromium`, an installed Chrome channel or `CHROME_PATH`. Return to the project root. Run `node frontend/tests/recovery.mjs`. The script uses new random Compose project names, disables private mail settings and needs free loopback ports 24200, 26382 and 30200. It builds the source with internet access, stops storage during deletion, forces an API process exit, tests automatic retry, corrupts a temporary archive, and restores a populated snapshot with the original stack offline. It compares documents and indexes before API startup and checks the restored files without the catalogue importer. It removes its disposable projects at the end. It never takes a backup of the ordinary project. Keep a separate real backup.
