namespace BeerHere.Infrastructure.Operations;

/// <summary>Settings for the nightly copy of the database (section "Backup").</summary>
public sealed class BackupOptions
{
    public const string SectionName = "Backup";

    public bool Enabled { get; set; } = true;

    /// <summary>The hour (Swedish time) when the nightly copy is made.</summary>
    public int Hour { get; set; } = 3;

    /// <summary>How many copies to keep, newest first. One a night, so 14 is two weeks.</summary>
    public int Keep { get; set; } = 14;

    /// <summary>Where the copies are stored. Default: a "backups" folder next to the database (on the data volume).</summary>
    public string? Directory { get; set; }

    /// <summary>A second place for every copy, for example another disk or a mounted network folder. Empty = none.</summary>
    public string? CopyTo { get; set; }
}
