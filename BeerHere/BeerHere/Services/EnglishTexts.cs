namespace BeerHere.Services;

/// <summary>English versions of the Swedish texts in the app. The Swedish text is the key; see <see cref="Loc"/>.</summary>
public static partial class EnglishTexts
{
    /// <summary>All the texts. They live in several files (one per part of the app); the first English text given for a Swedish text wins.</summary>
    public static readonly IReadOnlyDictionary<string, string> Map = Build();

    private static Dictionary<string, string> Build()
    {
        var all = new Dictionary<string, string>();
        foreach (var part in new[] { ShellTexts(), AuthTexts(), PlaceTexts(), SocialTexts(), GameTexts(), ItemTexts(), MoreTexts() })
            foreach (var (sv, en) in part) all.TryAdd(sv, en);
        return all;
    }

    private static partial Dictionary<string, string> AuthTexts();
    private static partial Dictionary<string, string> PlaceTexts();
    private static partial Dictionary<string, string> SocialTexts();
    private static partial Dictionary<string, string> GameTexts();
    private static partial Dictionary<string, string> ItemTexts();
    private static partial Dictionary<string, string> MoreTexts();

    private static Dictionary<string, string> ShellTexts() => new()
    {
        // ----- shell -----
        ["Huvudmeny"] = "Main menu",
        ["Karta"] = "Map",
        ["Språk"] = "Language",
        ["Pingar"] = "Pings",
        ["Vänner"] = "Friends",
        ["Chatt"] = "Chat",
        ["Spel"] = "Games",
        ["Notiser"] = "Notifications",
        ["Profil"] = "Profile",
        ["Byt färgtema"] = "Change colour theme",
        ["Inställningar"] = "Settings",
        ["Logga ut"] = "Log out",
        ["Logga in"] = "Log in",
        ["Registrera"] = "Sign up",
        ["Nu small det."] = "Something broke.",
        ["Ladda om"] = "Reload",
        ["Varje rad är ett räknestycke på språket självt. Inga svenska ord: räkna dig fram till vad orden betyder."] = "Every row is a sum in the language itself. No English words: work out what the words mean by counting.",

        // ----- settings -----
        ["Inloggad som {0}. "] = "Logged in as {0}. ",
        ["Redigera profil →"] = "Edit profile →",
        ["Ge bort skins"] = "Give away skins",
        ["Översikt"] = "Overview",
        ["Läge, backup och fel"] = "Status, backup and errors",
        ["Laddar…"] = "Loading…",
        ["🌐 Språk"] = "🌐 Language",
        ["Svenska"] = "Swedish",
        ["English"] = "English",
        ["🎨 Utseende"] = "🎨 Appearance",
        ["Färgtema"] = "Colour theme",
        ["Humle"] = "Hops",
        ["Bärnsten"] = "Amber",
        ["Violett"] = "Violet",
        ["Hav"] = "Sea",
        ["Rosé"] = "Rosé",
        ["Mynta"] = "Mint",
        ["👽 Utseende"] = "👽 Look",
        ["Utseende"] = "Look",
        ["Vanligt"] = "Normal",
        ["Junji Ito är svart bläck på papper, med spiraler och ögon som stirrar, inspirerat av skräckmangan."] = "Junji Ito is black ink on paper, with spirals and staring eyes, inspired by the horror manga.",
        ["Millennium är kall svensk noir: mörkt, snöfall och en glöd av eld, inspirerat av Stieg Larssons böcker."] = "Millennium is cold Swedish noir: dark, falling snow and a glow of fire, inspired by Stieg Larsson's books.",
        ["Xenomorph är ett mörkt, kantigt utseende inspirerat av H.R. Giger. "] = "Xenomorph is a dark, angular look inspired by H.R. Giger. ",
        ["Se den i 3D →"] = "See it in 3D →",
        ["🎄 Jul"] = "🎄 Christmas",
        ["Julstämning"] = "Christmas mood",
        ["Automatiskt (1–24 dec)"] = "Automatic (1–24 Dec)",
        ["Alltid på"] = "Always on",
        ["Av"] = "Off",
        ["🗺️ Kartskin"] = "🗺️ Map skin",
        ["Kartskin"] = "Map skin",
        ["Auto"] = "Auto",
        ["❄️ Jul"] = "❄️ Christmas",
        ["Mörk"] = "Dark",
        ["📲 Lägg till på hemskärmen"] = "📲 Add to home screen",
        ["🔔 Notiser på den här enheten"] = "🔔 Notifications on this device",
        ["Servern har inte slagit på notiser än."] = "The server has not turned notifications on yet.",
        ["Webbläsaren stöder inte notiser. På iPhone: Dela → Lägg till på hemskärmen först."] = "This browser does not support notifications. On iPhone: Share → Add to Home Screen first.",
        ["Notiser är nekade av webbläsaren. Tillåt dem i webbplatsinställningarna."] = "Notifications are blocked by the browser. Allow them in the site settings.",
        ["✓ Notiser är på för den här enheten."] = "✓ Notifications are on for this device.",
        ["Ta bort de andra enheterna"] = "Remove the other devices",
        ["🔔 Skicka testnotis"] = "🔔 Send a test notification",
        ["Stäng av"] = "Turn off",
        ["Slå på notiser"] = "Turn on notifications",
        ["🔔 Vad vill du få?"] = "🔔 What do you want to get?",
        ["Tyst på natten"] = "Quiet at night",
        ["Från"] = "From",
        ["Till"] = "To",
        ["Välj"] = "Pick",
        ["Låt vänner veta när jag checkar in"] = "Let friends know when I check in",
        ["🤝 Pinga och bli pingad av okända"] = "🤝 Ping and be pinged by strangers",
        ["Du kan inte pinga okända just nu."] = "You can't ping strangers right now.",
        ["Öppen för slumpade pingar"] = "Open to random pings",
        ["Max avstånd från baren: "] = "Max distance from the bar: ",
        ["Uppdatera min position"] = "Update my position",
        ["Dela min position"] = "Share my position",
        ["🚫 Blockerade"] = "🚫 Blocked",
        ["Du har inte blockerat nån."] = "You haven't blocked anyone.",
        ["Avblockera"] = "Unblock",
        ["Föremål"] = "Items",
        ["Vänner som är på bar"] = "Friends at a bar",
        ["Utmaningar"] = "Challenges",
        ["Sparat."] = "Saved.",
        ["Notiser är på."] = "Notifications are on.",
        ["Notiser är avstängda på den här enheten."] = "Notifications are off on this device.",
        ["De andra enheterna är borttagna."] = "The other devices are removed.",
        ["Testnotis skickad. Den borde dyka upp inom några sekunder."] = "Test notification sent. It should show up within a few seconds.",
        ["Din position är uppdaterad."] = "Your position is updated.",
        ["Avblockerad."] = "Unblocked.",
        ["nyss"] = "just now",
        ["Du tillät inte notiser i webbläsaren."] = "You did not allow notifications in the browser.",
        ["Det gick inte att slå på notiser på den här enheten."] = "Could not turn notifications on for this device.",
        ["Vi hittar dig inte. Tillåt platsåtkomst i webbläsaren och försök igen."] = "We can't find you. Allow location access in the browser and try again.",
        ["för {0} min sedan"] = "{0} min ago",
        ["för {0} tim sedan"] = "{0} h ago",
        ["Du har <strong>{0} enheter</strong> registrerade för notiser, så varje notis kommer på alla. Har du fått samma notis två gånger på en och samma telefon är det troligen en gammal registrering."] = "You have <strong>{0} devices</strong> registered for notifications, so every notification arrives on all of them. If you got the same one twice on one phone, it is probably an old registration.",
        ["Är du öppen för det kan du skicka pingar till andra BeerHere-användare nära baren, och få pingar från dem. Du syns aldrig med exakt position, bara med ungefärligt avstånd."] = "If you are open to it, you can send pings to other BeerHere users near the bar, and get pings from them. You are never shown with an exact position, only an approximate distance.",
        ["Din position är uppdaterad ({0}). Den sparas bara ungefärligt, med cirka 500 meters noggrannhet."] = "Your position is updated ({0}). It is only saved roughly, to about 500 metres.",
        ["Du behöver dela din position för att få pingar. Den gäller i 12 timmar."] = "You need to share your position to get pings. It lasts 12 hours.",
    };
}
