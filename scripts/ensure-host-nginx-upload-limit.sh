#!/usr/bin/env bash
# Keeps the host Nginx (the Ubuntu TLS terminator in front of the Docker Nginx) able to accept
# phone photo uploads. Nginx defaults to a 1 MB request body, which answers 413 before the
# Docker Nginx or image server sees the file. The HTTPS vhosts therefore need the same 15 MB
# limit as the Docker Nginx's /image-service/ location.
#
# Idempotent: safe to run on every deploy. Changed files are backed up outside sites-enabled
# and restored if `nginx -t` fails.
set -euo pipefail

LIMIT="${UPLOAD_CLIENT_MAX_BODY_SIZE:-15m}"
SITES_ENABLED="${NGINX_SITES_ENABLED:-/etc/nginx/sites-enabled}"
BACKUP_DIR="${NGINX_BACKUP_DIR:-/etc/nginx/.campushostels-nginx-backups}"
HOSTNAMES=(campushostels.duckdns.org hostel.eobdigital.duckdns.org)

if [[ ${EUID} -ne 0 ]]; then
    echo "Run as root: sudo $0" >&2
    exit 1
fi
if ! command -v python3 >/dev/null 2>&1; then
    echo "python3 is required on the host to patch the Nginx site files safely." >&2
    exit 1
fi

mapfile -t targets < <(
    for link in "$SITES_ENABLED"/*; do
        [[ -e "$link" ]] || continue
        case "$link" in
            *.bak|*.bak.*) continue ;;
        esac
        for hostname in "${HOSTNAMES[@]}"; do
            if awk -v host="$hostname" '
                /^[[:space:]]*server_name[[:space:]]/ {
                    for (i = 2; i <= NF; i++) {
                        token = $i
                        sub(/;.*/, "", token)
                        if (token == host) found = 1
                    }
                }
                END { exit found ? 0 : 1 }
            ' "$link"; then
                resolved="$(readlink -f "$link")"
                case "$resolved" in
                    *.bak|*.bak.*) ;;
                    *) printf '%s\n' "$resolved" ;;
                esac
                break
            fi
        done
    done | sort -u
)

if [[ ${#targets[@]} -eq 0 ]]; then
    echo "No enabled Nginx sites found for: ${HOSTNAMES[*]} in $SITES_ENABLED" >&2
    exit 1
fi

timestamp="$(date +%Y%m%d%H%M%S)"
originals=()
changed=0

backup_path_for() {
    printf '%s/%s.%s.bak' "$BACKUP_DIR" "$(printf '%s' "$1" | tr '/' '_')" "$timestamp"
}

restore_backups() {
    local file
    for file in ${originals[@]+"${originals[@]}"}; do
        cp -p "$(backup_path_for "$file")" "$file"
    done
}

for file in "${targets[@]}"; do
    mkdir -p "$BACKUP_DIR"
    backup="$(backup_path_for "$file")"
    cp -p "$file" "$backup"

    result="$(python3 - "$file" "$LIMIT" "${HOSTNAMES[@]}" <<'PY'
import re
import sys

path, limit, *hostnames = sys.argv[1:]
with open(path, 'r', encoding='utf-8') as fh:
    lines = fh.readlines()


def is_https_listen(line):
    return re.match(r'^\s*listen\s+[^;]*\b443\b', line) is not None


def has_server_name(block, names):
    for line in block:
        match = re.match(r'^\s*server_name\s+([^;]*);', line)
        if match and any(token in names for token in match.group(1).split()):
            return True
    return False


# Find top-level server { ... } blocks; nested braces (location, if) are balanced inside them.
blocks = []
depth = 0
start = None
for idx, line in enumerate(lines):
    if depth == 0 and re.match(r'^\s*server\s*\{', line):
        start = idx
    depth += line.count('{') - line.count('}')
    if start is not None and depth == 0:
        blocks.append((start, idx + 1))
        start = None

changed = False
result = []
cursor = 0
for block_start, block_end in blocks:
    block = lines[block_start:block_end]
    if any(is_https_listen(line) for line in block) and has_server_name(block, hostnames):
        patched = []
        has_directive = False
        for line in block:
            match = re.match(r'^(\s*)client_max_body_size\s+([^;]+);\s*$', line)
            if match:
                has_directive = True
                if match.group(2) != limit:
                    line = f"{match.group(1)}client_max_body_size {limit};\n"
                    changed = True
            patched.append(line)
        if not has_directive:
            open_index = next((i for i, line in enumerate(patched) if '{' in line), 0)
            patched.insert(open_index + 1, f"    client_max_body_size {limit};\n")
            changed = True
        block = patched
    result.extend(lines[cursor:block_start])
    result.extend(block)
    cursor = block_end
result.extend(lines[cursor:])

if changed:
    with open(path, 'w', encoding='utf-8') as fh:
        fh.writelines(result)
    print('changed')
else:
    print('unchanged')
PY
)"

    if [[ "$result" == "changed" ]]; then
        originals+=("$file")
        changed=1
        echo "Updated $file (client_max_body_size $LIMIT; backup: $backup)"
    else
        rm -f "$backup"
        echo "$file already sets client_max_body_size $LIMIT"
    fi
done

if [[ $changed -eq 0 ]]; then
    exit 0
fi

if ! nginx -t; then
    echo "nginx -t failed; restoring the previous host Nginx files." >&2
    restore_backups
    exit 1
fi

if command -v systemctl >/dev/null 2>&1 && systemctl is-active --quiet nginx; then
    systemctl reload nginx
else
    nginx -s reload
fi
echo "Host Nginx reloaded with client_max_body_size $LIMIT."
