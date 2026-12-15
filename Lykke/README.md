# Lykke Nytorget: copy of the site with an events admin

A separate app (not part of BeerHere). It serves a copy of lykkenytorget.se **exactly as it looks today**, and adds one thing:
the people in charge can post concerts, events and a notice themselves.

- **The pages** are Razor pages under `Lykke.Web/Pages/Site`, generated from the live site by `node tools/lykke-mirror.js`.
  Pictures, scripts and fonts still come from the bar's own servers. The only changes to their pages: `@` escaped for Razor,
  links to copied pages point to our copy, canonical link removed, `noindex`, and two Razor partials added
  (`_Events` before the ticket list on Lykke Live, `_Extras` for the notice and the small "proposal" tag).
  Pages we have not copied (shop, jobs, ...) redirect to the real site.
- **Admin** is at `/admin` (Razor pages, cookie login, antiforgery, rate limited). Without `Lykke:AdminKey` (at least 8 characters)
  nobody can log in. What is saved goes to `Lykke:ContentFile` (in Docker `/data/lykke-content.json`).
- **Refreshing the copy** when the bar changes its site: run the script again and review `git diff`.
- **Private tag:** the "Förslag · inte den officiella sidan" tag disappears with `Site:PrototypeNote=false`.

## Run locally
```
cd Lykke/Lykke.Web
dotnet user-secrets set "Lykke:AdminKey" "<a long password>"
dotnet run
```

## Settings
| Key | Meaning |
|---|---|
| `Lykke:AdminKey` | Admin password. Empty = editing off. |
| `Lykke:ContentFile` | Where notice and events are stored. |
| `DataProtection:KeysPath` | Where login keys are kept (keep it on the data volume). |
| `Site:PrototypeNote` | `false` hides the proposal tag. |
| `Site:ScriptsBase` | The bar's script address, if the hosting service changes it. |

## Deploy
`docker build -t lykke-web Lykke`, run with a volume on `/data` and put it behind its own domain (for example a second site in the Caddyfile).
Not wired into `deploy.yml` on purpose.
