using System.Text;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>The body limit carries the longest checklist, whatever its characters (e2e/limits.spec.ts sends one).</summary>
public sealed class LimitsTests
{
    // as a browser's JSON.stringify writes it: only what JSON must escape is escaped
    private static readonly System.Text.Json.JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Theory]
    [InlineData('\u0001')]   // escaped as \u0001: 6 bytes, the most JSON takes for one character
    [InlineData('€')]        // 3 bytes in UTF-8
    [InlineData('"')]        // escaped as \": 2 bytes
    public void TheLongestChecklistFitsTheBodyLimit(char character)
    {
        var body = new System.Text.Json.Nodes.JsonObject { ["draft"] = new string(character, WorkbookLimits.MaxChecklistLength) }.ToJsonString(Relaxed);

        Assert.True(Encoding.UTF8.GetByteCount(body) < WorkbookLimits.MaxBody, $"{Encoding.UTF8.GetByteCount(body)} bytes");
    }
}
