# Deploying BeerHere

BeerHere is a Blazor Server app. It needs a running server, a database and WebSockets, so it **cannot be hosted
on github.io (GitHub Pages)**, which only serves static files. It is shipped as a **Docker image**, which runs
on any host with Docker (a free Oracle Cloud VM, a cheap VPS, your own machine).

| Workflow | When | What |
|---|---|---|
| `ci.yml` | pull requests and pushes to other branches | builds and runs all tests |
| `deploy.yml` | every push to `master`, or manually | runs the tests, builds the image, pushes it to `ghcr.io`, and (if configured) deploys it to your server |

The image is built and pushed with no setup at all (free, uses the built-in `GITHUB_TOKEN`). The automatic
deployment to a server only starts once you set the variable `DEPLOY_HOST` (step 3).

The image is `ghcr.io/littlemenneedritalin/beerhere:latest`. If the package is **private** (the default), the
server must log in once: `docker login ghcr.io -u <github-user>` with a token that has `read:packages`.
Or make it public under *Your repo > Packages > beerhere > Package settings > Change visibility*.

## One-time setup on a server (e.g. Oracle Cloud Always Free)

### 1. Server and domain
- Create a Linux VM and install Docker (`curl -fsSL https://get.docker.com | sh`), and add your user to the
  `docker` group.
- Open ports **80 and 443** in the cloud firewall (on Oracle: the VCN security list, and `iptables` on the VM).
- Point a domain at the server's public IP. A free one is fine, e.g. `yourname.duckdns.org`. Caddy then gets and
  renews the HTTPS certificate automatically (HTTPS is required for web push and location).
- Note: Oracle's Always Free Arm (Ampere) VMs need the arm64 image, which this workflow builds as well.

### 2. First start by hand
```bash
mkdir -p ~/beerhere && cd ~/beerhere
# copy deploy/docker-compose.yml, deploy/Caddyfile and deploy/.env.example here (scp, or let the workflow do it)
cp .env.example .env && nano .env      # set DOMAIN, WEBPUSH_*, OSM_USER_AGENT
docker compose up -d
docker compose logs -f app
```
**VAPID keys** (web push): run the app locally once in Development. It creates
`BeerHere/BeerHere/App_Data/vapid.json` (git-ignored). Copy the keys into `.env`. Keep the private key secret.
If you change keys, everyone must re-enable notifications.

### 3. Let GitHub deploy for you (optional)
Create an SSH key pair for deployment only, add the **public** key to `~/.ssh/authorized_keys` on the server, then in
the GitHub repo under *Settings > Secrets and variables > Actions*:

| Type | Name | Value |
|---|---|---|
| Variable | `DEPLOY_HOST` | server IP or host name |
| Variable | `DEPLOY_USER` | SSH user |
| Variable | `DEPLOY_DOMAIN` | the domain from step 1 (used for the health check) |
| Secret | `DEPLOY_SSH_KEY` | the **private** key |

Variables go under the **Variables** tab, not Secrets. After that, every push to `master` that passes the tests
deploys itself. Optional: *Settings > Environments > production > Required reviewers* to approve each deployment.

## Things to know
- **Data:** the database and the login keys are in the Docker volume `beerhere-data` (`/data` in the container).
  Back it up, for example: `docker run --rm -v beerhere-data:/data -v "$PWD":/backup alpine tar czf /backup/data.tgz /data`.
- **One instance only.** SQLite does not support running several copies. Moving to PostgreSQL is the next step if
  you need that (then set `Database:MigrateOnStartup=false` and run migrations separately).
- **Maps:** the map data cache is filled from public OpenStreetMap servers. For real traffic you need your own
  tile and Overpass source, as the public ones are not meant for heavy use.
- **Other hosts:** anything that runs Docker works. Only the `deploy` job in `deploy.yml` is specific to
  "SSH to a server with docker compose".
