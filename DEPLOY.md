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

## Google sign-in ("Fortsätt med Google")
The button on the login and sign-up pages is only shown when the app has a Google client id and secret. Without
them nothing is wrong, the button is just hidden (while developing, the login page says so).

1. Open <https://console.cloud.google.com/> and create (or pick) a project.
2. **Google Auth Platform > Branding** (earlier called "OAuth consent screen"): app name `BeerHere`, your support
   e-mail, user type **External**. The default scopes (`openid`, `email`, `profile`) are all that is needed.
   While the app is in *Testing* only the test users you add can sign in. Choose *Publish app* to let everyone in
   (these basic scopes need no Google review).
3. **Clients > Create client > Web application.** Under **Authorized redirect URIs** add every address the app is
   reached on, each ending in `/signin-google`:
   - `https://beerhere.duckdns.org/signin-google` (production, use your own domain)
   - `https://localhost:7252/signin-google` and `http://localhost:5108/signin-google` (Visual Studio, the ports in
     `launchSettings.json`)
4. Copy the **Client ID** and **Client secret**.

**On the server:** put them in `~/beerhere/.env` and restart. Paste each value exactly as Google shows it, with no
quotes and no spaces. The secret already begins with `GOCSPX-`; typing that again gives "client secret is invalid".
Also check that `WEBPUSH_SUBJECT` starts with `mailto:` (for example `mailto:you@example.com`).
```
GOOGLE_CLIENT_ID=1234567890-abc.apps.googleusercontent.com
GOOGLE_CLIENT_SECRET=GOCSPX-...
```
```bash
cd ~/beerhere && docker compose up -d
```

**On your own computer** (keeps the secret out of the repository), from the repository folder:
```powershell
dotnet user-secrets set "Authentication:Google:ClientId" "<client id>" --project BeerHere\BeerHere\BeerHere.csproj
dotnet user-secrets set "Authentication:Google:ClientSecret" "<client secret>" --project BeerHere\BeerHere\BeerHere.csproj
```
Restart the app. Never commit the secret or paste it into the chat.

New Google users are asked for a display name and date of birth first (the 18+ rule). A Google account is never
linked automatically to an existing password account with the same e-mail address.

## Spotify links for Hitster (optional)
The admin page `/admin/hitster` can find the Spotify track of each song by itself ("Hitta länkar"). It needs the keys of a free
Spotify app (developer.spotify.com > Dashboard > Create app; no redirect address is used, any placeholder works). Without keys the
button is replaced by a note and nothing is sent to Spotify. Only song titles and artists are sent, never anything about people.

**On your own computer:**
```powershell
dotnet user-secrets set "Spotify:ClientId" "<client id>" --project BeerHere\BeerHere\BeerHere.csproj
dotnet user-secrets set "Spotify:ClientSecret" "<client secret>" --project BeerHere\BeerHere\BeerHere.csproj
```
**On the server:** put `SPOTIFY_CLIENT_ID` and `SPOTIFY_CLIENT_SECRET` in `~/beerhere/.env`, add these two lines under `environment:` in
`deploy/docker-compose.yml` next to the Google ones, and restart:
```
      Spotify__ClientId: ${SPOTIFY_CLIENT_ID:-}
      Spotify__ClientSecret: ${SPOTIFY_CLIENT_SECRET:-}
```
Never commit the secret or paste it into the chat.

## Things to know
- **Data:** the database and the login keys are in the Docker volume `beerhere-data` (`/data` in the container).
  Docker Compose puts the project name in front, so the real name is usually `beerhere_beerhere-data`; check with
  `docker volume ls`. Back it up, for example (run in `~/beerhere`):
  `docker run --rm -v beerhere_beerhere-data:/data -v "$PWD":/backup alpine tar czf /backup/data.tgz /data`.
- **One instance only.** SQLite does not support running several copies. Moving to PostgreSQL is the next step if
  you need that (then set `Database:MigrateOnStartup=false` and run migrations separately).
- **Maps:** the map data cache is filled from public OpenStreetMap servers. For real traffic you need your own
  tile and Overpass source, as the public ones are not meant for heavy use.
- **Other hosts:** anything that runs Docker works. Only the `deploy` job in `deploy.yml` is specific to
  "SSH to a server with docker compose".

## Backup and overview
- **Nightly copy.** The app makes a consistent, checked and compressed copy of the database every night (about 03:00 Swedish time),
  and one a few minutes after start-up if the newest is older than a day. They are in `/data/backups` (`beerhere-YYYYMMDD-HHMMSS.db.gz`),
  the newest 14 are kept. Settings: `Backup__Enabled`, `Backup__Hour`, `Backup__Keep`, `Backup__Directory`.
- **A copy outside the server.** A copy on the same disk does not help if the disk dies. Do at least one of these:
  - Set `Backup__CopyTo` to another disk or a mounted network folder; every copy is also written there.
  - Download one now and then in the app: Inställningar → Översikt → Backup → Ladda ner.
  - Pull them from your own computer (for example with a scheduled task):
    `scp user@server:/var/lib/docker/volumes/beerhere_beerhere-data/_data/backups/$(ssh user@server ls -1 /var/lib/docker/volumes/beerhere_beerhere-data/_data/backups | tail -1) .`
- **Restore.** Stop the app, then `gunzip -c beerhere-....db.gz > beerhere.db`, replace `/data/beerhere.db` (delete `beerhere.db-wal` and `beerhere.db-shm` next to it), start the app.
  Try a copy on your own computer first: open it with any SQLite tool.
- **Overview.** The owner sees users, disk, backups and the latest warnings and errors at `/admin/oversikt` (Inställningar → Översikt).
