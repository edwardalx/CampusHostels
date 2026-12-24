#!/usr/bin/env bash
set -euo pipefail

: "${PGDATA:=/var/lib/postgresql/data/pgdata}"
: "${PRIMARY_HOST:=db}"
: "${PRIMARY_PORT:=5432}"
: "${REPLICATION_USER:?REPLICATION_USER must be set}"
: "${REPLICATION_PASSWORD:?REPLICATION_PASSWORD must be set}"
: "${REPLICATION_SLOT:=campushostels_replica}"

mkdir -p "$PGDATA"
chown postgres:postgres "$(dirname "$PGDATA")" "$PGDATA"
chmod 700 "$PGDATA"

if [ ! -s "$PGDATA/PG_VERSION" ]; then
  echo "Replica data directory is empty; cloning from ${PRIMARY_HOST}:${PRIMARY_PORT}..."
  for attempt in $(seq 1 30); do
    if pg_isready -h "$PRIMARY_HOST" -p "$PRIMARY_PORT" >/dev/null 2>&1; then
      break
    fi
    if [ "$attempt" -eq 30 ]; then
      echo "Primary ${PRIMARY_HOST}:${PRIMARY_PORT} did not become ready; aborting replica initialization." >&2
      exit 1
    fi
    sleep 2
  done

  if ! gosu postgres env PGPASSWORD="$REPLICATION_PASSWORD" pg_basebackup \
      -h "$PRIMARY_HOST" -p "$PRIMARY_PORT" -U "$REPLICATION_USER" \
      -D "$PGDATA" -Fp -Xs -P -R -C -S "$REPLICATION_SLOT"; then
    echo "pg_basebackup failed. If the slot already exists on the primary, drop it or choose a new REPLICATION_SLOT." >&2
    exit 1
  fi
fi

exec docker-entrypoint.sh postgres
