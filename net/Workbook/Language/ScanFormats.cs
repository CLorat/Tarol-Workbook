namespace Workbook.Language;

/// <summary>
/// The barcode formats a <see cref="ItemKind.Scan"/> question can narrow the camera to: the Barcode Detection API's names
/// (<c>qr_code</c>, <c>code_128</c>), which the definition stores, and the names a person writes (<c>QR code</c>,
/// <c>Code 128</c>), which the parser reads and the printer writes.
/// </summary>
public static class ScanFormats
{
    private static readonly (string Format, string Name, string[] Spellings)[] Known =
    [
        ("qr_code", "QR code", ["qr", "qrcode"]),
        ("data_matrix", "Data Matrix", ["datamatrix"]),
        ("code_128", "Code 128", ["code128"]),
        ("code_39", "Code 39", ["code39"]),
        ("code_93", "Code 93", ["code93"]),
        ("codabar", "Codabar", ["codabar"]),
        ("ean_13", "EAN-13", ["ean13"]),
        ("ean_8", "EAN-8", ["ean8"]),
        ("itf", "ITF", ["itf"]),
        ("pdf417", "PDF417", ["pdf417"]),
        ("upc_a", "UPC-A", ["upca"]),
        ("upc_e", "UPC-E", ["upce"]),
        ("aztec", "Aztec", ["aztec"]),
    ];

    /// <summary>The names a person writes, in the order the language's description lists them.</summary>
    public static IEnumerable<string> Names => Known.Select(k => k.Name);

    /// <summary>The format a written name means (case, spaces, hyphens and underscores don't matter).</summary>
    /// <param name="written">A name as written: <c>QR code</c>, <c>qr</c>, <c>EAN-13</c>, <c>code_128</c>.</param>
    /// <returns>The Barcode Detection API's name, or <see langword="null"/> for none known.</returns>
    public static string? Parse(string written)
    {
        var squeezed = new string([.. written.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        return Known.FirstOrDefault(k => k.Spellings.Contains(squeezed) || k.Format.Replace("_", "", StringComparison.Ordinal) == squeezed).Format;
    }

    /// <summary>The name a person reads for a format.</summary>
    /// <param name="format">The Barcode Detection API's name.</param>
    /// <returns>Its written name; an unknown format as it is.</returns>
    public static string Name(string format) => Known.FirstOrDefault(k => k.Format == format).Name ?? format;
}
