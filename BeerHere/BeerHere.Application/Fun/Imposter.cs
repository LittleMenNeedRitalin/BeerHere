namespace BeerHere.Application.Fun;

/// <summary>The words of the drinking game Imposter, in groups. Everyone but the imposter gets the same word.</summary>
public static class ImposterWords
{
    public static readonly IReadOnlyDictionary<string, string[]> Categories = new Dictionary<string, string[]>
    {
        ["Mat"] = ["Pizza", "Köttbullar", "Falafel", "Sushi", "Pannkakor", "Tacos", "Lasagne", "Hamburgare", "Räkor", "Kanelbulle", "Gravad lax", "Ramen", "Kebab", "Pommes", "Glass", "Chips", "Popcorn", "Smörgåstårta", "Surströmming", "Raggmunk", "Falukorv", "Prinsesstårta", "Nachos", "Dumplings", "Ostbågar"],
        ["Djur"] = ["Älg", "Katt", "Pingvin", "Giraff", "Haj", "Uggla", "Kamel", "Delfin", "Krokodil", "Igelkott", "Räv", "Panda", "Hamster", "Gorilla", "Bäver", "Flodhäst", "Papegoja", "Bläckfisk", "Lejon", "Varg", "Mås", "Groda", "Känguru", "Sengångare", "Elefant"],
        ["Platser"] = ["Systembolaget", "Flygplats", "Bastu", "Tunnelbana", "Pizzeria", "Kyrka", "Biograf", "Skidbacke", "Strand", "Lekpark", "Bibliotek", "Ikea", "Pub", "Nattklubb", "Gym", "Sjukhus", "Camping", "Pariserhjul", "Skola", "Tågstation", "Fotbollsstadion", "Slott", "Bowlinghall", "Karaokebar", "Tvättstuga"],
        ["Filmer och serier"] = ["Titanic", "Shrek", "Harry Potter", "Pulp Fiction", "Frost", "Matrix", "Jurassic Park", "Game of Thrones", "Breaking Bad", "Star Wars", "Ringenes herre", "Toy Story", "Lejonkungen", "Gladiator", "Fight Club", "Pirates of the Caribbean", "Friends", "Simpsons", "Stranger Things", "Bamse", "Mamma Mia", "Squid Game", "Barbie", "Top Gun", "Home Alone"],
        ["Dryck och bar"] = ["Mojito", "Gin & tonic", "Guinness", "IPA", "Pilsner", "Rosé", "Tequila", "Jägermeister", "Cider", "Whisky", "Shots", "Glögg", "Julmust", "Snaps", "Champagne", "Margarita", "Aperol Spritz", "Baileys", "Fireball", "Sangria", "Cuba Libre", "Espresso Martini", "Vodka", "Rom", "Lättöl"],
        ["Sverige"] = ["Midsommar", "Fika", "Allemansrätten", "Volvo", "ABBA", "Dalahäst", "Lucia", "Melodifestivalen", "Stockholm", "Kiruna", "Visby", "Göteborg", "Sälen", "Vasaloppet", "Lördagsgodis", "Kräftskiva", "Lagom", "Swish", "Gotland", "Ystad", "Dagens lunch", "Bullerbyn", "Pippi Långstrump", "Spotify", "Nobelpriset"],
        ["Yrken"] = ["Lärare", "Brandman", "Frisör", "Kock", "Pilot", "Läkare", "Polis", "Bartender", "Rörmokare", "Snickare", "Journalist", "Astronaut", "Bonde", "Detektiv", "Tandläkare", "DJ", "Dykare", "Taxichaufför", "Trollkarl", "Fotbollsspelare", "Pirat", "Barista", "Vaktmästare", "Programmerare", "Servitör"],
        ["Prylar"] = ["Paraply", "Gitarr", "Cykel", "Trädgårdsslang", "Kaffekopp", "Mobil", "Spegel", "Tandborste", "Skruvmejsel", "Ficklampa", "Plånbok", "Ryggsäck", "Sax", "Borrmaskin", "Kudde", "Klocka", "Solglasögon", "Lego", "Dammsugare", "Tält", "Grill", "Nycklar", "Hörlurar", "Hammare", "Badkar"],
        ["Aktiviteter"] = ["Dansa", "Simma", "Bowla", "Karaoke", "Poker", "Biljard", "Camping", "Fiska", "Yoga", "Skidåkning", "Vandra", "Städa", "Baka", "Sova", "Bada bastu", "Träna", "Måla", "Dartkast", "Rida", "Segla", "Klättra", "Plocka svamp", "Bråka", "Flirta", "Spela fotboll"],
        ["Kvällen ute"] = ["Taxikö", "Vakten", "Garderoben", "Toalettkön", "Baren", "Efterfest", "Bakfylla", "Dansgolvet", "Stamkund", "Notan", "Shotsrunda", "DJ-båset", "Ölspill", "Pantburk", "Nattmat", "Kebabrulle", "Sista ropet", "VIP-rep", "Förfest", "Taxi hem"],
    };

    public static IReadOnlyList<string> Names => [.. Categories.Keys];
}

/// <summary>One round of Imposter: a word for everyone but the imposters, and who starts.</summary>
public sealed record ImposterDeal(string Category, string Word, IReadOnlySet<int> Imposters, int Starter)
{
    public const int MinPlayers = 3;
    public const int MaxPlayers = 12;

    /// <summary>How many imposters are allowed: one for a small group, up to a third of a bigger one.</summary>
    public static int MaxImposters(int players) => Math.Max(1, players / 3);

    /// <summary>
    /// Deals a round. <paramref name="category"/> is a name from <see cref="ImposterWords.Names"/>, or null for any. The imposters are picked at random among the
    /// players (by position, from 0), and so is who starts the clues. A word that was <paramref name="recent"/> is avoided when there is another.
    /// </summary>
    public static ImposterDeal Create(int players, int imposters, string? category, Random random, IReadOnlyCollection<string>? recent = null)
    {
        if (players is < MinPlayers or > MaxPlayers) throw new ArgumentOutOfRangeException(nameof(players), $"Det ska vara {MinPlayers} till {MaxPlayers} spelare.");
        if (imposters < 1 || imposters > MaxImposters(players)) throw new ArgumentOutOfRangeException(nameof(imposters), "Fel antal imposters för den gruppen.");

        var names = ImposterWords.Names;
        var chosen = category is not null && ImposterWords.Categories.ContainsKey(category) ? category : names[random.Next(names.Count)];
        var words = ImposterWords.Categories[chosen];
        var fresh = words.Where(w => recent is null || !recent.Contains(w)).ToArray();
        var word = (fresh.Length > 0 ? fresh : words)[random.Next(fresh.Length > 0 ? fresh.Length : words.Length)];

        var order = Enumerable.Range(0, players).OrderBy(_ => random.Next()).ToList();
        return new ImposterDeal(chosen, word, order.Take(imposters).ToHashSet(), random.Next(players));
    }
}
