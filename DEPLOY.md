# Deploying BeerHere

BeerHere is a Blazor Server app. It needs a running server, a database and WebSockets, so it **cannot be hosted
on github.io (GitHub Pages)**, which only serves static files. The workflows in `.github/workflows` instead
deploy it to **Azure App Service**.

| Workflow | When | What |
|---|---|---|
| `ci.yml` | every push and pull request to `master` | builds and runs all tests |
| `deploy.yml` | every push to `master`, or manually | runs `ci.yml`, publishes, deploys to Azure, checks `/healthz` |

`deploy.yml` does nothing until you complete the setup below (it only runs when the repository variable
`AZURE_WEBAPP_NAME` is set), so the first push will not fail.

## One-time setup

### 1. Create the web app in Azure
- Create an **App Service** (Linux, runtime stack **.NET 10**). The Free F1 plan works for trying it out, but the
  app then sleeps when idle. Use Basic B1 or higher for **Always on**.
- In *Settings > Configuration > General settings*: set **Web sockets = On** (Blazor Server needs it) and
  **HTTPS Only = On**. Turn on **SCM Basic Auth Publishing Credentials** (needed for the publish profile).
- Optional: set the **Health check** path to `/healthz`.

### 2. App settings (Environment variables in the portal)
| Name | Value |
|---|---|
| `ConnectionStrings__Default` | `Data Source=/home/data/beerhere.db` (`/home` survives restarts and deployments) |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` (the app sits behind Azure's HTTPS proxy) |
| `WebPush__PublicKey` / `WebPush__PrivateKey` | VAPID keys for web push, see below |
| `WebPush__Subject` | `mailto:you@yourdomain` (contact address shown to push services) |
| `Osm__UserAgent` | `BeerHere/1.0 (contact: you@yourdomain)`. OpenStreetMap's usage policy requires a contact in the User-Agent |

**VAPID keys:** run the app locally once (in Development). It creates
`BeerHere/BeerHere/App_Data/vapid.json` (git-ignored). Copy the public and private key into the two settings above.
Keep the private key secret. If you change keys, everyone must re-enable notifications.

### 3. Connect GitHub to Azure
1. In the web app: *Overview > Get publish profile* (downloads an XML file).
2. In the GitHub repository: *Settings > Secrets and variables > Actions*
   - **Secret** `AZURE_WEBAPP_PUBLISH_PROFILE`: paste the whole XML file.
   - **Variable** `AZURE_WEBAPP_NAME`: the app's name (the part before `.azurewebsites.net`).
3. Optional: *Settings > Environments > production > Required reviewers* to approve each deployment by hand.

Push to `master` (or run *Actions > Deploy > Run workflow*) and the app is live at
`https://<name>.azurewebsites.net`.

## Things to know
- **SQLite means one instance.** Do not scale out to several instances. Moving to PostgreSQL/SQL Server is the
  next step if you need that (set `Database:MigrateOnStartup=false` once migrations are run separately).
- **Back up `/home/data/beerhere.db`** (it holds all users and pings).
- **Maps:** the map data cache is filled from public OpenStreetMap servers. For real traffic you need your own
  tile and Overpass source, as the public ones are not meant for heavy use.
- **Alternative hosts:** any host that runs .NET works (Fly.io, Render, a VPS). Only the last job in
  `deploy.yml` is Azure-specific.
