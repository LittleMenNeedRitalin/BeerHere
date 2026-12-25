namespace BeerHere.Services;

public static partial class EnglishTexts
{
    private static partial Dictionary<string, string> AuthTexts() => new()
    {
        // Login / Register / AuthComplete
        ["Logga in"] = "Log in",
        ["Kom in, vi har öppet 🍺"] = "Come on in, we're open 🍺",
        ["E-post"] = "Email",
        ["Lösenord"] = "Password",
        ["Inget konto än?"] = "No account yet?",
        ["Registrera dig"] = "Sign up",
        ["Det finns redan ett konto med den e-postadressen. Logga in med ditt lösenord i stället."] = "There's already an account with that email. Log in with your password instead.",
        ["Kontot är låst en stund efter för många försök. Vänta lite."] = "The account is locked for a little while after too many tries. Give it a moment.",
        ["Google gav oss ingen e-postadress, så vi kunde inte släppa in dig."] = "Google didn't give us an email address, so we couldn't let you in.",
        ["Inloggningen med Google avbröts. Försök igen."] = "The Google login was cancelled. Please try again.",
        ["Fel e-post eller lösenord."] = "Wrong email or password.",
        ["Registrera"] = "Sign up",
        ["Skaffa konto 🍺"] = "Get an account 🍺",
        ["Minst 18 år."] = "Must be 18 or older.",
        ["Visningsnamn"] = "Display name",
        ["Födelsedatum"] = "Date of birth",
        ["Minst 8 tecken."] = "At least 8 characters.",
        ["Har du redan konto?"] = "Already have an account?",
        ["Slutför konto"] = "Finish your account",
        ["Nästan klart 🎉"] = "Almost there 🎉",
        ["Två grejer till, sen är du inne."] = "Two more things and you're in.",
        ["Googles inloggning gick inte igenom."] = "The Google login didn't go through.",
        ["Försök igen"] = "Try again",
        ["Konto:"] = "Account:",
        ["Du måste vara minst 18 år."] = "You must be at least 18.",
        ["Skapa konto"] = "Create account",

        // Invite page
        ["Inbjudan till BeerHere"] = "Invitation to BeerHere",
        ["QR till BeerHere"] = "QR to BeerHere",
        ["Skanna med kameran så öppnas BeerHere."] = "Scan with the camera to open BeerHere.",
        ["🖨 Skriv ut"] = "🖨 Print",
        ["💾 Spara som klistermärke"] = "💾 Save as a sticker",
        ["Laddar…"] = "Loading…",
        ["Inbjudan funkar inte längre. Be om en ny."] = "This invitation doesn't work anymore. Ask for a new one.",
        ["Till startsidan"] = "To the start page",
        ["{0} bjuder in dig till BeerHere 🍻"] = "{0} is inviting you to BeerHere 🍻",
        ["🍺 Bli vän med {0}"] = "🍺 Become friends with {0}",
        ["Skapa konto och gå med"] = "Create an account and join",
        ["Har du redan ett konto?"] = "Already have an account?",

        // Home
        ["BeerHere – Sugen på en öl?"] = "BeerHere – Fancy a beer?",
        ["Hitta stället."] = "Find the place.",
        ["Kom igång"] = "Get started",
        ["Jag är redan med"] = "I'm already in",
        ["Hitta kvällens ställe"] = "Find tonight's spot",
        ["Pinga polarna och vänta på svar"] = "Ping your mates and wait for replies",
        ["Träffa fler"] = "Meet more people",

        // Error / NotFound
        ["Fel"] = "Error",
        ["Nu small det."] = "Well, that went pop.",
        ["Något gick fel. Försök igen."] = "Something went wrong. Please try again.",
        ["Sidan finns inte. Helt borta."] = "This page doesn't exist. Totally gone.",
        ["Gå tillbaka till"] = "Go back to the",
        ["startsidan"] = "start page",

        // GoogleButton
        ["Fortsätt med Google"] = "Continue with Google",
        ["eller"] = "or",

        // InstallNudge
        ["Installera BeerHere"] = "Install BeerHere",
        ["Lägg till BeerHere som app"] = "Add BeerHere as an app",
        ["Öppnas från hemskärmen, och du får en notis när vännerna svarar."] = "Opens from your home screen, and you get a notification when your friends reply.",
        ["Tryck på"] = "Tap the",
        ["Dela"] = "Share",
        ["-knappen"] = " button",
        ["i Safari."] = "in Safari.",
        ["Välj"] = "Choose",
        ["Lägg till på hemskärmen"] = "Add to Home Screen",
        ["Installera appen"] = "Install the app",
        ["Inte nu"] = "Not now",

        // WelcomeSetup
        ["Välkommen till BeerHere 🍻"] = "Welcome to BeerHere 🍻",
        ["Gör två grejer så du inte missar några pingar:"] = "Do two things so you don't miss any pings:",
        ["Slå på notiser"] = "Turn on notifications",
        ["Klart på den här enheten."] = "All set on this device.",
        ["Notiser är nekade av webbläsaren. Tillåt dem i webbplatsinställningarna."] = "Notifications are blocked by the browser. Allow them in the site settings.",
        ["Lägg till appen på hemskärmen först."] = "Add the app to your home screen first.",
        ["Då får du en notis när nån pingar, även om appen är stängd."] = "Then you get a notification when someone pings, even if the app is closed.",
        ["Lägg till appen på hemskärmen"] = "Add the app to your home screen",
        ["Klart."] = "Done.",
        ["i Safari och välj"] = "in Safari and choose",
        ["Då öppnas BeerHere direkt, som en vanlig app."] = "Then BeerHere opens right away, like a normal app.",
        ["Senare"] = "Later",
        ["Inställningar →"] = "Settings →",
        ["Klar 🍻"] = "Done 🍻",
        ["Du tillät inte notiser. Du kan slå på dem senare i inställningarna."] = "You didn't allow notifications. You can turn them on later in settings.",
        ["Notiserna ville inte slå på sig just nu. Försök igen i inställningarna."] = "Notifications wouldn't switch on right now. Try again in settings.",
        ["Notiserna ville inte slå på sig just nu."] = "Notifications wouldn't switch on right now.",
        ["Det går inte att installera härifrån. Prova i inställningarna eller via webbläsarens meny."] = "Installing isn't possible from here. Try in settings or via the browser menu.",
        ["Installationen funkade inte just nu."] = "The installation didn't work right now.",

        // InviteBanner / InviteCard
        ["Bjud in {0} vänner, få en öl av {1}"] = "Invite {0} friends, get a beer from {1}",
        ["{0} av {1}"] = "{0} of {1}",
        ["💌 Bjud in en vän"] = "💌 Invite a friend",
        ["🎁 Bjud in {0} vänner så bjuder {1} på en öl"] = "🎁 Invite {0} friends and {1} buys you a beer",
        ["{0} kvar till nästa öl."] = "{0} to go until the next beer.",
        ["Du har bjudit in {0} vän totalt och förtjänat {1} gratis öl. Visa notisen för {2} när ni ses."] = "You've invited {0} friend in total and earned {1} free beer. Show the notification to {2} when you meet.",
        ["Du har bjudit in {0} vänner totalt och förtjänat {1} gratis öl. Visa notisen för {2} när ni ses."] = "You've invited {0} friends in total and earned {1} free beers. Show the notification to {2} when you meet.",
        ["Du har bjudit in {0} vän totalt."] = "You've invited {0} friend in total.",
        ["Du har bjudit in {0} vänner totalt."] = "You've invited {0} friends in total.",
        ["Din inbjudningslänk"] = "Your invite link",
        ["📤 Dela"] = "📤 Share",
        ["📋 Kopiera länk"] = "📋 Copy link",
        ["📱 Visa QR"] = "📱 Show QR",
        ["Dölj QR"] = "Hide QR",
        ["Be din vän skanna med kameran så öppnas inbjudan direkt."] = "Ask your friend to scan it with their camera and the invitation opens right away.",
        ["Bli min vän på BeerHere"] = "Be my friend on BeerHere",
        ["Kom och ta en öl med mig. Gå med via min länk:"] = "Come and have a beer with me. Join via my link:",
        ["Länken är kopierad. Klistra in den i ett meddelande."] = "Link copied. Paste it into a message.",
        ["Länken är kopierad."] = "Link copied.",
        ["Kopieringen funkade inte. Markera länken och kopiera själv."] = "Copying didn't work. Select the link and copy it yourself.",

        // RankUpCelebration
        ["Ny rank: {0}"] = "New rank: {0}",
        ["Ny rank, fan vad bra"] = "New rank, nice one",
        ["Najs, fortsätt"] = "Nice, carry on",

        // DookieButton
        ["Den här är bara för ägaren och de utvalda. Syns den inte är du inte utvald, eller så finns ingen användare med rätt namn."] = "This one is only for the owner and the chosen few. If you can't see it, you're not chosen, or there's no user with the right name.",
        ["📍 Kartan"] = "📍 The map",
        ["{0} har fått det."] = "{0} got it.",

        // TopbarUser
        ["{0} olästa notiser"] = "{0} unread notifications",
        ["Notiser"] = "Notifications",
        ["Inloggad som {0}. Öppna din profil"] = "Logged in as {0}. Open your profile",
    };
}
