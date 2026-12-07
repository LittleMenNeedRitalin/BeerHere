using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Items;

/// <summary>What the user can do with the skins they have: for each grade, how many they have and how many a contract needs.</summary>
public sealed record TradeUpOption(SkinGrade Grade, string GradeName, int Have, int Need, SkinGrade Result, string ResultName);

/// <summary>
/// A trade-up contract, like in the game: skins of one grade are scrapped for one skin of the next grade up. The new skin's float
/// follows the floats that went in, so clean skins in give a clean skin out.
/// </summary>
public sealed class TradeUpService(
    IInventoryRepository items,
    IUserRepository users,
    ISkinCatalog skins,
    IUnitOfWork unitOfWork)
{
    public const int Need = 10;
    public const int NeedForCovert = 5;

    /// <summary>How many skins a contract of this grade takes.</summary>
    public static int Required(SkinGrade grade) => grade == SkinGrade.Covert ? NeedForCovert : Need;

    /// <summary>The grade a contract gives. The gold items (knives and gloves) and the contraband cannot be scrapped.</summary>
    public static SkinGrade? NextGrade(SkinGrade grade) => grade switch
    {
        SkinGrade.Consumer => SkinGrade.Industrial,
        SkinGrade.Industrial => SkinGrade.MilSpec,
        SkinGrade.MilSpec => SkinGrade.Restricted,
        SkinGrade.Restricted => SkinGrade.Classified,
        SkinGrade.Classified => SkinGrade.Covert,
        SkinGrade.Covert => SkinGrade.RareSpecial,
        _ => null,
    };

    /// <summary>The opened skins that could go into a contract: not in a game, and of a grade that can be scrapped.</summary>
    public async Task<IReadOnlyList<InventoryEntry>> CandidatesAsync(UserId me, CancellationToken ct = default)
    {
        var account = await users.GetAsync(me, ct);
        return (await items.ListForUserAsync(me, ct))
            .Where(i => i is { IsSkin: true, IsOpen: true, IsLocked: false } && NextGrade(i.SkinGradeValue) is not null)
            .OrderBy(i => i.SkinGradeValue).ThenBy(i => i.Float)
            .Select(i => InventoryService.Entry(i, account)).ToList();
    }

    public async Task<IReadOnlyList<TradeUpOption>> OptionsAsync(UserId me, CancellationToken ct = default)
    {
        var have = (await CandidatesAsync(me, ct)).GroupBy(c => c.GradeName).ToDictionary(g => g.Key!, g => g.Count());
        return Enum.GetValues<SkinGrade>().Select(g => (Grade: g, Next: NextGrade(g))).Where(x => x.Next is not null)
            .Select(x => new TradeUpOption(x.Grade, SkinGrades.Name(x.Grade), have.GetValueOrDefault(SkinGrades.Name(x.Grade)), Required(x.Grade),
                x.Next!.Value, SkinGrades.Name(x.Next.Value))).ToList();
    }

    /// <summary>
    /// Scraps the skins and gives one of the next grade, closed (it is opened with the reel). The new float is the average of the floats
    /// that went in, each measured within its own skin's range, spread over the new skin's range.
    /// </summary>
    public async Task<Guid> ContractAsync(UserId me, IReadOnlyCollection<Guid> itemIds, Random? random = null, CancellationToken ct = default)
    {
        random ??= Random.Shared;
        if (itemIds.Distinct().Count() != itemIds.Count) throw new DomainException("Samma sak är med två gånger, ta bort en.");

        var chosen = new List<InventoryItem>();
        foreach (var id in itemIds)
        {
            var item = await items.GetAsync(id, ct);
            if (item is null || item.OwnerId != me) throw new DomainException("Något av föremålen ligger inte hos dig.");
            if (!item.IsSkin || !item.IsOpen) throw new DomainException("Öppna skinsen först, sen kan de skickas in.");
            if (item.IsLocked) throw new DomainException("Något av föremålen används i ett spel just nu.");
            chosen.Add(item);
        }
        if (chosen.Count == 0) throw new DomainException("Välj skins att skicka in.");

        var grade = chosen[0].SkinGradeValue;
        if (chosen.Any(i => i.SkinGradeValue != grade)) throw new DomainException("Alla skins i ett kontrakt ska vara av samma nivå.");
        var result = NextGrade(grade) ?? throw new DomainException("Den nivån går tyvärr inte att byta upp.");
        if (chosen.Count != Required(grade)) throw new DomainException($"Ett kontrakt på {SkinGrades.Name(grade)} tar exakt {Required(grade)} skins.");

        // each float measured within its own skin's range, then averaged
        var catalog = await skins.ListAsync(ct);
        var normalised = new List<double>();
        foreach (var item in chosen)
        {
            var skin = await skins.FindAsync(item.SkinId!, ct) ?? throw new DomainException("Ett av skinsen finns inte kvar i listan.");
            var span = skin.MaxFloat - skin.MinFloat;
            normalised.Add(span <= 0 ? 0 : Math.Clamp((item.Float - skin.MinFloat) / span, 0, 1));
        }

        var candidates = catalog.Where(s => s.Grade == result).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        if (candidates.Count == 0) throw new DomainException("Det finns inget skin att byta till just nu.");
        if (result == SkinGrade.RareSpecial && random.Next(100) < 30)   // the famous knives come up now and then
        {
            var famous = candidates.Where(c => BarSkins.Iconic.Contains(c.Name)).ToList();
            if (famous.Count > 0) candidates = famous;
        }
        var won = candidates[random.Next(candidates.Count)];

        var value = Math.Clamp(won.MinFloat + normalised.Average() * (won.MaxFloat - won.MinFloat), won.MinFloat, won.MaxFloat);
        var account = await users.GetAsync(me, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var created = InventoryItem.FindSkin(me, "tradeup", "Trade-up", won.ToData(), value, random.Next(1000), DateTimeOffset.UtcNow);
        foreach (var gone in chosen)
        {
            InventoryService.ClearEquipped(account, gone.Id);   // also takes it out of the showcase
            items.Remove(gone);
        }
        await items.AddAsync(created, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return created.Id;
    }
}
