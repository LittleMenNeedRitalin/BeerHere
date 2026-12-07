using BeerHere.Application.Friends;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Safety;

public sealed class SafetyService(
    ISafetyRepository safety,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task BlockAsync(UserId blocker, UserId blocked, CancellationToken ct = default)
    {
        if (blocker == blocked) throw new DomainException("Det går inte att blockera sig själv.");
        if (await users.GetAsync(blocked, ct) is null) throw new DomainException("Vi hittar ingen sådan person.");
        if (await safety.FindBlockAsync(blocker, blocked, ct) is not null) return;

        await safety.AddBlockAsync(Block.Create(blocker, blocked, clock.GetUtcNow()), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task UnblockAsync(UserId blocker, UserId blocked, CancellationToken ct = default)
    {
        if (await safety.FindBlockAsync(blocker, blocked, ct) is not { } block) return;
        safety.RemoveBlock(block);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<UserSummary>> ListBlockedAsync(UserId blocker, CancellationToken ct = default)
    {
        var blocks = await safety.ListBlocksByAsync(blocker, ct);
        var people = await users.GetManyAsync(blocks.Select(b => b.BlockedId).ToList(), ct);
        return people.Select(u => UserSummary.From(u, clock.GetUtcNow())).OrderBy(u => u.DisplayName).ToList();
    }

    /// <summary>
    /// Stores a report for moderation. When enough different people report the same user within a week,
    /// that user is automatically stopped from sending pings to strangers until reviewed.
    /// </summary>
    public async Task ReportAsync(UserId reporter, UserId reported, ReportReason reason, string? details, bool alsoBlock, CancellationToken ct = default)
    {
        var target = await users.GetAsync(reported, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var now = clock.GetUtcNow();

        await safety.AddReportAsync(Report.Create(reporter, reported, reason, details, now), ct);
        if (alsoBlock && reporter != reported && await safety.FindBlockAsync(reporter, reported, ct) is null)
            await safety.AddBlockAsync(Block.Create(reporter, reported, now), ct);
        await unitOfWork.SaveChangesAsync(ct);

        var reporters = await safety.CountDistinctReportersAsync(reported, now - Report.AutoRestrictWindow, ct);
        if (reporters >= Report.AutoRestrictThreshold && !target.RandomPingsRestricted)
        {
            target.RestrictRandomPings();
            await unitOfWork.SaveChangesAsync(ct);
        }
    }
}
