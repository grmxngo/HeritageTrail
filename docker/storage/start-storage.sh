#!/bin/sh
set -eu

# The storage container owns this volume. Its two clients mount it read-only.
key=/home/rustfs/secret
if [ ! -s "$key" ]; then
  umask 077
  od -An -N32 -tx1 /dev/urandom | tr -d ' \n' > "$key.tmp"
  [ "$(wc -c < "$key.tmp")" -eq 64 ]
  chmod 444 "$key.tmp"
  mv "$key.tmp" "$key"
fi
RUSTFS_SECRET_KEY=$(cat "$key")
export RUSTFS_SECRET_KEY
exec /etc/rustfs/entrypoint.sh rustfs
