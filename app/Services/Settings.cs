using System.Text.Json;

namespace LinpackOC.Services;

/// <summary>Small preferences kept between launches.</summary>
public sealed class Settings
{
    static readonly string FilePath = Path.Combine(SystemInfo.DataFolder, "settings.json");

    public int Mode { get; set; } = 1;
    public bool CautionAccepted { get; set; }
    public int PrimeMode { get; set; } = 1;
    /// <summary>0 = LINPACK, 1 = PYPrime.</summary>
    public int Tab { get; set; }

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        try { History.Write(FilePath, this); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
