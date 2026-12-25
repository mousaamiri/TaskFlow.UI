#!/usr/bin/env bash
# Reproducibly fetch the TaskFlow backend into .deps/TaskFlow (outside Git and build context).
# - TASKFLOW_SOURCE: use that path read-only, clone nothing.
# - TASKFLOW_REF:    commit/tag to check out (default: verified baseline).
# An existing checkout is never reset, cleaned or switched.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
DEST="${1:-$REPO_ROOT/.deps/TaskFlow}"
REF="${TASKFLOW_REF:-4719b4bbe6a1cfff28fbd4e00d8bd1a8e9fb0df2}"
REPO_URL="https://github.com/mousaamiri/TaskFlow.git"

if [[ -n "${TASKFLOW_SOURCE:-}" ]]; then
  if [[ ! -d "$TASKFLOW_SOURCE" ]]; then
    echo "TASKFLOW_SOURCE was set but does not exist: $TASKFLOW_SOURCE" >&2
    exit 1
  fi
  echo "Using TASKFLOW_SOURCE read-only: $TASKFLOW_SOURCE"
  echo "No clone, reset or checkout was performed."
  exit 0
fi

if [[ -e "$DEST" ]]; then
  if [[ ! -d "$DEST/.git" ]]; then
    echo "Destination exists but is not a git checkout: $DEST. Refusing to overwrite." >&2
    exit 1
  fi
  HEAD="$(git -c safe.directory="$DEST" -C "$DEST" rev-parse HEAD 2>/dev/null || true)"
  if [[ "$HEAD" == "$REF" ]]; then
    echo "TaskFlow already present at $REF in $DEST."
    exit 0
  fi
  echo "Existing checkout at $DEST is at '$HEAD', expected '$REF'." >&2
  echo "This script will not reset, clean or switch an existing checkout." >&2
  echo "Either set TASKFLOW_REF=$HEAD, or remove that folder yourself and re-run." >&2
  exit 1
fi

command -v git >/dev/null 2>&1 || { echo "git is required to fetch the TaskFlow backend." >&2; exit 1; }

echo "Cloning $REPO_URL into $DEST ..."
git clone --no-checkout "$REPO_URL" "$DEST"
git -c safe.directory="$DEST" -C "$DEST" fetch --depth 1 origin "$REF"
git -c safe.directory="$DEST" -C "$DEST" checkout --detach "$REF"

HEAD="$(git -c safe.directory="$DEST" -C "$DEST" rev-parse HEAD)"
if [[ "$HEAD" != "$REF" ]]; then
  echo "Checkout ended at '$HEAD', expected '$REF'." >&2
  exit 1
fi
echo "TaskFlow backend ready at $REF in $DEST."
