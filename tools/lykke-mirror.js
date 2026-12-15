// Refreshes the Razor copy of lykkenytorget.se under Lykke/Lykke.Web/Pages/Site.
// Run:  node tools/lykke-mirror.js        (needs Node 18+; no packages)
//
// It downloads the public pages and keeps them exactly as the bar's site serves them (Squarespace), with only these changes:
//  - "@" is escaped for Razor, links to the pages we copy point to our own copy, the canonical link is removed and the pages are marked noindex;
//  - one Razor partial (_Extras: notice + prototype tag) is added before </body>;
//  - on the Lykke Live page a Razor partial (_Events) with the events the bar's staff add is placed before the ticket list.
// Pictures, scripts and fonts keep coming from the bar's own servers.
const fs = require("fs"), path = require("path");

const ORIGIN = "https://www.lykkenytorget.se";
const OUT = path.join(__dirname, "..", "Lykke", "Lykke.Web", "Pages", "Site");
// route -> file name
const PAGES = {
  "/": "Index", "/food": "Food", "/drinks": "Drinks", "/aboutus": "AboutUs",
  "/lykke-live": "LykkeLive", "/about-lykke-live": "AboutLykkeLive", "/party-at-lykke-1": "Party"
};

function convert(route, html) {
  let h = html.replace(/\r\n/g, "\n");
  h = h.replace(/@/g, "@@");                                              // Razor
  h = h.replace(/<link[^>]*rel=["']canonical["'][^>]*>/gi, "");           // do not compete with the real site in search
  h = h.replace(/<head>/i, '<head>\n<meta name="robots" content="noindex">');
  // links to pages we have go to our copy
  h = h.replace(/href=(["'])https:\/\/www\.lykkenytorget\.se(\/[^"']*)?\1/g, (m, q, p) => {
    const route2 = (p || "/").split(/[?#]/)[0].replace(/\/$/, "") || "/";
    return PAGES[route2] ? `href=${q}${p || "/"}${q}` : m;
  });
  h = h.replace(/<\/body>/i, '@await Html.PartialAsync("_Extras", Model)\n</body>');
  if (route === "/lykke-live") {
    // the section that holds the ticket widgets (a "cdk" section), which comes right after the intro section
    const marker = /<section\s[^>]*?class='page-section cdk-section/;
    if (!marker.test(h)) throw new Error("Could not find the ticket section on the Lykke Live page; the site layout has changed.");
    h = h.replace(marker, m => '@await Html.PartialAsync("_Events", Model)\n' + m);
  }
  return `@page "${route}"\n@model Lykke.Web.SiteModel\n@{ Layout = null; }\n${h}`;
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  for (const [route, name] of Object.entries(PAGES)) {
    const res = await fetch(ORIGIN + route, { headers: { "user-agent": "Mozilla/5.0 (compatible; LykkeMirror/1.0)" } });
    if (!res.ok) throw new Error(`${route}: ${res.status}`);
    const file = path.join(OUT, name + ".cshtml");
    fs.writeFileSync(file, convert(route, await res.text()), "utf8");
    console.log(route, "->", path.relative(process.cwd(), file));
  }
})().catch(e => { console.error(e.message); process.exit(1); });
