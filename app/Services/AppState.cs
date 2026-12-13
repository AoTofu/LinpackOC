namespace LinpackOC.Services;

/// <summary>History and settings shared by both test pages, so neither overwrites the other's records.</summary>
public static class AppState
{
    public static History History { get; } = new();
    public static Settings Settings { get; } = Settings.Load();
}
