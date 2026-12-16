using Lykke.Web;


namespace Lykke.Web.Tests;

public class PreviewDraftTests
{
    private static LykkeLive Sample() => new(new LykkeBanner(true, "Stängt fredag", ""), [new LykkeEvent("", "2030-05-01", "20:00", "concert", "Band", "", "")]);

    [Fact]
    public void A_draft_is_cleaned_and_kept_for_a_while()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
        var drafts = new PreviewDraft(time);
        Assert.Null(drafts.Get());
        drafts.Set(Sample());
        Assert.Equal("Stängt fredag", drafts.Get()!.Banner.Text);
        time.Advance(TimeSpan.FromMinutes(29));
        Assert.NotNull(drafts.Get());
        time.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(drafts.Get());
    }

    [Fact]
    public void A_draft_never_changes_what_is_saved()
    {
        var store = new LykkeStore();
        var before = store.Get();
        new PreviewDraft(TimeProvider.System).Set(Sample());
        Assert.Equal(before, store.Get());
    }
}

internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan by) => now += by;
}
