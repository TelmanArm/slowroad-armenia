#!/usr/bin/env bash
# Runs on EC2 as root via SSM Run Command (see cd.yml). CI passes IMAGE, SHA, GHCR_USER and GHCR_TOKEN.
set -euo pipefail

cd /opt/slowroad
source ./preflight.sh
require_pgdata

# Compose fills ${IMAGE}:${SHA} from these.
export IMAGE SHA

# Remember the running image so a failed deploy can go back to it.
PREV_IMAGE=$(docker inspect -f '{{.Config.Image}}' slowroad 2>/dev/null || true)

# Pull the new app image first, so a failed pull stops the deploy before the db changes.
echo "$GHCR_TOKEN" | docker login ghcr.io -u "$GHCR_USER" --password-stdin
docker compose -f docker-compose.prod.yml pull app
docker logout ghcr.io

bash ./backup.sh deploy

# Apply migrations.
docker compose -f docker-compose.prod.yml exec -T db \
  sh -c 'psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"' < migrate.sql

# Recreate changed containers only; the db keeps running.
if ! docker compose -f docker-compose.prod.yml up -d --wait --wait-timeout 120; then
  echo "Deploy failed, rolling back to $PREV_IMAGE." >&2
  [ -n "$PREV_IMAGE" ] && SHA=${PREV_IMAGE##*:} docker compose -f docker-compose.prod.yml up -d
  # Fail anyway so CD turns red.
  exit 1
fi

# Free disk space: drop unused images older than 7 days. Images of running containers are kept.
docker image prune -af --filter "until=168h"
