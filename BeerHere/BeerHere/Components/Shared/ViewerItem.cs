namespace BeerHere.Components.Shared;

/// <summary>One picture or film in the full-screen viewer.</summary>
public sealed record ViewerItem(string Src, string Caption, string Alt, bool IsVideo = false);
