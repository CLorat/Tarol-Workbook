# Deploying Tarol Workbook

| Folder | For |
|---|---|
| `workbook/` | the image with PostgreSQL on your own machine; CI runs it to prove the data outlives a container |
| `staging/` | **the test site** <https://check.lorat.eu>: Workbook after every merge to `main` (below) |

## The test site

<https://check.lorat.eu> runs Workbook from `main`, after every merge that passes CI. It runs on its own Hetzner VM
(decision W-9). It asks for one shared user name and password first (basic auth at the proxy). Behind it, everybody is the
one test user `test` with both roles, `admin` and `worker` (`Workbook__TestUser__…`). Who filled in a checklist is the name
typed when starting it.

> **Workbook keeps its data** in PostgreSQL on the VM: a deploy, a restart or a reboot keeps every checklist and every
> filled-in run. The example checklists (`seed/checklists.json`) are loaded into an empty database only. Reset (below) to
> start again from them.

### How it works

```
merge to main ─▶ CI: repository, model and backend, web app (e2e on a phone and a laptop), container image with PostgreSQL
                  └▶ publish: the tested image → ghcr.io/clorat/tarol-workbook:sha-<commit> and :main
                      └▶ deploy (deploy.yml, environment "staging"):
                           scp compose.yml, Caddyfile, deploy.sh → /opt/workbook;  .env from the secrets
                           ssh deploy.sh: the database password (made on the first deploy) → docker login with the job's
                                token → pg_dump to backups/ → compose pull → up → recreate caddy if the Caddyfile changed →
                                wait until workbook is healthy → as many events as before or more → logout
                           check.sh: https://check.lorat.eu/api/me with the password = 200, without = 401, / serves the app
```

On the VM:

| Where | What |
|---|---|
| `/opt/workbook` | compose project `workbook-staging`: `caddy` (ports 80 and 443, Let's Encrypt certificate in the volume `caddy-data`, basic auth), `workbook`, `postgres` (17, data in the volume `workbook-staging_workbook-db`) |
| `/opt/workbook/.env` | written by every deploy: image tag, domain, basic auth user and hash, and the database password |
| `/opt/workbook/.db-password` | the database password (0600), made on the first deploy. **Keep a copy**: without it, the next deploy stops rather than start with a password the database refuses |
| `/opt/workbook/backups/` | `workbook-<UTC time>.dump`, one per deploy (`pg_dump -Fc`, taken before the upgrade); the last 10 are kept |

## Setting it up (once)

You need: the Hetzner Cloud project's API token, [OpenTofu](https://opentofu.org) on your machine, access to the DNS of
`lorat.eu`, and admin rights on the GitHub repository.

1. **Package access for this repository** (already in place: CI passed on 2026-12-19; only needed if a later run gets 401/403). CI and the image build read the `@clorat` npm packages, the Tarol NuGet
   packages and the mirror images (`ghcr.io/clorat/mirror/node`, `…/postgres`, `…/caddy`) with the workflow's own token.
   On GitHub, open each of these packages under the CLorat organisation → *Package settings* → *Manage Actions access* →
   add **Tarol-Workbook** with the *Read* role. The packages are `@clorat/tarol`, `@clorat/tarol-client`,
   `@clorat/tarol-components`, `@clorat/tarol-design`, `@clorat/tarol-svelte`, `@clorat/tarol-codegen`, the `Tarol*`
   NuGet packages, and `mirror/node`, `mirror/postgres` and `mirror/caddy`. Atlas's README describes the same step.
   Until this is done, CI fails at `npm ci` or `dotnet restore` with 401/403.
2. **Publishing the image.** The first push of `ghcr.io/clorat/tarol-workbook` was refused (`denied`, 2026-12-19): the
   workflow's token may not create a package in the organisation. Either allow it (organisation *Settings → Packages →
   Package creation*: containers, and repository *Settings → Actions → General → Workflow permissions*: *Read and write*),
   or push the package once by hand with a token that has `write:packages`, then give **Tarol-Workbook** the *Admin* or
   *Write* role in the package's *Manage Actions access*. Afterwards re-run the failed job of the CI run on `main`.
3. **A deploy key** (no passphrase):
   `ssh-keygen -t ed25519 -N '' -C workbook-deploy -f workbook-deploy`.
4. **The VM**:
   ```bash
   cd deploy/staging/tofu
   export HCLOUD_TOKEN=…          # never in a file in git
   tofu init
   tofu apply -var admin_ssh_public_key="$(cat ~/.ssh/id_ed25519.pub)" -var deploy_ssh_public_key="$(cat workbook-deploy.pub)"
   ```
   It prints `ipv4` (and `ipv6`). cloud-init installs Docker and the `deploy` user in a few minutes.
5. **DNS**: an `A` record `check.lorat.eu` → the `ipv4` (and an `AAAA` → `ipv6`, optional). Caddy gets the certificate
   on the first request once the name resolves.
6. **The VM's host key** for the secret below: `ssh-keyscan -t ed25519 <ipv4>`.
7. **The password hash**: `docker run --rm ghcr.io/clorat/mirror/caddy:2.10 caddy hash-password --plaintext '<password>'`.
8. **GitHub → Settings → Environments → New environment `staging`**, with these secrets:

   | Secret | Value |
   |---|---|
   | `STAGING_HOST` | the VM's `ipv4` |
   | `STAGING_SSH_KEY` | the content of `workbook-deploy` (the private half) |
   | `STAGING_KNOWN_HOSTS` | the line of step 6 |
   | `STAGING_BASIC_AUTH_USER` | the user name people type |
   | `STAGING_BASIC_AUTH_PASSWORD` | the password (used by the health check only) |
   | `STAGING_BASIC_AUTH_HASH` | the hash of step 7 |

   Optional variable: `STAGING_DOMAIN` (default `check.lorat.eu`).
9. **The first deploy**: merge to `main`, or run *Actions → Deploy* by hand with the tag `sha-<full commit>` of an image
   CI published. Then copy `/opt/workbook/.db-password` from the VM to a safe place.

## Rolling back, resetting, backups

* **Roll back**: *Actions → Deploy* with an earlier `sha-…` tag. The database stays as it is.
* **Reset** (all entered data goes; the dump stays): *Actions → Deploy* with `reset` ticked. `deploy.sh` refuses when it
  couldn't take a backup first.
* **Restore a dump**:
  `docker compose exec -T postgres pg_restore -U workbook -d workbook --clean < backups/workbook-<time>.dump`
  in `/opt/workbook`, then `docker compose restart workbook`.
* **Lost `.db-password`** with the database still there: put the copy back in `/opt/workbook/.db-password` (0600). Without
  a copy: reset the password inside the database (`ALTER USER workbook PASSWORD '…'` as `postgres` in the container) and
  write the same into the file.

## On your own machine

```bash
docker build --secret id=packages_token,env=NODE_AUTH_TOKEN -t tarol-workbook .   # NODE_AUTH_TOKEN: read:packages
WORKBOOK_DB_PASSWORD=local docker compose -f deploy/workbook/compose.yml up -d     # http://localhost:8080
```
