# Production and UAT Environment Setup

## Goal

Keep the current CampusHostels deployment as UAT at `campushostels.duckdns.org` and add a separate production deployment for RentIn:

- Main domain: `eob-grp.com` (not purchased yet; check availability at a registrar).
- Production app: `hostels.eob-grp.com`.
- UAT remains on `campushostels.duckdns.org`.
- Production starts with a new, empty PostgreSQL database.
- Production database files live on the server's internal ext4 disk.
- Production images initially use a new 100 GB ext4 image file on the 1.8 TB disk. This is temporary single-disk storage, not RAID.
- Later, migrate images to a real local RAID1 array after two dedicated block devices are available.

This is an implementation plan, not an instruction to run the disk commands now. Do not format or repartition existing devices without a separate backup and explicit approval.

## Naming the domains

`eob-grp.com` can be the parent domain for future apps. Use a subdomain before the parent:

- `hostels.eob-grp.com` — CampusHostels/RentIn production.
- `api.eob-grp.com` — optional future app API.
- `otherapp.eob-grp.com` — future apps.

`eob-grp.hostels.com` is under `hostels.com`, not under `eob-grp.com`. The `.hostels` top-level domain is not currently delegated in the [IANA Root Zone Database](https://www.iana.org/domains/root/db/hostels.html).

## Current server facts

From the supplied Ubuntu `lsblk`, `df`, and `losetup` output:

- The internal disk is about 119 GB. Its ext4 root filesystem has about 72 GB available; it is a candidate for the initially empty production database.
- `sdb` is one approximately 1.8 TB disk. Its existing HFS+ and exFAT partitions contain data; `/mnt/both` is the exFAT partition with about 750 GB available at the time checked.
- `/mnt/media` is an ext4 loop filesystem backed by `/mnt/both/media.img`. That existing 100 GB image is used elsewhere and must not be reused.
- The production image file must therefore have a new, unique name, such as `/mnt/both/campushostels-prod-images.img`.
- Host Nginx listens on ports 80 and 443. The current Docker Nginx is separately bound to `127.0.0.1:8085`.
- The existing Compose file uses named volumes and fixed container names. It should remain the UAT stack; a separate production Compose project must use separate names, networks, database files, and secrets.

The temporary 100 GB image will be an ext4 filesystem stored as a file on the same physical `sdb` disk. It provides a separate filesystem and capacity limit, but it does not protect against that disk failing. The exFAT host filesystem is also less suitable for production than a native ext4 partition.

## Phase 1: Register and point the domain

1. At a domain registrar, search for `eob-grp.com`. Availability must be confirmed at checkout; a registry lookup is not a reservation.
2. Register the domain under an account controlled by the organization. Enable two-factor authentication, auto-renew, and registrar privacy protection where available. Do not put registrar credentials in this repository or share them in chat.
3. Keep `campushostels.duckdns.org` unchanged for UAT.
4. Once the production server's public IP is confirmed, create a DNS `A` record for `hostels` pointing to that public IP. Do not publish a private LAN address. Add an `AAAA` record only if the server has a working public IPv6 address.
5. Optionally point the apex (`@`) or `www` to a future company landing page. The production app can live at `hostels.eob-grp.com` independently.
6. Wait for DNS to resolve before requesting a TLS certificate.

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

Add a production Compose file (for example `docker-compose.prod.yml`) without changing the existing UAT Compose file.

Production configuration should:

1. Use a distinct Compose project name, such as `campushostels-prod`.
2. Avoid fixed `container_name` values so production containers cannot collide with UAT.
3. Use a separate production-only network.
4. Create an empty, separate PostgreSQL database with a bind mount under the internal ext4 filesystem, for example `/srv/campushostels-prod/postgres`.
5. Keep the database port private; do not publish PostgreSQL publicly.
6. Bind the production image server to `/mnt/campushostels-prod-images:/campus-hostels`.
7. Publish the production Docker Nginx only on a new loopback port, for example `127.0.0.1:8086:80`. Keep UAT's existing `127.0.0.1:8085` route unchanged.
8. Use a separate `.env.prod` with new database password, JWT signing key, bootstrap Super Manager credentials, and production service keys. Never copy UAT secrets into production.
9. Add `.env.prod` and any other real secret files to `.gitignore` before creating them. Commit only an example template with placeholder values.
10. Configure image URLs to use `https://hostels.eob-grp.com/image-service/campus-hostels`.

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
3. Add a separate host Nginx virtual host for `hostels.eob-grp.com`, proxying to `127.0.0.1:8086` and forwarding `Host`, `X-Forwarded-For`, and `X-Forwarded-Proto`.
4. Test configuration with `sudo nginx -t`; reload only if the test passes.
5. After DNS points at the server, issue and install a TLS certificate for `hostels.eob-grp.com` using the server's existing certificate workflow.
6. Confirm HTTP redirects to HTTPS and that the production hostname does not route to UAT.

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

## Phase 7: Separate and harden deployment pipelines

### Current pipeline findings

- GitHub Actions in `.github/workflows/ci.yml` builds and tests the API and frontends; it does not deploy.
- The current `Jenkinsfile` deploys one Compose project from `main`. It does not distinguish UAT from production.
- The Jenkins deployment stage pulls the moving `main` branch on the server instead of deploying the exact commit that passed CI. A newer commit could arrive between the CI run and deployment.
- The remote deployment runs `git stash` followed by `git stash clear`; this can discard server-side changes and should not be part of a production release process.
- The supplied Jenkins run checked out the intended commit and started the Compose containers, but the separate verification stage did not change to the Compose project directory. Its `docker compose ps` commands reported `no configuration file provided`, while Jenkins still reported overall success.
- The deployment uses `StrictHostKeyChecking=no` and Groovy-interpolates the SSH key into a shell command. Replace these with a pinned `known_hosts` entry and Jenkins SSH credentials/agent handling.

### Target release flow

1. Keep GitHub Actions as the required build/test gate for every pull request and `main` push.
2. Keep UAT and production deployments separate. Prefer a UAT job for the current Compose project and a distinct, manually approved production job for `docker-compose.prod.yml`.
3. Use the same tested commit for promotion: record its full SHA from CI, and make both deployment jobs check out that exact SHA. Do not run `git pull origin main` on the server during deployment.
4. Before adding an explicit Compose project name to UAT, record the current project name and volume names with `docker compose ls` and `docker volume ls`. Changing the project name can select new empty named volumes; preserve the existing UAT database and image volumes.
5. Run commands from a fixed, validated project directory and pass the environment and Compose file explicitly. Production commands should target only the production project, for example:

   ```bash
   docker compose --project-name campushostels-prod \
     --env-file .env.prod \
     -f docker-compose.prod.yml ps
   ```

6. Avoid taking down unrelated services. Update only the selected Compose project; never use `down -v` for UAT or production.
7. Run production migrations only against the production database, after a verified database backup. Require an explicit approval before a production migration or release.
8. Make deployment verification fail the Jenkins job if the project directory is missing, a required container is not running/healthy, Nginx configuration is invalid, or the public production smoke checks fail. Do not turn failed checks into a success-shaped `echo`.
9. Record the deployed commit SHA and target environment in the Jenkins log. Keep `.env.prod` and all credentials in protected server/Jenkins secret storage, never in the log or Git.
10. Document a rollback that redeploys the previous known-good commit and restores a database backup when required. Keep database and image volumes intact during code rollback.

Recommended initial policy: merge changes to `main`, deploy the validated commit to UAT, run acceptance checks there, then manually promote that same commit to production. Confirm this policy before changing Jenkins triggers or adding automated production deployment.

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

## Rollback and safety rules

- UAT remains the rollback environment; do not point its domain at production.
- If production fails, stop only the production Compose project, without `-v`, and restore the production database/images from backup if required.
- Do not delete the temporary image file until migration to RAID1 and restore checks are complete.
- Do not format `/dev/sdb`, its existing partitions, or `/mnt/both/media.img`.
- Confirm mount sources and free space before any storage command.
- Keep secrets out of Git and out of shared logs.
