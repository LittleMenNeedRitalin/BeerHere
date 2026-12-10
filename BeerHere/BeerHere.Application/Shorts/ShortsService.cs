using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Application.Safety;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Shorts;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Shorts;

/// <summary>Where the films are kept as files (implemented in Infrastructure).</summary>
public interface IShortStorage
{
    Task SaveAsync(Guid id, string extension, Stream content, CancellationToken ct = default);
    /// <summary>The path of the file, or null if it is not there.</summary>
    string? PathOf(Guid id, string extension);
    void Delete(Guid id, string extension);
}

public sealed record ShortView(Guid Id, UserSummary Author, string Caption, string? BarName, DateTimeOffset CreatedAt, int DurationMs, int Cheers, bool CheeredByMe, bool Mine, bool CanRemove);

/// <summary>A film that can be played: where it is and what it is.</summary>
public sealed record ShortFile(string Path, string ContentType);

/// <summary>Short films from a night out, shown to the maker's friends. People who have blocked each other do not see each other's films.</summary>
public sealed class ShortsService(
    IShortRepository shorts,
    IShortStorage storage,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IUserRepository users,
    NotificationService notifications,
    SafetyService safetyService,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int PageSize = 8;

    /// <summary>The kind of file by its first bytes (the name and the type the browser gives cannot be trusted): "mp4", "webm" or null.</summary>
    public static string? KindOf(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 12 && head[4] == (byte)'f' && head[5] == (byte)'t' && head[6] == (byte)'y' && head[7] == (byte)'p') return "mp4";   // also the .mov of an iPhone
        if (head.Length >= 4 && head[0] == 0x1A && head[1] == 0x45 && head[2] == 0xDF && head[3] == 0xA3) return "webm";
        return null;
    }

    private async Task<HashSet<UserId>> VisibleAuthorsAsync(UserId me, CancellationToken ct)
    {
        var friends = await friendships.ListFriendIdsAsync(me, ct);
        var blocked = (await safety.ListBlockedEitherWayAsync(me, ct)).ToHashSet();
        return [.. friends.Where(f => !blocked.Contains(f)), me];
    }

    /// <summary>Saves a film that was recorded or chosen. The content is checked by its first bytes and cut off at the size limit.</summary>
    public async Task<Guid> UploadAsync(UserId me, Stream content, int durationMs, string? caption, string? barName, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        if (await shorts.CountByAuthorSinceAsync(me, now.AddDays(-1), ct) >= Short.MaxPerDay) throw new DomainException($"Du har lagt upp {Short.MaxPerDay} filmer det senaste dygnet. Vänta lite.");

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > Short.MaxBytes) throw new DomainException("Filmen är för stor. Testa en kortare.");
        }
        var kind = KindOf(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 16))) ?? throw new DomainException("Det där verkar inte vara en film vi kan visa. Använd mp4 eller webm.");

        var film = Short.Create(me, kind, buffer.Length, durationMs, caption, barName, now);
        buffer.Position = 0;
        await storage.SaveAsync(film.Id, film.Extension, buffer, ct);
        await shorts.AddAsync(film, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return film.Id;
    }

    /// <summary>The films of the user and their friends, newest first, a page at a time. Pass the time of the last one seen to get the next page.</summary>
    public async Task<IReadOnlyList<ShortView>> FeedAsync(UserId me, DateTimeOffset? before = null, CancellationToken ct = default)
    {
        var self = await users.GetAsync(me, ct) ?? throw new DomainException("Hittade inte ditt konto.");
        var authors = await VisibleAuthorsAsync(me, ct);
        var films = await shorts.ListByAsync(authors, before, PageSize, ct);
        if (films.Count == 0) return [];

        var ids = films.Select(f => f.Id).ToList();
        var cheers = await shorts.CountLikesAsync(ids, ct);
        var mineLiked = await shorts.LikedByAsync(me, ids, ct);
        var people = (await users.GetManyAsync(films.Select(f => f.AuthorId).Distinct().ToList(), ct)).ToDictionary(u => u.Id);
        var now = clock.GetUtcNow();

        return films.Select(f => new ShortView(f.Id, people.TryGetValue(f.AuthorId, out var a) ? UserSummary.From(a, now) : UserSummary.Unknown(f.AuthorId),
            f.Caption, f.BarName, f.CreatedAt, f.DurationMs, cheers.GetValueOrDefault(f.Id), mineLiked.Contains(f.Id), f.AuthorId == me, f.AuthorId == me || self.IsSuperAdmin)).ToList();
    }

    /// <summary>The file of a film, for someone who may see it (the maker and their friends); null for everyone else, so that it looks like it does not exist.</summary>
    public async Task<ShortFile?> OpenAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var film = await shorts.GetAsync(id, ct);
        if (film is null || !(await VisibleAuthorsAsync(me, ct)).Contains(film.AuthorId)) return null;
        return storage.PathOf(film.Id, film.Extension) is { } path ? new ShortFile(path, film.ContentType) : null;
    }

    /// <summary>Gives or takes back a skål. Returns how many there are now.</summary>
    public async Task<(int Cheers, bool Mine)> ToggleCheerAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var film = await shorts.GetAsync(id, ct);
        if (film is null || !(await VisibleAuthorsAsync(me, ct)).Contains(film.AuthorId)) throw new DomainException("Filmen finns inte längre.");

        var existing = await shorts.FindLikeAsync(id, me, ct);
        if (existing is null)
        {
            await shorts.AddLikeAsync(ShortLike.Create(id, me, clock.GetUtcNow()), ct);
            await unitOfWork.SaveChangesAsync(ct);
            if (film.AuthorId != me)
            {
                var name = (await users.GetAsync(me, ct))?.DisplayName ?? "Någon";
                await notifications.NotifyAsync(film.AuthorId, NotificationKind.System, $"{name} skålade för din film 🍻", film.Caption.Length > 0 ? film.Caption : "", "/shorts", ct, TimeSpan.FromMinutes(30));
            }
        }
        else { shorts.RemoveLike(existing); await unitOfWork.SaveChangesAsync(ct); }

        var count = (await shorts.CountLikesAsync([id], ct)).GetValueOrDefault(id);
        return (count, existing is null);
    }

    /// <summary>The maker (or the owner of the app) takes a film away, and the file with it.</summary>
    public async Task RemoveAsync(UserId me, Guid id, CancellationToken ct = default)
    {
        var film = await shorts.GetAsync(id, ct) ?? throw new DomainException("Filmen finns inte längre.");
        var self = await users.GetAsync(me, ct) ?? throw new DomainException("Hittade inte ditt konto.");
        if (film.AuthorId != me && !self.IsSuperAdmin) throw new DomainException("Det är inte din film.");

        await shorts.RemoveLikesOfAsync(id, ct);
        shorts.Remove(film);
        await unitOfWork.SaveChangesAsync(ct);
        storage.Delete(film.Id, film.Extension);
    }

    /// <summary>Reports a film for moderation; the report goes to the owner like any other, and the reporter does not see that film again if they also block.</summary>
    public async Task ReportAsync(UserId me, Guid id, bool alsoBlock, CancellationToken ct = default)
    {
        var film = await shorts.GetAsync(id, ct) ?? throw new DomainException("Filmen finns inte längre.");
        if (film.AuthorId == me) throw new DomainException("Det är din egen film.");
        await safetyService.ReportAsync(me, film.AuthorId, ReportReason.Inappropriate, $"Kort film {film.Id}", alsoBlock, ct);
    }
}
