namespace Statusinator.Models;

public enum HealthLevel
{
    Operational,
    Degraded,
    PartialOutage,
    MajorOutage,
    Unknown
}

public sealed record ComponentHealth(
    string Name,
    string ApiStatus,
    string Label,
    HealthLevel Level)
{
    public string Glyph => Level switch
    {
        HealthLevel.Operational => "✓",
        HealthLevel.Degraded => "⚠",
        HealthLevel.PartialOutage => "!",
        HealthLevel.MajorOutage => "✕",
        _ => "?"
    };

    public Color Color => Level switch
    {
        HealthLevel.Operational => Color.FromArgb(34, 197, 94),
        HealthLevel.Degraded => Color.FromArgb(234, 179, 8),
        HealthLevel.PartialOutage => Color.FromArgb(249, 115, 22),
        HealthLevel.MajorOutage => Color.FromArgb(239, 68, 68),
        _ => Color.FromArgb(148, 163, 184)
    };

    public static ComponentHealth FromApi(string name, string status)
    {
        var normalized = status.ToLowerInvariant();
        var (label, level) = normalized switch
        {
            "operational" => ("Operational", HealthLevel.Operational),
            "degraded_performance" => ("Degraded performance", HealthLevel.Degraded),
            "under_maintenance" => ("Under maintenance", HealthLevel.Degraded),
            "partial_outage" => ("Partial outage", HealthLevel.PartialOutage),
            "major_outage" => ("Major outage", HealthLevel.MajorOutage),
            _ => (ToLabel(normalized), HealthLevel.Unknown)
        };

        return new ComponentHealth(name, normalized, label, level);
    }

    public static ComponentHealth Unknown(string name, string reason) =>
        new(name, $"unknown:{reason}", reason, HealthLevel.Unknown);

    private static string ToLabel(string status) =>
        string.Join(' ', status.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
}
