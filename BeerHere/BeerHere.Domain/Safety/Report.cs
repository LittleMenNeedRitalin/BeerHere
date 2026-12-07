using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Safety;

public enum ReportReason { Harassment, Spam, FakeProfile, Inappropriate, Other }

/// <summary>A user report, kept for moderation.</summary>
public sealed class Report : AggregateRoot<Guid>
{
    public const int DetailsMaxLength = 500;

    /// <summary>Distinct reporters within <see cref="AutoRestrictWindow"/> that restrict a user from sending random pings.</summary>
    public const int AutoRestrictThreshold = 3;
    public static readonly TimeSpan AutoRestrictWindow = TimeSpan.FromDays(7);

    private Report() { }

    private Report(UserId reporter, UserId reported, ReportReason reason, string? details, DateTimeOffset now) : base(Guid.NewGuid())
    {
        ReporterId = reporter;
        ReportedId = reported;
        Reason = reason;
        Details = details;
        CreatedAt = now;
    }

    public UserId ReporterId { get; private set; }
    public UserId ReportedId { get; private set; }
    public ReportReason Reason { get; private set; }
    public string? Details { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Report Create(UserId reporter, UserId reported, ReportReason reason, string? details, DateTimeOffset now)
    {
        if (reporter == reported) throw new DomainException("Det går inte att rapportera sig själv.");
        details = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        if (details is { Length: > DetailsMaxLength })
            throw new DomainException($"Beskrivningen får vara högst {DetailsMaxLength} tecken.");
        return new Report(reporter, reported, reason, details, now);
    }
}
