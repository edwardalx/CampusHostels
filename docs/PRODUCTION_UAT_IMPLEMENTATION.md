# Production and UAT Environment Setup

## Goal

Keep the current CampusHostels deployment as UAT at `campushostels.duckdns.org` and add a separate production deployment for RentIn:

- Production app: `rentin.eobnetwork.com` on `eobnetwork.com`, which is registered and managed at Cloudflare and proxied through Cloudflare to the origin server.
- Legacy production hostname: `hostel.eobdigital.duckdns.org` (the temporary DuckDNS host used before the cutover) is kept as a permanent 301 redirect to `rentin.eobnetwork.com`.
- Other apps can use their own subdomains under `eobnetwork.com`.
- UAT remains on `campushostels.duckdns.org`.
- Production starts with a new, empty PostgreSQL database.
- Production database files live on the server's internal ext4 disk.
- Production images initially use a new 100 GB ext4 image file on the 1.8 TB disk. This is temporary single-disk storage, not RAID.
- Later, migrate images to a real local RAID1 array after two dedicated block devices are available.

This is an implementation plan, not an instruction to run the disk commands now. Do not format or repartition existing devices without a separate backup and explicit approval.

## Domain plan

Production runs on `eobnetwork.com`, registered and managed at Cloudflare:

- Canonical production hostname: `rentin.eobnetwork.com`, proxied (orange cloud) through Cloudflare to the host Nginx on the server.
- Legacy production hostname: `hostel.eobdigital.duckdns.org` — kept only as a 301 redirect to `rentin.eobnetwork.com` (`nginx/production.conf`); remove it when it is no longer needed.
- Other apps can use their own subdomains, such as `shop.eobnetwork.com`, if needed.
- UAT stays on `campushostels.duckdns.org` and is never the production origin.

The earlier `eobdigital.com` placeholder domain is no longer planned for use.

## Current server facts

From the supplied Ubuntu disk and Docker output:

- The internal disk is about 119 GB. Its ext4 root filesystem currently has about 70 GB available; it is a candidate for the initially empty production database, with free-space monitoring required.
- `sdb` is one approximately 1.8 TB disk. Its existing HFS+ and exFAT partitions contain data; `/mnt/both` is the exFAT partition with about 750 GB available at the time checked.
- `/mnt/media` is an ext4 loop filesystem backed by `/mnt/both/media.img`. That existing 100 GB image is used elsewhere and must not be reused.
- The production image file must therefore have a new, unique name, such as `/mnt/both/campushostels-prod-images.img`.
- Host Nginx listens on ports 80 and 443. The current Docker Nginx is separately bound to `127.0.0.1:8085`.
- The existing Compose project is named `campushostels` and has its current named volumes, including `campushostels_postgres_data`, `campushostels_mssql_data`, and `campushostels_image_data`. Keep this project and its volumes unchanged for UAT.
- Other Compose projects and Docker volumes are active on the same host. Do not run broad Docker prune/volume-cleanup commands; manage only the selected environment's Compose project.
- The UAT container listing shows PostgreSQL `5432` and MSSQL `1433` published on all interfaces. The production Compose file does not publish either database port. Review restricting UAT database ports after confirming no external clients depend on them.

The temporary 100 GB image will be an ext4 filesystem stored as a file on the same physical `sdb` disk. It provides a separate filesystem and capacity limit, but it does not protect against that disk failing. The exFAT host filesystem is also less suitable for production than a native ext4 partition.

## Phase 1: Production hostnames

Production originally ran on a temporary DuckDNS hostname and now uses `rentin.eobnetwork.com` through Cloudflare. The temporary hostname is kept only as a redirect:

1. `campushostels.duckdns.org` (UAT) and its DNS updater are unchanged. Keep the DuckDNS update token private.
2. `hostel.eobdigital.duckdns.org` still resolves to the server; its host Nginx vhost keeps proxying to `127.0.0.1:8086`, where [nginx/production.conf](../nginx/production.conf) answers with a 301 to `https://rentin.eobnetwork.com`.

## Cloudflare production domain: `rentin.eobnetwork.com`

`eobnetwork.com` is registered and managed at Cloudflare; production is served from `rentin.eobnetwork.com`. Cloudflare configuration:

1. Registrar/DNS account: enable 2FA and auto-renew on `eobnetwork.com`. Never share registrar or Cloudflare credentials.
2. DNS: create a proxied (orange cloud) `A` record `rentin` pointing at the server's public IP (add a proxied `AAAA` only if the server has public IPv6). Never publish the private LAN address (`192.168.0.72`). [rentin.eobnetwork.com.zone](./rentin.eobnetwork.com.zone) is a ready-to-import BIND zone file (DNS → Records → Import and Export → Import DNS records) that carries `cf_tags=cf-proxied:true` so the record is proxied regardless of the import checkbox.
3. SSL/TLS mode: **Full (strict)**. Do not use Flexible; Cloudflare must reach an HTTPS origin whose certificate matches `rentin.eobnetwork.com`.
4. Edge features: enable **Always Use HTTPS**. Do not add a "Cache Everything" page rule or cache rule for `/api/`, `/admin/`, `/logs/`, or `/image-service/` uploads — leave those uncached (Cloudflare does not cache them by default).
5. Origin certificate: generate a **Cloudflare Origin Certificate** (SSL/TLS → Origin Server) covering `rentin.eobnetwork.com` (and `*.eobnetwork.com` if other apps will share this origin), install it on the host Nginx (for example `/etc/ssl/cloudflare/rentin.eobnetwork.com.pem` and `.key`, mode `600`), and reload Nginx. Origin certificates are only trusted by Cloudflare, so restrict host ports 80/443 to Cloudflare's published IP ranges in the firewall where possible instead of exposing the origin to the whole internet.
6. Legacy host: keep the `hostel.eobdigital.duckdns.org` host Nginx vhost and its certificate until the redirect has been verified; the Docker Nginx redirects it to the canonical host (see Phase 5).

After any change to the production hostname, update `.env.prod` on the server (keys in [.env.prod.example](../.env.prod.example)):

- `DJANGO_ALLOWED_HOSTS=rentin.eobnetwork.com`
- `DJANGO_CSRF_TRUSTED_ORIGINS=https://rentin.eobnetwork.com`
- `AllowedOrigins__0=https://rentin.eobnetwork.com`
- `App__BaseUrl=https://rentin.eobnetwork.com`
- `VITE_IMAGE_BASE_URL=https://rentin.eobnetwork.com/image-service` (frontend build arg — requires an image rebuild)
- `ImagePublicBaseUrl=https://rentin.eobnetwork.com/image-service/campus-hostels`

Image URLs already stored in the database are absolute and keep pointing at the host that created them; new uploads use `ImagePublicBaseUrl`.

Also update anything outside the repository that embeds the production URL:

- Paystack dashboard callback/webhook URL, if it is configured there rather than in `.env.prod`.
- Google OAuth authorised JavaScript origins / redirect URIs, if Google sign-in is enabled.
- Email templates or DNS records (SPF/DKIM) that still reference the old hostname.

Test `https://rentin.eobnetwork.com` end-to-end (site, API, Django admin, login, image upload/download, payment callbacks, emails, `/logs/`) and confirm `https://hostel.eobdigital.duckdns.org/...` returns a 301 to the canonical host before retiring the old hostname.

## Phase 2: Prepare temporary production image storage

The existing `/mnt/media` is already used elsewhere. Create a different image file so the existing application and UAT data remain untouched.

Before creating it, verify `/mnt/both` still has at least 110 GB free and that this exact filename does not exist:

```bash
df -hT /mnt/both
sudo test ! -e /mnt/both/campushostels-prod-images.img
```

After confirming the checks, allocate a full 100 GiB file. This writes roughly 100 GiB and may take time:

```bash
sudo dd if=/dev/zero \
  of=/mnt/both/campushostels-prod-images.img \
  bs=1M count=102400 status=progress conv=fsync
```

Format **only the newly created image file**, never `/dev/sdb` or an existing partition:

```bash
sudo mkfs.ext4 -F -L campushostels-prod-images \
  /mnt/both/campushostels-prod-images.img
sudo install -d -m 0750 /mnt/campushostels-prod-images
sudo mount -o loop /mnt/both/campushostels-prod-images.img \
  /mnt/campushostels-prod-images
findmnt /mnt/campushostels-prod-images
df -hT /mnt/campushostels-prod-images
```

After verifying the mount, add a persistent `/etc/fstab` entry that waits for `/mnt/both` to be mounted:

```fstab
/mnt/both/campushostels-prod-images.img /mnt/campushostels-prod-images ext4 loop,nofail,x-systemd.requires-mounts-for=/mnt/both 0 2
```

Then test it with `sudo mount -a` and `findmnt`. Do not continue if the file, mount, or available capacity is unexpected. Before using it in Docker, set directory ownership/permissions to match the image-server container's actual runtime user.

## Phase 3: Create a separate production Compose project

The separate [docker-compose.prod.yml](../docker-compose.prod.yml) scaffold is now present. It does not change the existing UAT Compose file.

The production pipeline and Compose scaffold require the storage directories to exist before deployment. The Jenkins preflight refuses to proceed unless the database directory is on ext4 and the image directory is itself an ext4 mount point at the configured path. This prevents Compose from silently creating an image directory on the root filesystem when the image mount is absent.

Production configuration should:

1. Use a distinct Compose project name, such as `campushostels-prod`.
2. Avoid fixed `container_name` values so production containers cannot collide with UAT.
3. Use a separate production-only network.
4. Create an empty, separate PostgreSQL database with a bind mount under the internal ext4 filesystem, for example `/srv/campushostels-prod/postgres`.
5. Keep the database port private; do not publish PostgreSQL publicly. The production Compose file has no database host-port mapping.
6. Bind the production image server to `/mnt/campushostels-prod-images:/campus-hostels`.
7. Publish the production Docker Nginx only on a new loopback port, for example `127.0.0.1:8086:80`. Keep UAT's existing `127.0.0.1:8085` route unchanged.
8. Use a separate `.env.prod` with new database password, JWT signing key, bootstrap Super Manager credentials, and production service keys. Never copy UAT secrets into production.
9. Keep `.env.prod` ignored by Git; commit only [.env.prod.example](../.env.prod.example) with placeholders. Never copy UAT secrets into production.
10. Configure image URLs for `https://rentin.eobnetwork.com/image-service/campus-hostels` through `VITE_IMAGE_BASE_URL` (frontend build) and `ImagePublicBaseUrl` (image server).

The existing Compose project currently uses Docker-managed `postgres_data` and `image_data` volumes. Do not delete or rename them during this work. Never use `docker compose down -v` on UAT.

## Phase 4: Make the application production-domain aware

Before launch, update or configure every absolute URL and allowed-origin setting for the production hostname while preserving UAT values:

- API CORS origins.
- Django `ALLOWED_HOSTS`, `CSRF_TRUSTED_ORIGINS`, and CORS settings.
- Image-server public base URL.
- Password reset and notification links.
- Payment callback and webhook URLs, including the payment provider dashboard.
- Google OAuth authorized origins and redirect settings, if used.

Use production payment credentials separately from UAT/test credentials. Keep payment and signing secrets in `.env.prod` on the server, not in source control.

## Phase 5: Route hostnames through host Nginx and enable HTTPS

1. Back up the current host Nginx configuration before editing it.
2. Preserve the existing UAT virtual host and its route to `127.0.0.1:8085`.
3. Add a separate host Nginx virtual host for `rentin.eobnetwork.com`, proxying to `127.0.0.1:8086`. Because Cloudflare proxies in front of it, the vhost must use the Cloudflare Origin Certificate, restore real client addresses from `CF-Connecting-IP`, and always send `X-Forwarded-Proto: https` — the Docker Nginx forwards `$http_x_forwarded_proto` to Django, which relies on it for CSRF and secure cookies. The forwarded `X-Real-IP`/`X-Forwarded-For` are what the API sees as the client address (it trusts two proxy hops):

   ```nginx
   # /etc/nginx/sites-available/rentin.eobnetwork.com
   server {
       listen 80;
       listen [::]:80;
       server_name rentin.eobnetwork.com;
       return 301 https://$host$request_uri;
   }

   server {
       listen 443 ssl http2;
       server_name rentin.eobnetwork.com;

       ssl_certificate     /etc/ssl/cloudflare/rentin.eobnetwork.com.pem;
       ssl_certificate_key /etc/ssl/cloudflare/rentin.eobnetwork.com.key;
       ssl_protocols TLSv1.2 TLSv1.3;

       # Cloudflare edge ranges (https://www.cloudflare.com/ips/) so logs and rate limits see real clients.
       set_real_ip_from 173.245.48.0/20;
       set_real_ip_from 103.21.244.0/22;
       set_real_ip_from 103.22.200.0/22;
       set_real_ip_from 103.31.4.0/22;
       set_real_ip_from 141.101.64.0/18;
       set_real_ip_from 108.162.192.0/18;
       set_real_ip_from 190.93.240.0/20;
       set_real_ip_from 188.114.96.0/20;
       set_real_ip_from 197.234.240.0/22;
       set_real_ip_from 198.41.128.0/17;
       set_real_ip_from 162.158.0.0/15;
       set_real_ip_from 104.16.0.0/13;
       set_real_ip_from 104.24.0.0/14;
       set_real_ip_from 172.64.0.0/13;
       set_real_ip_from 131.0.72.0/22;
       set_real_ip_from 2400:cb00::/32;
       set_real_ip_from 2606:4700::/32;
       set_real_ip_from 2803:f800::/32;
       set_real_ip_from 2405:b500::/32;
       set_real_ip_from 2405:8100::/32;
       set_real_ip_from 2a06:98c0:3600::/29;
       set_real_ip_from 2c0f:f248::/32;
       real_ip_header CF-Connecting-IP;
       real_ip_recursive on;

       client_max_body_size 15m;

       location / {
           proxy_pass http://127.0.0.1:8086;
           proxy_http_version 1.1;
           proxy_set_header Host $host;
           proxy_set_header X-Real-IP $remote_addr;
           proxy_set_header X-Forwarded-For $remote_addr;
           proxy_set_header X-Forwarded-Proto https;
       }
   }
   ```

   The older `hostel.eobdigital.duckdns.org` vhost keeps routing to `127.0.0.1:8086`; it needs no changes because [nginx/production.conf](../nginx/production.conf) redirects that host to `rentin.eobnetwork.com`.
4. Set `client_max_body_size 15m;` in the HTTPS host Nginx server blocks for both `campushostels.duckdns.org` (UAT, to `127.0.0.1:8085`) and `rentin.eobnetwork.com` (production, to `127.0.0.1:8086`). The host Nginx terminates TLS in front of the Docker Nginx, so its 1 MB default body limit runs first and rejects phone photos with HTTP 413 ("Image is too large for the server") before the image server sees them. The deploy pipeline runs [scripts/ensure-host-nginx-upload-limit.sh](../scripts/ensure-host-nginx-upload-limit.sh) automatically to keep these blocks at `15m`; it backs up changes, runs `nginx -t`, restores on failure, and reloads. To apply it by hand:

   ```bash
   sudo bash scripts/ensure-host-nginx-upload-limit.sh
   ```

   Confirm each hostname reaches the image server with a 2 MB body: the upload endpoint returns `401` (unauthenticated), never `413`.

   ```bash
   head -c 2M /dev/urandom > /tmp/upload-probe.bin
   curl -s -o /dev/null -w "%{http_code}\n" -X POST \
     -F "file=@/tmp/upload-probe.bin" \
     https://campushostels.duckdns.org/image-service/campus-hostels/properties/upload
   rm /tmp/upload-probe.bin
   ```

   Repeat for `https://rentin.eobnetwork.com/image-service/campus-hostels/properties/upload`.
5. Test configuration with `sudo nginx -t`; reload only if the test passes.
6. Install the Cloudflare Origin Certificate (see the Cloudflare section above) for `rentin.eobnetwork.com` and reference it from the vhost. It is not a public CA certificate, so nothing but Cloudflare should be allowed to reach these vhosts.
7. Confirm HTTP redirects to HTTPS, that `https://hostel.eobdigital.duckdns.org/` returns a 301 to `https://rentin.eobnetwork.com/`, and that the production hostname never routes to UAT.

## Phase 6: Initialize and deploy production

1. Back up UAT database and image data before deployment. This is a safety backup; production still starts empty.
2. Create the production environment file with restricted permissions and the new production secrets.
3. Create the internal-disk database directory and production image mount. Confirm both paths are mounted where expected.
4. Start only the production database and wait for PostgreSQL health.
5. Run the .NET EF migrator against the production database, then apply Django migrations.
6. Start the remaining production Compose services under the production project name.
7. Bootstrap the production Super Manager using unique credentials; verify manager permissions and immediately rotate any temporary bootstrap password.
8. Test login, listing creation, image upload/download, payment callbacks, password reset URLs, and email links.
9. Verify UAT still serves `campushostels.duckdns.org`, uses its original database/volumes, and can still upload and display its own images.

Do not automate production deployment in the existing UAT Jenkins stage until the separate project has been validated. Add an explicit production deploy stage or job later, passing the production Compose file and environment file deliberately.

## Phase 7: Parameterize and harden the deployment pipeline

### Current pipeline findings

- GitHub Actions in `.github/workflows/ci.yml` builds and tests the API and frontends; it does not deploy.
- `Jenkinsfile` now has a `DEPLOY_TARGET` choice (`uat` or `production`), with UAT as the default. UAT uses the existing `docker-compose.yml` and `.env` without changing its implicit Compose project name.
- Production uses a separate checkout at `/home/eobkwaku/jenkins-docker/CampusHostels-Production`, `docker-compose.prod.yml`, `.env.prod`, and the isolated Compose project name `campushostels-prod`. This separate directory is important because UAT bind-mounts Django source from its checkout.
- The production option fails before starting containers if its checkout, Compose file, environment file, database directory, or ext4 image mount is missing or mismatched; it also requires a typed `PRODUCTION` confirmation.
- The production Compose scaffold and placeholder `.env.prod.example` now exist. Production is not ready to deploy until the separate server checkout, storage filesystems/directories, and server-side `.env.prod` are prepared and verified. The Compose file has no fixed `container_name` values and does not reuse UAT volumes.
- The .NET EF Core migrations were squashed into a guarded `InitialCreate` baseline because the historic chain began with changes to tables that were never created by a migration, so an empty database could not provision its schema. The baseline creates the full current schema plus the locked seeded Super Manager on a fresh database and is idempotent on existing databases (for example UAT). For a fresh production database, set `Bootstrap__SuperManagerPassword` (12+ characters) in `.env.prod` for the first API start, sign in as `superadmin`, change the password, then remove the setting.
- Jenkins now checks out the exact `GIT_COMMIT` selected by its checkout instead of pulling moving `main`, refuses to overwrite tracked server-side changes, and no longer clears Git stashes.
- SSH host-key checking is enabled. The Jenkins agent must already trust the server using a verified `known_hosts` entry; otherwise SSH fails closed before deployment.
- Deployment validation and verification now use the selected Compose configuration. Django migrations, static collection, database readiness, and required-service checks fail the job on error. The pipeline still needs a Jenkins run before it is considered verified.
- The previous Jenkins run reported `no configuration file provided` during verification because it did not enter the Compose project directory. The current pipeline explicitly changes to that directory.
- Production Django settings now accept an environment-provided CSRF origin and trust the HTTPS forwarded-protocol header. The development database URL is environment-configured rather than embedded in source.
- A hard-coded external database credential was removed from the current Django settings file. Rotate/revoke that credential at its provider because it may remain in Git history. Local development uses the ignored repository-root `.env` shared by Django, the .NET projects, and both Vite frontends. Each checkout must keep its own environment-specific file; do not reuse UAT secrets locally or in production.

### Target release flow

1. Keep GitHub Actions as the required build/test gate for every pull request and `main` push. The Jenkinsfile pins its remote checkout to the Jenkins `GIT_COMMIT`, but it does not independently verify that GitHub Actions passed.
2. Select `uat` for the existing staging deployment. Select `production` only after the production Compose file, isolated mounts, and server-side `.env.prod` are prepared; the extra Jenkins confirmation is an additional guard, not a substitute for readiness checks.
3. Before any production deployment, create its separate checkout directory, then record the existing UAT Compose project and volume names with `docker compose ls` and `docker volume ls`. Preserve the UAT project name and its database/image volumes.
4. Run commands from the environment-specific project directory and pass the selected environment and Compose file explicitly. Production commands should target only the production project, for example:

   ```bash
   docker compose --project-name campushostels-prod \
     --env-file .env.prod \
     -f docker-compose.prod.yml ps
   ```

5. Avoid taking down unrelated services. Update only the selected Compose project; never use `down -v` for UAT or production.
6. Run production migrations only against the production database, after a verified database backup. Keep the explicit production confirmation.
7. Extend deployment verification with Nginx configuration validation and public HTTP smoke checks before production launch. Do not turn failed checks into a success-shaped `echo`.
8. Record the deployed commit SHA and target environment in the Jenkins log. Keep `.env.prod` and all credentials in protected server/Jenkins secret storage, never in the log or Git.
9. Document a rollback that redeploys the previous known-good commit and restores a database backup when required. Keep database and image volumes intact during code rollback.

Recommended policy: merge changes to `main`, deploy the selected commit to UAT, run acceptance checks there, then manually promote that same commit to production.

## Phase 8: Backups and operations

- RAID1 is not a backup. Keep encrypted, versioned backups of PostgreSQL and image files on a separate failure domain.
- A cloud bucket can be an off-site backup target, but it cannot be a RAID1 member. Free storage quotas are not a reliable production guarantee for 100 GB.
- Test restoring a database backup and a sample image before treating the backup as usable.
- Monitor free space on `/mnt/both`, the image filesystem, and the internal root filesystem. The image file is backed by the same `sdb` disk, so filling `/mnt/both` can affect other files there.

## Phase 9: Migrate images to RAID1 later

When storage is upgraded:

1. Confirm there are two separate dedicated block devices and back up all existing data.
2. Do not use `/mnt/both/media.img` or the new loop image file as a RAID member.
3. Do not repartition or format the existing `sdb` disk without a separate approved migration and backup plan.
4. Build and verify RAID1 only from the explicitly selected dedicated devices. A 2 x 100 GB mirror provides roughly 100 GB usable.
5. Mount the array at `/mnt/campushostels-prod-images`, stop the production image server, copy files with metadata preserved, verify counts/checksums, then restart and test uploads.
6. Keep the old image file intact until the new array and backups are verified.

## Phase 10: PostgreSQL streaming replica on `/mnt/both`

The primary production database remains on the internal ext4 disk (`/srv/campushostels-prod/postgres`). A warm standby (asynchronous streaming replication) can run from a dedicated ext4 loop image on the other physical disk (`sdb` via `/mnt/both`). This is not RAID: the OS lives on the internal disk, so failure recovery is manual, and it does not replace offsite backups.

1. Create and mount a dedicated ext4 image (for example 50 GiB) at `/srv/campushostels-prod/postgres-replica`, with the same `nofail,x-systemd.requires-mounts-for=/mnt/both` fstab pattern used for the image filesystem. Never reuse `media.img` or the images image file.
2. Add replica settings to server `.env.prod` (placeholders in [`.env.prod.example`](../.env.prod.example)):
   - `PROD_DB_REPLICA_DIR=/srv/campushostels-prod/postgres-replica`
   - `REPLICATION_USER=replicator`
   - `REPLICATION_PASSWORD=<random secret>`
   - `REPLICATION_SLOT=campushostels_replica`
3. On the primary: create the `replicator` role with `REPLICATION LOGIN`, allow `host replication replicator ... scram-sha-256` in `pg_hba.conf`, reload configuration, and confirm `wal_level=replica`.
4. Start the standby as its own Compose project so the production deploy's `--remove-orphans` cannot remove it:
   ```bash
   docker compose --project-name campushostels-prod-replica --env-file .env.prod \
     -f docker-compose.replica.yml up -d
   ```
   The entrypoint runs `pg_basebackup -R -C -S <slot>` on an empty data directory, then starts the standby.
5. Verify on the primary:
   ```sql
   SELECT client_addr, state, sent_lsn, flush_lsn, replay_lsn FROM pg_stat_replication;
   ```
   `state` should be `streaming`.

### Promotion (manual disaster recovery)

If the internal disk/primary is lost, promote the standby from the replica project:
```bash
docker compose --project-name campushostels-prod-replica --env-file .env.prod \
  -f docker-compose.replica.yml exec -T db-replica \
  gosu postgres pg_ctl -D /var/lib/postgresql/data/pgdata promote
```
Then point the production `db` service at the promoted data directory (or rebuild the internal disk and `pg_basebackup` from a fresh primary) and update DNS/app configuration. Keep the old internal data untouched until verified. Because the standby is asynchronous, the last few transactions may be lost on failover. Monitor the replication slot and `/mnt/both` free space; a stopped standby can make the primary retain WAL indefinitely.

## Phase 11: Email delivery

### Public links (`App__BaseUrl`)

Password-reset links, payment receipt links, and email logo URLs are built only from `App:BaseUrl`. Set it per environment in `.env` / `.env.prod`:

- UAT: `App__BaseUrl=https://campushostels.duckdns.org`
- Production: `App__BaseUrl=https://rentin.eobnetwork.com`

The API refuses to start outside Development/Testing when `App:BaseUrl` is missing or not an absolute URL, so production links cannot silently fall back to UAT.

Transactional email (password reset, login OTP, and payment confirmation) is sent through `IEmailSender`. Select the provider with `Email__Provider` in `.env.prod`:

- `Smtp` (default): uses `Smtp__Host`, `Smtp__Port`, `Smtp__EnableSsl`, `Smtp__Username`, `Smtp__Password`, `Smtp__From`, optional `Smtp__Display` and `Smtp__ReplyTo`.
- `SendGrid`: uses `SendGrid__ApiKey`, `SendGrid__From`, optional `SendGrid__Display` and `SendGrid__ReplyTo`. `SendGrid__From` must be a verified sender (Single Sender Verification or an authenticated domain).

Gmail (`smtp.gmail.com:587`) only accepts `Smtp__Username` credentials that match the account or a verified alias:

- Enable 2-Step Verification, then create a fresh 16-character App Password for Mail. Use it without spaces.
- Set `Smtp__Username` and `Smtp__From` to the same address. Remove `Smtp__ReplyTo` unless it is a real monitored mailbox.
- Leave `Smtp__Display` empty or set to `Campus Hostels`.

After updating `.env.prod`, recreate the API container:

```bash
docker compose --project-name campushostels-prod --env-file .env.prod -f docker-compose.prod.yml \
  up -d --no-deps --force-recreate backend_api
```

Verify delivery with a Super Manager session (the endpoint returns the provider error on failure):

```bash
curl -i -X POST https://rentin.eobnetwork.com/api/managers/test-email \
  -H "Authorization: Bearer $SUPER_MANAGER_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"to":"you@example.com","template":"generic"}'
```

`template` may be `generic` (default), `password-reset`, or `payment` to preview the HTML templates with sample values. Successful payments send the `PaymentConfirmation.html` acknowledgement to the tenant automatically.

Check API logs for the provider result:

```bash
docker compose --project-name campushostels-prod --env-file .env.prod -f docker-compose.prod.yml \
  logs --tail=100 backend_api | grep -iE "sendgrid|smtp|email"
```

A `250`/`Email sent successfully` (SMTP) or `202` (SendGrid) only means the provider accepted the message. If the recipient does not receive it, check the provider's Activity/Sent/Suppressions views and the spam folder, and verify the `From` sender is fully verified.

## Phase 12: Customer login OTP

Non-Google customer login is two-step:

1. `POST /api/accounts/login` verifies the email/phone and password, then emails a 4-digit login code and returns a challenge (no JWT yet).
2. `POST /api/accounts/verify-login-otp` with `challengeId` and `code` returns the normal auth response/JWT.
3. `POST /api/accounts/resend-login-otp` sends a new code for the same challenge after a 60-second cooldown. Resending replaces the previous code, so the old code no longer works.

Security rules: codes are stored only as hashes, expire after 5 minutes (`LoginOtp__ExpirySeconds`, default `300`), are single-use, invalidate older codes when a new login starts or a code is resent, and lock after 5 wrong attempts. Accounts without an email address cannot use password login until an email is added. The customer login no longer sends a login-notification email (the OTP replaces it) and no longer sends a WhatsApp login message; Google OAuth login is unchanged.

## Logging and diagnostics

- Never log passwords, password hashes, JWTs or refresh tokens, API keys, SMTP passwords, OTP codes, or password-reset links/tokens.
- Log correlation identifiers instead of personal data where possible: user IDs, tenant IDs, payment IDs, property/unit IDs, status codes, counts, and exception trace IDs. Emails and phone numbers are masked through `LogSanitizer` in API email/WhatsApp logs.
- Useful operational events logged by the API: password failures/lockouts, login OTP sent/resend/verified/locked (never the code), password-reset request outcomes, payment verification success/failure, email delivery accepted/rejected, and tenancy job events.
- Frontend code should not use `console.log`/`console.info`; keep only concise `console.error`/`console.warn` messages for actionable failures, without payloads or tokens.
- Production API logs use Serilog (console + rolling files under `Logs/`). Check `backend_api` logs for email/OTP/payment diagnostics.
- Every API response includes an `X-Trace-Id` header; unhandled-exception responses also include `traceId` in the JSON body. To find the matching server log: `docker compose --project-name campushostels-prod --env-file .env.prod -f docker-compose.prod.yml logs backend_api | grep '<trace-id>'`.

## Phase 13: UAT log viewer (Dozzle)

UAT exposes a read-only Dozzle log viewer at `https://campushostels.duckdns.org/logs/`. It is protected by Dozzle's own login, limited to containers in the `campushostels` Compose project, with actions and shell disabled. Docker API access goes through `tecnativa/docker-socket-proxy`, which allows only read-only container/info/event endpoints (`POST` remains disabled). Portainer has been removed; container administration is done via SSH.

One-time server preparation before the first deploy:

```bash
cd /home/eobkwaku/jenkins-docker/CampusHostels
mkdir -p dozzle-data
docker run --rm -it amir20/dozzle:latest generate admin \
  --email you@example.com --name "Admin" --user-roles none > dozzle-data/users.yml
chmod 600 dozzle-data/users.yml
```

`--user-roles none` grants log viewing only. `dozzle-data/` is Git-ignored; never commit `users.yml`. The login username is the YAML key `admin` (the email/name fields are display/profile only), not the email address.

After deploying UAT, recreate nginx so it loads the new `/logs/` route, and start the Dozzle services:

```bash
docker compose --project-name campushostels --env-file .env -f docker-compose.yml \
  up -d --no-deps --force-recreate nginx dozzle dozzle-socket-proxy
```

Then open `https://campushostels.duckdns.org/logs/` and sign in. Check services with:

```bash
docker compose --project-name campushostels --env-file .env -f docker-compose.yml ps dozzle dozzle-socket-proxy
docker compose --project-name campushostels --env-file .env -f docker-compose.yml logs --tail=50 dozzle dozzle-socket-proxy
```

Never publish the socket proxy port or Dozzle port directly. The services use `restart: unless-stopped`, so they start automatically after a server reboot (assuming Docker itself is enabled); `dozzle-data/users.yml` persists and does not need regenerating. The main Jenkins deploy checks that `dozzle-data/users.yml` exists for UAT/production, validates nginx configuration, and recreates nginx so updated bind-mounted config files are picked up; `Jenkinsfile.fe` also reloads nginx after frontend/nginx changes.

Production uses the same read-only Dozzle setup at `https://rentin.eobnetwork.com/logs/`, filtered to `com.docker.compose.project=campushostels-prod` and using its own credentials. One-time setup on the production checkout:

```bash
cd /home/eobkwaku/jenkins-docker/CampusHostels-Production
mkdir -p dozzle-data
read -rsp "Dozzle production admin password: " DOZZLE_PW; echo
docker run --rm -i amir20/dozzle:latest generate admin \
  --password "$DOZZLE_PW" --email you@example.com --name "Admin" --user-roles none \
  > dozzle-data/users.yml
unset DOZZLE_PW
chmod 600 dozzle-data/users.yml
```

Deploy production, then verify:

```bash
docker compose --project-name campushostels-prod --env-file .env.prod -f docker-compose.prod.yml \
  ps dozzle dozzle-socket-proxy
docker compose --project-name campushostels-prod --env-file .env.prod -f docker-compose.prod.yml \
  logs --tail=50 dozzle dozzle-socket-proxy
```

Never reuse the UAT `users.yml` for production.

## Rollback and safety rules

- UAT remains the rollback environment; do not point its domain at production.
- If production fails, stop only the production Compose project, without `-v`, and restore the production database/images from backup if required.
- Do not delete the temporary image file until migration to RAID1 and restore checks are complete.
- Do not format `/dev/sdb`, its existing partitions, or `/mnt/both/media.img`.
- Confirm mount sources and free space before any storage command.
- Keep secrets out of Git and out of shared logs.
