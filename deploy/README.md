# Deploying Tarol Workbook

| Folder | For |
|---|---|
| `workbook/` | the image with PostgreSQL on your own machine; CI runs it to prove the data outlives a container |
| `staging/` | **the test site** <https://check.lorat.eu>: Workbook after every merge to `main`, on Tarol Atlas's VM (below) |

## The test site

<https://check.lorat.eu> runs Workbook from `main`, after every merge that passes CI, on **Tarol Atlas's VM** beside Atlas
(decision W-9). Atlas's Caddy is the proxy: TLS and the same shared user name and password as Atlas's test site (basic
auth). Behind it, everybody is the one test user `test` with both roles, `admin` and `worker` (`Workbook__TestUser__…`).
Who filled in a checklist is the name typed when starting it.

> **Workbook keeps its data** in its own PostgreSQL on the VM: a deploy, a restart or a reboot keeps every checklist and
> every filled-in run. The example checklists (`seed/checklists.json`) are loaded into an empty database only. Reset
> (below) to start again from them.

### How it works

```
merge to main ─▶ CI: repository, model and backend, web app (e2e on a phone and a laptop), container image with PostgreSQL
                  └▶ publish: the tested image → ghcr.io/clorat/tarol-workbook:sha-<commit> and :main
                      └▶ deploy (deploy.yml, environment "staging", Atlas's VM):
                           scp compose.yml, deploy.sh → /opt/atlas/workbook;  .env with the image tag
                           ssh deploy.sh: the database password (made on the first deploy) → the network edge (if missing) →
                                docker login with the job's token → pg_dump to backups/ → compose pull → up → wait until
                                workbook is healthy → as many events as before or more → logout
                           check.sh: https://check.lorat.eu/api/me with the password = 200, without = 401, / serves the app
```

Atlas's Caddyfile (in Tarol-Atlas, `deploy/staging/Caddyfile`) routes `check.lorat.eu` to `workbook:8080` on the network
`edge`, as it routes `legacy.atlas.lorat.eu` to the first cycle's catalogue. Each repository deploys its own stack: a
Workbook deploy never restarts Atlas, an Atlas deploy never restarts Workbook.

On the VM:

| Where | What |
|---|---|
| `/opt/atlas/workbook` | compose project `workbook-staging`: `workbook` (on `edge` as `workbook`, no published port) and `postgres` (17, data in the volume `workbook-staging_workbook-db`) |
| `/opt/atlas/workbook/.env` | written by every deploy: the image tag and the database password |
| `/opt/atlas/workbook/.db-password` | the database password (0600), made on the first deploy. **Keep a copy**: without it, the next deploy stops rather than start with a password the database refuses |
| `/opt/atlas/workbook/backups/` | `workbook-<UTC time>.dump`, one per deploy (`pg_dump -Fc`, taken before the upgrade); the last 10 are kept |

## Setting it up (once)

1. **Atlas's proxy knows Workbook.** Tarol-Atlas's `deploy/staging/Caddyfile` has the `{$WORKBOOK_DOMAIN}` block (domain
   `check.lorat.eu` by default), merged to Atlas's `main` and deployed. Until Workbook runs, that name answers 502.
2. **DNS**: an `A` record `check.lorat.eu` → Atlas's VM, the same address as `atlas.lorat.eu` (and an `AAAA` the same
   way, optional). Caddy gets the certificate on the first request once the name resolves.
3. **GitHub → Tarol-Workbook → Settings → Environments → New environment `staging`**, with the **same values as Atlas's
   environment `staging`** (or make them organisation secrets for both repositories):

   | Secret | Value |
   |---|---|
   | `STAGING_HOST` | Atlas's VM address |
   | `STAGING_SSH_KEY` | Atlas's deploy key (the private half) |
   | `STAGING_KNOWN_HOSTS` | the VM's host key line |
   | `STAGING_BASIC_AUTH_USER` | the user name of Atlas's lock |
   | `STAGING_BASIC_AUTH_PASSWORD` | its password (the health check only) |

   Optional variable: `STAGING_DOMAIN` (default `check.lorat.eu`).
4. **The first deploy**: re-run the failed deploy job of the last CI run on `main`, or run *Actions → Deploy* by hand
   with the tag `sha-<full commit>` of an image CI published. Then copy `/opt/atlas/workbook/.db-password` from the VM to
   a safe place.
5. **Room on the VM**: Workbook and its PostgreSQL took about 150 MB of memory together (measured locally after seeding
   and three PDFs, 2026-12-20). Check with `free -m` on the VM once both
   stacks run; Atlas's VM (cx23, 4 GB) also runs GLPI and MariaDB.

If package access or publishing is refused (401, 403 or `denied`): give **Tarol-Workbook** the *Read* role on the
`@clorat` npm packages, the `Tarol*` NuGet packages and the mirror images in their *Manage Actions access*, and let the
workflows create packages (organisation *Settings → Packages*; repository *Settings → Actions → General → Workflow
permissions*: *Read and write*). Both work as of 2026-12-19.

## Rolling back, resetting, backups

* **Roll back**: *Actions → Deploy* with an earlier `sha-…` tag. The database stays as it is.
* **Reset** (all entered data goes; the dump stays): *Actions → Deploy* with `reset` ticked. `deploy.sh` refuses when it
  couldn't take a backup first.
* **Restore a dump**:
  `docker compose exec -T postgres pg_restore -U workbook -d workbook --clean < backups/workbook-<time>.dump`
  in `/opt/atlas/workbook`, then `docker compose restart workbook`.
* **Lost `.db-password`** with the database still there: put the copy back in `/opt/atlas/workbook/.db-password` (0600).
  Without a copy: reset the password inside the database (`ALTER USER workbook PASSWORD '…'` as `postgres` in the
  container) and write the same into the file.

## On your own machine

```bash
docker build --secret id=packages_token,env=NODE_AUTH_TOKEN -t tarol-workbook .   # NODE_AUTH_TOKEN: read:packages
WORKBOOK_DB_PASSWORD=local docker compose -f deploy/workbook/compose.yml up -d     # http://localhost:8080
```
