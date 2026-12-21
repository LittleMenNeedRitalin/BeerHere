namespace BeerHere.Domain.Hitster;

/// <summary>A song of the catalog: who made it, what it is called and the year it first came out.</summary>
public sealed record HitsterSong(string Key, string Artist, string Title, int Year)
{
    public override string ToString() => $"{Artist} – {Title} ({Year})";
}

/// <summary>
/// The songs the game can play. The years are the first release (not a remaster or a compilation). Where a Spotify link is added (by an admin) the song can be played
/// from the host's player; the key stays the same as long as artist and title do. The list is hand picked and can grow in the admin page.
/// </summary>
public static class HitsterCatalog
{
    public static string KeyOf(string artist, string title) => Slug(artist) + "--" + Slug(title);

    private static string Slug(string text)
    {
        var chars = text.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-').ToArray();
        return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }

    public static IReadOnlyList<HitsterSong> All { get; } = Parse(Raw);

    private static List<HitsterSong> Parse(string raw)
    {
        var songs = new List<HitsterSong>();
        var seen = new HashSet<string>();
        foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = line.Split('|');
            if (p.Length != 3 || !int.TryParse(p[2], out var year)) throw new InvalidOperationException("Fel i Hitster-katalogen: " + line);
            var key = KeyOf(p[0], p[1]);
            if (seen.Add(key)) songs.Add(new HitsterSong(key, p[0], p[1], year));
        }
        return songs;
    }

    // artist|title|year
    private const string Raw = """
Elvis Presley|Jailhouse Rock|1957
Elvis Presley|Suspicious Minds|1969
Chuck Berry|Johnny B. Goode|1958
Bill Haley & His Comets|Rock Around the Clock|1954
Little Richard|Tutti Frutti|1955
Ray Charles|Hit the Road Jack|1961
Ben E. King|Stand by Me|1961
Louis Armstrong|What a Wonderful World|1967
Roy Orbison|Oh, Pretty Woman|1964
The Animals|House of the Rising Sun|1964
The Kinks|You Really Got Me|1964
The Supremes|Baby Love|1964
Tom Jones|It's Not Unusual|1965
The Beatles|Yesterday|1965
The Beatles|Help!|1965
The Beatles|Hey Jude|1968
The Beatles|Come Together|1969
The Beatles|Let It Be|1970
The Rolling Stones|(I Can't Get No) Satisfaction|1965
The Rolling Stones|Paint It Black|1966
The Rolling Stones|Sympathy for the Devil|1968
The Who|My Generation|1965
Bob Dylan|Like a Rolling Stone|1965
Bob Dylan|Blowin' in the Wind|1963
The Beach Boys|Good Vibrations|1966
The Beach Boys|Wouldn't It Be Nice|1966
Nancy Sinatra|These Boots Are Made for Walkin'|1966
Percy Sledge|When a Man Loves a Woman|1966
The Monkees|I'm a Believer|1966
Aretha Franklin|Respect|1967
The Doors|Light My Fire|1967
Jimi Hendrix|Purple Haze|1967
Jimi Hendrix|All Along the Watchtower|1968
Otis Redding|(Sittin' On) The Dock of the Bay|1968
Marvin Gaye|I Heard It Through the Grapevine|1968
Simon & Garfunkel|Mrs. Robinson|1968
Creedence Clearwater Revival|Proud Mary|1969
Creedence Clearwater Revival|Bad Moon Rising|1969
Led Zeppelin|Whole Lotta Love|1969
David Bowie|Space Oddity|1969
Black Sabbath|Paranoid|1970
Elton John|Your Song|1970
Led Zeppelin|Stairway to Heaven|1971
Rod Stewart|Maggie May|1971
John Lennon|Imagine|1971
David Bowie|Starman|1972
Deep Purple|Smoke on the Water|1972
Elton John|Rocket Man|1972
Stevie Wonder|Superstition|1972
Aerosmith|Dream On|1973
Lynyrd Skynyrd|Sweet Home Alabama|1974
Carl Douglas|Kung Fu Fighting|1974
Kraftwerk|Autobahn|1974
ABBA|Waterloo|1974
Queen|Bohemian Rhapsody|1975
Pink Floyd|Wish You Were Here|1975
Bruce Springsteen|Born to Run|1975
Aerosmith|Sweet Emotion|1975
10cc|I'm Not in Love|1975
ABBA|Mamma Mia|1975
Queen|Somebody to Love|1976
Eagles|Hotel California|1976
ABBA|Dancing Queen|1976
ABBA|Fernando|1976
Boney M.|Daddy Cool|1976
Thin Lizzy|The Boys Are Back in Town|1976
Stevie Wonder|Sir Duke|1976
Sex Pistols|Anarchy in the U.K.|1976
Ramones|Blitzkrieg Bop|1976
Queen|We Will Rock You|1977
Fleetwood Mac|Go Your Own Way|1977
Fleetwood Mac|Dreams|1977
Bee Gees|Stayin' Alive|1977
Bee Gees|Night Fever|1977
Donna Summer|I Feel Love|1977
David Bowie|Heroes|1977
Electric Light Orchestra|Mr. Blue Sky|1977
Talking Heads|Psycho Killer|1977
Queen|Don't Stop Me Now|1978
Gloria Gaynor|I Will Survive|1978
Chic|Le Freak|1978
Earth, Wind & Fire|September|1978
Boney M.|Rivers of Babylon|1978
Bob Marley & The Wailers|Is This Love|1978
Blondie|Heart of Glass|1978
The Police|Roxanne|1978
Dire Straits|Sultans of Swing|1978
Pink Floyd|Another Brick in the Wall (Part 2)|1979
ABBA|Gimme! Gimme! Gimme! (A Man After Midnight)|1979
AC/DC|Highway to Hell|1979
The Clash|London Calling|1979
The Police|Message in a Bottle|1979
Kiss|I Was Made for Lovin' You|1979
Michael Jackson|Don't Stop 'Til You Get Enough|1979
Queen|Another One Bites the Dust|1980
ABBA|The Winner Takes It All|1980
ABBA|Super Trouper|1980
AC/DC|Back in Black|1980
Blondie|Call Me|1980
Bob Marley & The Wailers|Redemption Song|1980
Joy Division|Love Will Tear Us Apart|1980
Diana Ross|I'm Coming Out|1980
Kool & The Gang|Celebration|1980
Phil Collins|In the Air Tonight|1981
Journey|Don't Stop Believin'|1981
Soft Cell|Tainted Love|1981
The Human League|Don't You Want Me|1981
Depeche Mode|Just Can't Get Enough|1981
Rick James|Super Freak|1981
Kim Wilde|Kids in America|1981
Men at Work|Down Under|1981
Survivor|Eye of the Tiger|1982
Toto|Africa|1982
Duran Duran|Hungry Like the Wolf|1982
Dexys Midnight Runners|Come On Eileen|1982
Hall & Oates|Maneater|1982
Michael Jackson|Billie Jean|1983
Michael Jackson|Beat It|1983
Eurythmics|Sweet Dreams (Are Made of This)|1983
Cyndi Lauper|Girls Just Want to Have Fun|1983
Culture Club|Karma Chameleon|1983
Spandau Ballet|True|1983
Bonnie Tyler|Total Eclipse of the Heart|1983
Van Halen|Jump|1983
Iron Maiden|The Trooper|1983
Pat Benatar|Love Is a Battlefield|1983
Nena|99 Luftballons|1983
New Order|Blue Monday|1983
The Smiths|This Charming Man|1983
Journey|Separate Ways (Worlds Apart)|1983
Irene Cara|Flashdance... What a Feeling|1983
Prince|Purple Rain|1984
Prince|When Doves Cry|1984
Madonna|Like a Virgin|1984
Madonna|Material Girl|1984
Wham!|Last Christmas|1984
Wham!|Wake Me Up Before You Go-Go|1984
Tina Turner|What's Love Got to Do with It|1984
Bruce Springsteen|Dancing in the Dark|1984
Bruce Springsteen|Born in the U.S.A.|1984
Lionel Richie|Hello|1984
Stevie Wonder|I Just Called to Say I Love You|1984
Ray Parker Jr.|Ghostbusters|1984
Alphaville|Forever Young|1984
a-ha|Take On Me|1985
Tears for Fears|Everybody Wants to Rule the World|1985
Simple Minds|Don't You (Forget About Me)|1985
Dire Straits|Money for Nothing|1985
Kate Bush|Running Up That Hill|1985
Falco|Rock Me Amadeus|1985
Bon Jovi|Livin' on a Prayer|1986
Bon Jovi|You Give Love a Bad Name|1986
Europe|The Final Countdown|1986
Genesis|Invisible Touch|1986
Metallica|Master of Puppets|1986
Kenny Loggins|Danger Zone|1986
Prince|Kiss|1986
Run-D.M.C.|Walk This Way|1986
Beastie Boys|(You Gotta) Fight for Your Right (To Party!)|1986
Cutting Crew|(I Just) Died in Your Arms|1986
Guns N' Roses|Sweet Child o' Mine|1987
Guns N' Roses|Paradise City|1987
U2|With or Without You|1987
Whitney Houston|I Wanna Dance with Somebody|1987
Madonna|La Isla Bonita|1987
Rick Astley|Never Gonna Give You Up|1987
Def Leppard|Pour Some Sugar on Me|1987
Roxette|It Must Have Been Love|1987
The Cure|Just Like Heaven|1987
Starship|Nothing's Gonna Stop Us Now|1987
Roxette|The Look|1988
Roxette|Listen to Your Heart|1988
Bobby McFerrin|Don't Worry Be Happy|1988
Neneh Cherry|Buffalo Stance|1988
Madonna|Like a Prayer|1989
Billy Joel|We Didn't Start the Fire|1989
Technotronic|Pump Up the Jam|1989
Depeche Mode|Enjoy the Silence|1990
Vanilla Ice|Ice Ice Baby|1990
MC Hammer|U Can't Touch This|1990
Sinéad O'Connor|Nothing Compares 2 U|1990
Nirvana|Smells Like Teen Spirit|1991
Pearl Jam|Alive|1991
R.E.M.|Losing My Religion|1991
Metallica|Enter Sandman|1991
Roxette|Joyride|1991
Army of Lovers|Crucified|1991
Bryan Adams|(Everything I Do) I Do It for You|1991
Massive Attack|Unfinished Sympathy|1991
Nirvana|Lithium|1992
Radiohead|Creep|1992
Rage Against the Machine|Killing in the Name|1992
Whitney Houston|I Will Always Love You|1992
Eric Clapton|Tears in Heaven|1992
Ace of Base|All That She Wants|1992
Snap!|Rhythm Is a Dancer|1992
Dr. Alban|It's My Life|1992
Haddaway|What Is Love|1993
2 Unlimited|No Limit|1993
Beck|Loser|1993
Lenny Kravitz|Are You Gonna Go My Way|1993
The Cranberries|Zombie|1994
Green Day|Basket Case|1994
Blur|Parklife|1994
The Notorious B.I.G.|Juicy|1994
Snoop Dogg|Gin and Juice|1994
Mariah Carey|All I Want for Christmas Is You|1994
Weezer|Buddy Holly|1994
Rednex|Cotton Eye Joe|1994
E-Type|Set the World on Fire|1994
Portishead|Glory Box|1994
Sheryl Crow|All I Wanna Do|1994
Oasis|Wonderwall|1995
Coolio|Gangsta's Paradise|1995
2Pac|California Love|1995
Alanis Morissette|You Oughta Know|1995
Joan Osborne|One of Us|1995
Take That|Back for Good|1995
Oasis|Don't Look Back in Anger|1996
Spice Girls|Wannabe|1996
Fugees|Killing Me Softly|1996
The Cardigans|Lovefool|1996
The Prodigy|Firestarter|1996
Gala|Freed from Desire|1996
Blur|Song 2|1997
Celine Dion|My Heart Will Go On|1997
Aqua|Barbie Girl|1997
Robyn|Show Me Love|1997
Eagle-Eye Cherry|Save Tonight|1997
Daft Punk|Around the World|1997
The Chemical Brothers|Block Rockin' Beats|1997
Green Day|Good Riddance (Time of Your Life)|1997
Savage Garden|Truly Madly Deeply|1997
Britney Spears|...Baby One More Time|1998
Backstreet Boys|Everybody (Backstreet's Back)|1997
The Offspring|Pretty Fly (for a White Guy)|1998
Eiffel 65|Blue (Da Ba Dee)|1998
Cher|Believe|1998
Vengaboys|We Like to Party!|1998
Backstreet Boys|I Want It That Way|1999
TLC|No Scrubs|1999
Dr. Dre|Still D.R.E.|1999
Red Hot Chili Peppers|Californication|1999
Christina Aguilera|Genie in a Bottle|1999
Lou Bega|Mambo No. 5 (A Little Bit of...)|1999
Ricky Martin|Livin' la Vida Loca|1999
Santana|Smooth|1999
Shania Twain|Man! I Feel Like a Woman!|1999
Eminem|Stan|2000
OutKast|Ms. Jackson|2000
Coldplay|Yellow|2000
Daft Punk|One More Time|2000
U2|Beautiful Day|2000
The Hives|Hate to Say I Told You So|2000
Alcazar|Crying at the Discoteque|2000
The Strokes|Last Nite|2001
Linkin Park|In the End|2001
Alicia Keys|Fallin'|2001
Destiny's Child|Survivor|2001
Eminem|Lose Yourself|2002
Justin Timberlake|Cry Me a River|2002
Coldplay|Clocks|2002
Sean Paul|Get Busy|2002
The Knife|Heartbeats|2002
Håkan Hellström|Känn ingen sorg för mig Göteborg|2002
OutKast|Hey Ya!|2003
Beyoncé|Crazy in Love|2003
Britney Spears|Toxic|2003
The White Stripes|Seven Nation Army|2003
The Killers|Mr. Brightside|2003
Linkin Park|Numb|2003
Evanescence|Bring Me to Life|2003
50 Cent|In da Club|2003
The Black Eyed Peas|Where Is the Love?|2003
Kelly Clarkson|Since U Been Gone|2004
Green Day|American Idiot|2004
Franz Ferdinand|Take Me Out|2004
Usher|Yeah!|2004
Eric Prydz|Call on Me|2004
Arctic Monkeys|I Bet You Look Good on the Dancefloor|2005
Gorillaz|Feel Good Inc.|2005
Kanye West|Gold Digger|2005
Gwen Stefani|Hollaback Girl|2005
The Pussycat Dolls|Don't Cha|2005
Darin|Step Up|2005
Amy Winehouse|Rehab|2006
Gnarls Barkley|Crazy|2006
Shakira|Hips Don't Lie|2006
Muse|Supermassive Black Hole|2006
Justin Timberlake|SexyBack|2006
Nelly Furtado|Maneater|2006
Mando Diao|Gloria|2006
Basshunter|Boten Anna|2006
Lordi|Hard Rock Hallelujah|2006
Scissor Sisters|I Don't Feel Like Dancin'|2006
Rihanna|Umbrella|2007
MGMT|Kids|2007
Kanye West|Stronger|2007
Mika|Grace Kelly|2007
Robyn|With Every Heartbeat|2007
September|Cry for You|2007
Lady Gaga|Poker Face|2008
Beyoncé|Single Ladies (Put a Ring on It)|2008
Coldplay|Viva la Vida|2008
Kings of Leon|Sex on Fire|2008
Taylor Swift|Love Story|2008
Agnes|Release Me|2008
Lady Gaga|Bad Romance|2009
Kesha|Tik Tok|2009
The Black Eyed Peas|I Gotta Feeling|2009
Jay-Z|Empire State of Mind|2009
Jason Derulo|Whatcha Say|2009
Alexander Rybak|Fairytale|2009
Adele|Rolling in the Deep|2010
Katy Perry|Firework|2010
Bruno Mars|Just the Way You Are|2010
Shakira|Waka Waka (This Time for Africa)|2010
Foster the People|Pumped Up Kicks|2010
Robyn|Dancing On My Own|2010
Adele|Someone Like You|2011
Gotye|Somebody That I Used to Know|2011
Maroon 5|Moves Like Jagger|2011
Carly Rae Jepsen|Call Me Maybe|2011
David Guetta|Titanium|2011
Avicii|Levels|2011
Lykke Li|I Follow Rivers|2011
Eric Saade|Popular|2011
Veronica Maggio|Jag kommer|2011
Rihanna|Diamonds|2012
PSY|Gangnam Style|2012
Imagine Dragons|Radioactive|2012
Bruno Mars|Locked Out of Heaven|2012
Mumford & Sons|I Will Wait|2012
Passenger|Let Her Go|2012
Loreen|Euphoria|2012
Swedish House Mafia|Don't You Worry Child|2012
Icona Pop|I Love It|2012
Zedd|Clarity|2012
Daft Punk|Get Lucky|2013
Pharrell Williams|Happy|2013
Lorde|Royals|2013
Katy Perry|Roar|2013
Arctic Monkeys|Do I Wanna Know?|2013
OneRepublic|Counting Stars|2013
Hozier|Take Me to Church|2013
Avicii|Wake Me Up|2013
Tove Lo|Habits (Stay High)|2013
Ellie Goulding|Burn|2013
Mark Ronson|Uptown Funk|2014
Ed Sheeran|Thinking Out Loud|2014
Taylor Swift|Shake It Off|2014
Sia|Chandelier|2014
Sam Smith|Stay With Me|2014
Calvin Harris|Summer|2014
Galantis|Runaway (U & I)|2014
Conchita Wurst|Rise Like a Phoenix|2014
Adele|Hello|2015
The Weeknd|Can't Feel My Face|2015
Drake|Hotline Bling|2015
Wiz Khalifa|See You Again|2015
Zara Larsson|Lush Life|2015
Måns Zelmerlöw|Heroes|2015
Ed Sheeran|Shape of You|2017
Luis Fonsi|Despacito|2017
Imagine Dragons|Believer|2017
Travis Scott|SICKO MODE|2018
Netta|Toy|2018
The Weeknd|Blinding Lights|2019
Post Malone|Circles|2019
Billie Eilish|bad guy|2019
Dua Lipa|Don't Start Now|2019
Duncan Laurence|Arcade|2019
Dua Lipa|Levitating|2020
Olivia Rodrigo|drivers license|2021
Harry Styles|As It Was|2022
""";
}
