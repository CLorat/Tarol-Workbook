using Workbook.Hosting.Pdf;

namespace Workbook.Hosting;

/// <summary>
/// The host's <see cref="IRunReport"/>: <see cref="RunReport"/> (QuestPDF; its licence from <c>Workbook:QuestPdfLicense</c>), with times
/// in <c>Workbook:TimeZone</c> (default Europe/Berlin, UTC where the zone is unknown). The download itself is the operation
/// <c>PrintRun</c> (<c>GET /api/runs/{run}/pdf</c>, <see cref="PrintRunOperation"/>).
/// </summary>
public sealed class RunPdf : IRunReport
{
    /// <summary>The time zone when <c>Workbook:TimeZone</c> is not set.</summary>
    public const string DefaultTimeZone = "Europe/Berlin";

    private readonly TimeZoneInfo zone;

    /// <summary>Reads the time zone and sets QuestPDF's licence.</summary>
    /// <param name="configuration">The configuration.</param>
    public RunPdf(IConfiguration configuration)
    {
        zone = Zone(configuration);
        RunReport.Configure(configuration);
    }

    /// <summary>The time zone of the reports.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The zone.</returns>
    public static TimeZoneInfo Zone(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var id = configuration["Workbook:TimeZone"] is { Length: > 0 } configured ? configured : DefaultTimeZone;
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
    }

    /// <inheritdoc />
    public byte[] Write(RunDetails run, IReadOnlyDictionary<string, IReadOnlyList<byte[]>> photos, bool trail,
        IReadOnlyDictionary<string, IReadOnlyList<OtherRun>> elsewhere) =>
        RunReport.Write(run, zone, photos, trail, elsewhere);
}
