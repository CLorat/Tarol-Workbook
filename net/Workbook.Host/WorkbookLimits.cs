namespace Workbook.Hosting;

/// <summary>The host's request limits.</summary>
public static class WorkbookLimits
{
    /// <summary>The longest checklist text, as the model's <c>ChecklistSource</c> (<c>length 0..100000</c>).</summary>
    public const int MaxChecklistLength = 100_000;

    /// <summary>
    /// The largest body an entry reads, in bytes: a checklist of <see cref="MaxChecklistLength"/> characters at 6 bytes each, the
    /// most JSON takes for one (<c>\u0001</c>), and room for the rest of the request.
    /// </summary>
    public const int MaxBody = 1024 * 1024;
}
