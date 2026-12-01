using System.Globalization;
using System.Text.Json;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Pricing;

/// <summary>
/// Deterministic JSON primitives shared by canonical design, quote, and fingerprint writers.
/// </summary>
public static class CanonicalJson
{
    // 28 '#' characters: decimal supports at most 28 fractional digits.
    private const string DecimalFormat = "0.############################";

    public static void WriteDecimal(Utf8JsonWriter writer, string propertyName, decimal value)
    {
        writer.WritePropertyName(propertyName);
        WriteDecimalValue(writer, value);
    }

    public static void WriteDecimalValue(Utf8JsonWriter writer, decimal value) =>
        writer.WriteRawValue(FormatDecimal(value), skipInputValidation: false);

    public static string FormatDecimal(decimal value)
    {
        if (value == 0m)
            return "0";

        return value.ToString(DecimalFormat, CultureInfo.InvariantCulture);
    }

    public static string EnumName(ShapeKind value) => value switch
    {
        ShapeKind.Rectangle => "rectangle",
        ShapeKind.LShape => "lShape",
        ShapeKind.UShape => "uShape",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unsupported shape.")
    };

    public static string EnumName(EdgeRole value) => value switch
    {
        EdgeRole.Wall => "wall",
        EdgeRole.None => "none",
        EdgeRole.Finish => "finish",
        EdgeRole.Unclassified => "unclassified",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unsupported edge role.")
    };

    public static string EnumName(EdgeProfile value) => value switch
    {
        EdgeProfile.Eased => "eased",
        EdgeProfile.Bullnose => "bullnose",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unsupported edge profile.")
    };

    public static string EnumName(CornerRole value) => value switch
    {
        CornerRole.Wall => "wall",
        CornerRole.None => "none",
        CornerRole.Finish => "finish",
        CornerRole.Unclassified => "unclassified",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unsupported corner role.")
    };

    public static string EnumName(CornerTreatment value) => value switch
    {
        CornerTreatment.Square => "square",
        CornerTreatment.Rounded => "rounded",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unsupported corner treatment.")
    };

    public static string EnumName(CornerClassification value) => value switch
    {
        CornerClassification.Convex => "convex",
        CornerClassification.Concave => "concave",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unsupported corner classification.")
    };
}
