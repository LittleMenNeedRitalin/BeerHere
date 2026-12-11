using System.Text.RegularExpressions;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Clips;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Clips;

/// <summary>Asks the video site whether a film exists and may be shown in another site's player, and what it is called (implemented in Infrastructure).</summary>
public interface IClipChecker
{
    Task<ClipCheck> CheckAsync(string provider, string externalId, CancellationToken ct = default);
}

public sealed record ClipCheck(bool Exists, bool Embeddable, string? Title);

public sealed record ClipView(Guid Id, string Provider, string ExternalId, string Title, int Cheers, bool CheeredByMe, ClipStatus Status);

/// <summary>
/// A feed of short films from the internet, for the friends to scroll through. Anybody can suggest a film by its link; the owner approves it, and it is then shown with
/// the video site's own player (nothing is copied or saved). A film that several people report is hidden at once.
/// </summary>
public sealed partial class ClipFeedService(IClipRepository clips, IClipChecker checker, IUserRepository users, NotificationService notifications, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public const int PageSize = 6;

    [GeneratedRegex(@"(?:youtu\.be/|youtube\.com/(?:shorts/|watch\?(?:.*&)?v=|embed/|live/|v/))([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase)]
    private static partial Regex YoutubeLink();

    /// <summary>The site and the video's id from a link, or null if the link is not one we show. A bare 11-character id works too.</summary>
    public static (string Provider, string Id)? Parse(string? link)
    {
        if (string.IsNullOrWhiteSpace(link)) return null;
        link = link.Trim();
        if (link.Length == 11 && !link.Contains('/') && !link.Contains('.')) return ("youtube", link);
        var m = YoutubeLink().Match(link);
        return m.Success ? ("youtube", m.Groups[1].Value) : null;
    }

    private async Task<User> UserAsync(UserId id, CancellationToken ct) => await users.GetAsync(id, ct) ?? throw new DomainException("Hittade inte ditt konto.");

    /// <summary>Adds a film by its link. The owner's films are shown at once; everybody else's wait for approval.</summary>
    public async Task<ClipView> SuggestAsync(UserId me, string link, CancellationToken ct = default)
    {
        var self = await UserAsync(me, ct);
        var (provider, id) = Parse(link) ?? throw new DomainException("Det där är ingen YouTube-länk. Klistra in länken till klippet.");
        if (await clips.FindAsync(provider, id, ct) is not null) throw new DomainException("Det klippet finns redan.");

        var check = await checker.CheckAsync(provider, id, ct);
        if (!check.Exists) throw new DomainException("Vi hittar inte det klippet. Är länken rätt?");
        if (!check.Embeddable) throw new DomainException("Det klippet får inte visas i andra appar (ägaren har stängt av det). Välj ett annat.");

        var clip = Clip.Create(provider, id, check.Title, me, approved: self.IsSuperAdmin, clock.GetUtcNow());
        await clips.AddAsync(clip, ct);
        await unitOfWork.SaveChangesAsync(ct);

        if (!self.IsSuperAdmin)
            await notifications.NotifyManyAsync((await users.ListSuperAdminsAsync(ct)).Select(a => a.Id), NotificationKind.System, $"{self.DisplayName} föreslog ett klipp 🎬",
                clip.Title.Length > 0 ? clip.Title : "Godkänn eller ta bort det.", "/flode/hantera", ct);
        return new ClipView(clip.Id, clip.Provider, clip.ExternalId, clip.Title, 0, false, clip.Status);
    }

    /// <summary>
    /// The films for the feed: the approved ones in an order of their own for each person (the same all evening, so scrolling back works), a page at a time.
    /// </summary>
    public async Task<IReadOnlyList<ClipView>> FeedAsync(UserId me, int page, CancellationToken ct = default)
    {
        var approved = await clips.ListAsync(ClipStatus.Approved, ct);
        var order = approved.OrderBy(c => Mix(c.Id, me)).Skip(Math.Max(0, page) * PageSize).Take(PageSize).ToList();
        if (order.Count == 0) return [];
        var ids = order.Select(c => c.Id).ToList();
        var cheers = await clips.CountCheersAsync(ids, ct);
        var mine = await clips.CheeredByAsync(me, ids, ct);
        return order.Select(c => new ClipView(c.Id, c.Provider, c.ExternalId, c.Title, cheers.GetValueOrDefault(c.Id), mine.Contains(c.Id), c.Status)).ToList();
    }

    // a stable shuffle: the order depends on the film and the person, not on when the page is opened
    private static int Mix(Guid clip, UserId user)
    {
        unchecked
        {
            var h = (uint)clip.GetHashCode() * 2654435761u ^ (uint)user.Value.GetHashCode() * 40503u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            return (int)h;
        }
    }

    public async Task<int> CountApprovedAsync(CancellationToken ct = default) => (await clips.ListAsync(ClipStatus.Approved, ct)).Count;

    public async Task<(int Cheers, bool Mine)> ToggleCheerAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var clip = await clips.GetAsync(id, ct);
        if (clip is not { Status: ClipStatus.Approved }) throw new DomainException("Klippet finns inte längre.");
        var existing = await clips.FindCheerAsync(id, me, ct);
        if (existing is null) await clips.AddCheerAsync(ClipCheer.Create(id, me), ct); else clips.RemoveCheer(existing);
        await unitOfWork.SaveChangesAsync(ct);
        return ((await clips.CountCheersAsync([id], ct)).GetValueOrDefault(id), existing is null);
    }

    /// <summary>Says that a film should not be here. Three different people hide it until the owner has looked at it.</summary>
    public async Task ReportAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var clip = await clips.GetAsync(id, ct) ?? throw new DomainException("Klippet finns inte längre.");
        if (await clips.HasReportedAsync(id, me, ct)) return;
        await clips.AddReportAsync(ClipReport.Create(id, me), ct);
        await unitOfWork.SaveChangesAsync(ct);
        if (clip.Status == ClipStatus.Approved && await clips.CountReportsAsync(id, ct) >= Clip.HideAfterReports)
        {
            clip.Hide();
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    // ---- The owner ----

    private async Task RequireOwnerAsync(UserId me, CancellationToken ct)
    {
        if (!(await UserAsync(me, ct)).IsSuperAdmin) throw new DomainException("Det här är bara för appens ägare.");
    }

    /// <summary>The films waiting for approval and the ones that were hidden by reports.</summary>
    public async Task<IReadOnlyList<ClipView>> WaitingAsync(UserId me, CancellationToken ct = default)
    {
        await RequireOwnerAsync(me, ct);
        var rows = (await clips.ListAsync(ClipStatus.Pending, ct)).Concat(await clips.ListAsync(ClipStatus.Hidden, ct)).OrderBy(c => c.AddedAt).ToList();
        return rows.Select(c => new ClipView(c.Id, c.Provider, c.ExternalId, c.Title, 0, false, c.Status)).ToList();
    }

    public async Task<IReadOnlyList<ClipView>> ApprovedAsync(UserId me, CancellationToken ct = default)
    {
        await RequireOwnerAsync(me, ct);
        return (await clips.ListAsync(ClipStatus.Approved, ct)).OrderByDescending(c => c.AddedAt).Select(c => new ClipView(c.Id, c.Provider, c.ExternalId, c.Title, 0, false, c.Status)).ToList();
    }

    public async Task ApproveAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        await RequireOwnerAsync(me, ct);
        (await clips.GetAsync(id, ct) ?? throw new DomainException("Klippet finns inte längre.")).Approve();
        await clips.RemoveAllOfAsync(id, ct);   // the reports start over
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        await RequireOwnerAsync(me, ct);
        var clip = await clips.GetAsync(id, ct) ?? throw new DomainException("Klippet finns inte längre.");
        await clips.RemoveAllOfAsync(id, ct);
        clips.Remove(clip);
        await unitOfWork.SaveChangesAsync(ct);
    }
}
