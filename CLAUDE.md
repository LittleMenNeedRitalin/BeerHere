# BeerHere: so här jobbar vi

BeerHere är en privat Blazor Server-app (.NET 10, EF Core + SQLite, clean architecture) för en vänkrets: hitta barer, pinga vänner, samla stämplar, skins, spel och skämt. Ägaren heter Abbe (super admin). Den här filen sammanfattar hur han jobbar och vad som gäller, så att varje ny session börjar med rätt sammanhang.

## Hur Abbe vill ha det

- **Svara alltid på svenska.** Kod, kommentarer i koden och identifierare är på engelska, men allt som skrivs till honom och all text i appens gränssnitt är svenska.
- **Han skriver kort och förväntar sig att man sätter igång.** "kör", "fixa detta", "bygg", "ja men kör" betyder: gör det, utan följdfrågor. Fråga bara när ett beslut verkligen är hans (till exempel vem som får åtkomst, eller en regel som kan tolkas på flera sätt).
- **Han committar själv.** Committa aldrig om han inte uttryckligen ber om det. Jobba i sammanhängande bitar ("en commit i taget") och säg vilka filer som hör ihop, så att han kan dela upp dem.
- **Stegvis.** När en lista med idéer eller flera uppgifter finns: ta ett steg i taget, rapportera, och gå vidare. Ge en rekommendation i stället för en lång uppräkning.
- **Han blir otålig om det tar lång tid.** Skriv en kort statusrad vad du gör, hellre än tystnad. Bygg inget dåligt: han vill ha "storheter", alltså hög kvalitet, men snabbt.
- **Rapportera ärligt.** Säg vad som är verifierat och vad som bara provats i en testsida. Säg om tester inte kunnat köras. Överdriv inte.
- **Han bygger gärna fler funktioner än man tror och byter ofta fokus.** Notera nya önskemål mitt i ett arbete, avsluta det du håller på med, och ta upp det nya efteråt.
- **Det Copilot bygger granskas.** Han använder ibland GitHub Copilot parallellt. Titta i `git log` och `git status` innan du antar något, läs vad som lagts till, och rätta fel (till exempel avklippta HTML-taggar eller CSS som aldrig refererar till sin bild).
- **Tonen i appen är lekfull men mjuk.** Minimalt med text i gränssnittet, snälla formuleringar, inga hårda ord.

## Saker som gäller i appen

- **Mynt är bara virtuella.** De har inget värde utanför appen. Inga riktiga pengar.
- **Privat app.** CS/Valve-material (skins, modeller, ljud) är OK att använda här.
- **Rör aldrig produktionsdatabasen.** Allt data i produktion skapas av appen själv (seedare, migrationer vid start). Skriv inga skript som pratar med den.
- **Personuppgifter är privata.** Ägarens e-post och namn ska inte med i anrop till externa tjänster.
- **Åtkomst får inte bygga på visningsnamn** (de är inte unika och kan ändras). Kretsen runt dookie-skämtet, den hemliga kartan och goth-temat (Hampusstonemountain, Bantman) identifieras idag på namn: det är en känd svaghet som bör bytas mot id eller en flagga som bara ägaren kan sätta.
- **Skins är kuraterade:** bara knivar, handskar och toppvapen (AK-47, AWP, M4A4, M4A1-S, Desert Eagle och liknande) av en viss raritet.

## Arkitektur i korthet

- `BeerHere.Domain` (entiteter, regler, repository-gränssnitt), `BeerHere.Application` (tjänster), `BeerHere.Infrastructure` (EF, webbanrop, bakgrundstjänster), `BeerHere` (Blazor-sidor, endpoints, `wwwroot`), `BeerHere.Client`, tester i `BeerHere.Domain.Tests` och `BeerHere.Infrastructure.Tests`.
- Sidor anropar tjänster via `ServiceRunner` (`Run.UseAsync<Tjänst, Resultat>(s => ...)`) och hämtar användaren via `CurrentUser.RequireIdAsync()`.
- Realtid för spel: `IGameEvents` (Publish/Subscribe per spel-id). Notiser: `NotificationService` (kategorier som kan stängas av, tysta timmar, dedupe).
- Tid: använd alltid `TimeProvider`. Svensk tid och svenskt kalenderår via `SwedenTime`.
- Migrationer körs vid start. Varje ändring av modellen behöver en ny migration.
- Distribution: Docker-image via GitHub Actions, Caddy framför, data i `/data` (databas, nycklar, `quiz-state.json`, `shorts/`). Se `DEPLOY.md`.
- 3D-modeller, texturer och ljud ligger i `BeerHere/BeerHere/models` och skapas av skript i `tools/` (`export-knives.js`, `export-weapons.js`, `export-paint.js`, `export-sounds.js`, `compress-models.js`) ur en installerad CS2.

## Praktiska fallgropar på den här datorn (Windows, Git Bash)

- **Backslash äts i `bash`.** Regex med `\b`, `\d`, `\p{L}` och Windows-sökvägar blir fel i `sed`, `node -e` och heredocs. Skriv hellre en JS-fil med verktyget Write (och `String.raw`), eller använd Edit. Använd `C:/`-sökvägar i node.
- **Radslut (CRLF).** Många filer har CRLF. Vid textersättning i skript: normalisera `\r\n` till `\n`, ersätt, och skriv tillbaka med samma radslut.
- **Heredocs med apostrofer kan haverera** i verktyget. Skriv filer med Write.
- **Appen körs ofta i Visual Studio och låser DLL-filer.** Då går inte webbprojektet att bygga som vanligt: bygg till en egen mapp (`dotnet build BeerHere/BeerHere/BeerHere.csproj -o <mapp>`). Testprojekten och bibliotekens projekt går att bygga som vanligt.
- **Testkörning kan vägras** ("You must install or update .NET", ASP.NET 10.0.16 utan matchande runtime). Lösning: lägg `"applyPatches": false` i `bin/Debug/net10.0/BeerHere.Infrastructure.Tests.runtimeconfig.json` (bara i bin, inte i källkoden) och kör `dotnet test <projekt> --no-build`.
- **`dotnet ef migrations add`** bygger webbprojektet och faller när filerna är låsta. Sätt miljövariabeln `OutDir` till en tom mapp, till exempel `export OutDir='C:\temp\ef\'`, kör kommandot i `BeerHere/BeerHere`, och `unset OutDir` efteråt. Kontrollera att migrationen inte är tom och att `dotnet test` inte klagar på "pending model changes".
- **Tester:** xunit, `TestApp` (SQLite-fil, `ManualTimeProvider`, falska tjänster), `await _app.RunAsync(sp => ...)`. Skriv tester till varje ny tjänst, och kör hela sviten innan du säger att något är klart.
- **Testbilder:** headless Edge (`--use-angle=swiftshader --enable-unsafe-swiftshader`) och en liten lokal server i `AppData/Local/Temp/glbtest` har använts för att se 3D-vyer, kort och teman. Tid i headless läge går inte att lita på för animationer: använd `puppeteer-core` med riktig tid.

## Nuläge och sådant som är bra att veta

- **Musikquiz på Riggan:** Copilot byggde ett live-quiz ("Musikquiz 10/12" av Johan Pahlbäck): `Quiz/` (QuizHub, QuizData, QuizRoles), sidorna `/quiz`, `/quiz/host`, `quiz.js` (Spotify-spelare), `css/quiz.css`. Värden styr frågor och musik, lagen svarar på sina telefoner, rättningen är överseende och värden kan sätta poäng. Staten sparas nu i `Quiz:StateFile` så att en omstart inte tappar lag och svar. Värdar utses av en admin på `/quiz/host`. Spotify spelar bara 30 sekunder om värden inte är inloggad där.
- **Riggan** (Kungsgatan 16, vid biografen Rigoletto, ägs som Bistro Rigoletto förr) ligger i OpenStreetMap som restaurang (`osm:node/1814837305`), så sökningen hittar den inte som bar. Den är därför tillagd som egen plats, och `BarProfileService` läser dess webbplats (`riggansthlm.se`) och menyer (PDF) och sparar kontaktuppgifter, öppettider och menyrader i `BarProfiles`.
- **Idéer som godkänts men inte byggts:** Barens kung, uppdrag och streaks, "kvällen i siffror", turneringar, backup och admin-översikt, stickers och namnlappar, Shorts (korta filmer från kvällen, bara för vänner).
- **Wrapped** byggdes och togs bort på hans begäran.
