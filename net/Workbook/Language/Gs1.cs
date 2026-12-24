using System.Text.Json.Serialization;

namespace Workbook.Language;

/// <summary>What a GS1 application identifier's data is, for the question it fills.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Gs1Kind>))]
public enum Gs1Kind
{
    /// <summary>Letters and digits, as printed.</summary>
    Text,

    /// <summary>A date, YYMMDD (day 00: the month's last day).</summary>
    Date,

    /// <summary>A measure whose last AI digit says how many of its digits are decimals (3102: 001250 is 12.50).</summary>
    Decimal,

    /// <summary>A count of items.</summary>
    Count,
}

/// <summary>A GS1 application identifier a split can name.</summary>
/// <param name="Ai">The AI, digits; a measure's family ends in <c>n</c> for its decimals (<c>310n</c>).</param>
/// <param name="Title">GS1's data title (<c>BEST BEFORE or BEST BY</c>).</param>
/// <param name="Kind">What its data is.</param>
/// <param name="Length">The data's fixed length, or the most it may have when <paramref name="Fixed"/> is false.</param>
/// <param name="Fixed">Whether GS1 predefines its length, so raw data needs no separator (FNC1) after it.</param>
public sealed record Gs1Ai(string Ai, string Title, Gs1Kind Kind, int Length, bool Fixed);

/// <summary>
/// The GS1 application identifiers a split reads (GS1 General Specifications, the usual ones on trade items, pallets and
/// logistic labels). The phone reads the same table (<c>ui/src/lib/gs1.json</c>, written by a test).
/// </summary>
public static class Gs1
{
    /// <summary>The AIs, in their order.</summary>
    public static IReadOnlyList<Gs1Ai> All { get; } =
    [
        new("00", "SSCC", Gs1Kind.Text, 18, true),
        new("01", "GTIN", Gs1Kind.Text, 14, true),
        new("02", "CONTENT", Gs1Kind.Text, 14, true),
        new("10", "BATCH/LOT", Gs1Kind.Text, 20, false),
        new("11", "PROD DATE", Gs1Kind.Date, 6, true),
        new("12", "DUE DATE", Gs1Kind.Date, 6, true),
        new("13", "PACK DATE", Gs1Kind.Date, 6, true),
        new("15", "BEST BEFORE or BEST BY", Gs1Kind.Date, 6, true),
        new("16", "SELL BY", Gs1Kind.Date, 6, true),
        new("17", "USE BY or EXPIRY", Gs1Kind.Date, 6, true),
        new("20", "VARIANT", Gs1Kind.Text, 2, true),
        new("21", "SERIAL", Gs1Kind.Text, 20, false),
        new("22", "CPV", Gs1Kind.Text, 20, false),
        new("235", "TPX", Gs1Kind.Text, 28, false),
        new("240", "ADDITIONAL ID", Gs1Kind.Text, 30, false),
        new("241", "CUST. PART No.", Gs1Kind.Text, 30, false),
        new("242", "MTO VARIANT", Gs1Kind.Text, 6, false),
        new("243", "PCN", Gs1Kind.Text, 20, false),
        new("250", "SECONDARY SERIAL", Gs1Kind.Text, 30, false),
        new("251", "REF. TO SOURCE", Gs1Kind.Text, 30, false),
        new("253", "GDTI", Gs1Kind.Text, 30, false),
        new("254", "GLN EXTENSION COMPONENT", Gs1Kind.Text, 20, false),
        new("255", "GCN", Gs1Kind.Text, 25, false),
        new("30", "VAR. COUNT", Gs1Kind.Count, 8, false),
        new("310n", "NET WEIGHT (kg)", Gs1Kind.Decimal, 6, true),
        new("311n", "LENGTH (m)", Gs1Kind.Decimal, 6, true),
        new("312n", "WIDTH (m)", Gs1Kind.Decimal, 6, true),
        new("313n", "HEIGHT (m)", Gs1Kind.Decimal, 6, true),
        new("314n", "AREA (m²)", Gs1Kind.Decimal, 6, true),
        new("315n", "NET VOLUME (l)", Gs1Kind.Decimal, 6, true),
        new("316n", "NET VOLUME (m³)", Gs1Kind.Decimal, 6, true),
        new("320n", "NET WEIGHT (lb)", Gs1Kind.Decimal, 6, true),
        new("330n", "GROSS WEIGHT (kg)", Gs1Kind.Decimal, 6, true),
        new("331n", "LENGTH (m), log", Gs1Kind.Decimal, 6, true),
        new("332n", "WIDTH (m), log", Gs1Kind.Decimal, 6, true),
        new("333n", "HEIGHT (m), log", Gs1Kind.Decimal, 6, true),
        new("334n", "AREA (m²), log", Gs1Kind.Decimal, 6, true),
        new("335n", "VOLUME (l), log", Gs1Kind.Decimal, 6, true),
        new("336n", "VOLUME (m³), log", Gs1Kind.Decimal, 6, true),
        new("37", "COUNT", Gs1Kind.Count, 8, false),
        new("390n", "AMOUNT", Gs1Kind.Decimal, 15, false),
        new("392n", "PRICE", Gs1Kind.Decimal, 15, false),
        new("400", "ORDER NUMBER", Gs1Kind.Text, 30, false),
        new("401", "GINC", Gs1Kind.Text, 30, false),
        new("402", "GSIN", Gs1Kind.Text, 17, false),
        new("403", "ROUTE", Gs1Kind.Text, 30, false),
        new("410", "SHIP TO LOC", Gs1Kind.Text, 13, true),
        new("411", "BILL TO", Gs1Kind.Text, 13, true),
        new("412", "PURCHASE FROM", Gs1Kind.Text, 13, true),
        new("413", "SHIP FOR LOC", Gs1Kind.Text, 13, true),
        new("414", "LOC No.", Gs1Kind.Text, 13, true),
        new("415", "PAY TO", Gs1Kind.Text, 13, true),
        new("416", "PROD/SERV LOC", Gs1Kind.Text, 13, true),
        new("417", "PARTY", Gs1Kind.Text, 13, true),
        new("420", "SHIP TO POST", Gs1Kind.Text, 20, false),
        new("421", "SHIP TO POST (ISO)", Gs1Kind.Text, 12, false),
        new("422", "ORIGIN", Gs1Kind.Text, 3, false),
        new("423", "COUNTRY - INITIAL PROCESS", Gs1Kind.Text, 15, false),
        new("424", "COUNTRY - PROCESS", Gs1Kind.Text, 3, false),
        new("425", "COUNTRY - DISASSEMBLY", Gs1Kind.Text, 15, false),
        new("426", "COUNTRY - FULL PROCESS", Gs1Kind.Text, 3, false),
        new("427", "ORIGIN SUBDIVISION", Gs1Kind.Text, 3, false),
        new("7001", "NSN", Gs1Kind.Text, 13, false),
        new("7002", "MEAT CUT", Gs1Kind.Text, 30, false),
        new("7003", "EXPIRY TIME", Gs1Kind.Text, 10, false),
        new("7004", "ACTIVE POTENCY", Gs1Kind.Text, 4, false),
        new("7005", "CATCH AREA", Gs1Kind.Text, 12, false),
        new("7006", "FIRST FREEZE DATE", Gs1Kind.Date, 6, false),
        new("7007", "HARVEST DATE", Gs1Kind.Text, 12, false),
        new("7008", "AQUATIC SPECIES", Gs1Kind.Text, 3, false),
        new("7009", "FISHING GEAR TYPE", Gs1Kind.Text, 10, false),
        new("7010", "PROD METHOD", Gs1Kind.Text, 2, false),
        new("7020", "REFURB LOT", Gs1Kind.Text, 20, false),
        new("7021", "FUNC STAT", Gs1Kind.Text, 20, false),
        new("7022", "REV STAT", Gs1Kind.Text, 20, false),
        new("7023", "GIAI - ASSEMBLY", Gs1Kind.Text, 30, false),
        new("710", "NHRN PZN", Gs1Kind.Text, 20, false),
        new("711", "NHRN CIP", Gs1Kind.Text, 20, false),
        new("712", "NHRN CN", Gs1Kind.Text, 20, false),
        new("713", "NHRN DRN", Gs1Kind.Text, 20, false),
        new("714", "NHRN AIM", Gs1Kind.Text, 20, false),
        new("715", "NHRN NDC", Gs1Kind.Text, 20, false),
        new("8001", "DIMENSIONS", Gs1Kind.Text, 14, false),
        new("8002", "CMT No.", Gs1Kind.Text, 20, false),
        new("8003", "GRAI", Gs1Kind.Text, 30, false),
        new("8004", "GIAI", Gs1Kind.Text, 30, false),
        new("8005", "PRICE PER UNIT", Gs1Kind.Text, 6, false),
        new("8006", "ITIP", Gs1Kind.Text, 18, false),
        new("8007", "IBAN", Gs1Kind.Text, 34, false),
        new("8008", "PROD TIME", Gs1Kind.Text, 12, false),
        new("8011", "CPID SERIAL", Gs1Kind.Text, 12, false),
        new("8012", "VERSION", Gs1Kind.Text, 20, false),
        new("8013", "GMN", Gs1Kind.Text, 25, false),
        new("8017", "GSRN - PROVIDER", Gs1Kind.Text, 18, false),
        new("8018", "GSRN - RECIPIENT", Gs1Kind.Text, 18, false),
        new("8019", "SRIN", Gs1Kind.Text, 10, false),
        new("8020", "REF No.", Gs1Kind.Text, 25, false),
        new("8200", "PRODUCT URL", Gs1Kind.Text, 70, false),
        new("90", "INTERNAL", Gs1Kind.Text, 30, false),
        new("91", "INTERNAL", Gs1Kind.Text, 90, false),
        new("92", "INTERNAL", Gs1Kind.Text, 90, false),
        new("93", "INTERNAL", Gs1Kind.Text, 90, false),
        new("94", "INTERNAL", Gs1Kind.Text, 90, false),
        new("95", "INTERNAL", Gs1Kind.Text, 90, false),
        new("96", "INTERNAL", Gs1Kind.Text, 90, false),
        new("97", "INTERNAL", Gs1Kind.Text, 90, false),
        new("98", "INTERNAL", Gs1Kind.Text, 90, false),
        new("99", "INTERNAL", Gs1Kind.Text, 90, false),
    ];

    /// <summary>
    /// The AI a split names: <c>15</c>, or a measure as its family (<c>310n</c>) or with its decimals (<c>3102</c>, which
    /// reads any 310x: a label says its decimals).
    /// </summary>
    /// <param name="written">The AI as written, without parentheses.</param>
    /// <returns>The AI, or <see langword="null"/> for one this table doesn't hold.</returns>
    public static Gs1Ai? Find(string written)
    {
        var ai = written.Trim().ToLowerInvariant();
        return All.FirstOrDefault(a => a.Ai == ai)
            ?? (ai.Length == 4 && char.IsAsciiDigit(ai[3]) ? All.FirstOrDefault(a => a.Ai == ai[..3] + "n") : null);
    }
}
