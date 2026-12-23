# Deploying Tarol Workbook

| Folder | For |
|---|---|
| `workbook/` | the image with PostgreSQL on your own machine; CI runs it to prove the data outlives a container |

## The test site

<https://check.dev.lorat.eu> runs Workbook from `main` with its PostgreSQL, behind one shared user name and password, on the
development VM beside Tarol Atlas. The private repository **CLorat/tarol-deploy** owns that VM and every deploy to it (W-13;
its `README.md`): CI here publishes the tested image as `tarol-workbook:sha-<commit>` and `:main`, and tarol-deploy runs
`:main` by digest, deploying a new one within the hour (by hand at once). It dumps the database before every upgrade (the
last 10 kept on the VM), fails the deploy when the store holds fewer events than before, resets only by hand after a
backup, and rolls back by tag. The test user is `test` with both roles; who filled in a checklist is the name typed when
starting it.

Until W-13 this repository deployed itself (`deploy/staging`, `deploy.yml`; in git's history) to check.lorat.eu on Atlas's
first VM, which is gone with its data.

## On your own machine

```bash
docker build --secret id=packages_token,env=NODE_AUTH_TOKEN -t tarol-workbook .   # NODE_AUTH_TOKEN: read:packages
export WORKBOOK_DB_PASSWORD=local WORKBOOK_LINK_KEY=$(head -c 24 /dev/urandom | base64)
export WORKBOOK_MASTER_KEY=$(head -c 32 /dev/urandom | base64)                     # keep it: the photos need it
docker compose -f deploy/workbook/compose.yml up -d                                # http://localhost:8080
```

Workbook refuses to start with PostgreSQL without both keys (W-18). On the test site tarol-deploy generates them on the VM.
