using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Pricing;

/// <summary>
/// Shared dimension rules used by both validation and geometry.
/// </summary>
/// <remarks>
/// Dimensions are inches. The maximum is 1000 inches (83 feet 4 inches), which is far
/// above any realistic countertop while keeping shoelace products below one million
/// square inches per edge pair. That is well inside decimal's 28-29 significant digits,
/// so decimal overflow cannot occur for accepted dimensions.
///
/// Precision policy: geometry is kept as decimal values with no rounding. Formatting or
/// rounding for display is deliberately left to callers.
/// </remarks>
public static class DesignRules
{
    public const decimal MaximumDimensionIn = 1000m;
    public const int MaximumInputFractionalDigits = 6;

    public static IReadOnlyList<string> Validate(IShapeDesign shape)
    {
        ArgumentNullException.ThrowIfNull(shape);

        var errors = new List<string>();

        switch (shape)
        {
            case RectangleDesign rectangle:
                ValidateDimension("widthIn", rectangle.WidthIn, errors);
                ValidateDimension("depthIn", rectangle.DepthIn, errors);
                break;

            case LShapeDesign lShape:
                ValidateDimension("overallWidthIn", lShape.OverallWidthIn, errors);
                ValidateDimension("overallDepthIn", lShape.OverallDepthIn, errors);
                ValidateDimension("legDepthIn", lShape.LegDepthIn, errors);
                ValidateDimension("legWidthIn", lShape.LegWidthIn, errors);

                if (lShape.LegWidthIn >= lShape.OverallWidthIn)
                    errors.Add("legWidthIn must be less than overallWidthIn.");

                if (lShape.LegDepthIn >= lShape.OverallDepthIn)
                    errors.Add("legDepthIn must be less than overallDepthIn.");
                break;

            case UShapeDesign uShape:
                ValidateDimension("overallWidthIn", uShape.OverallWidthIn, errors);
                ValidateDimension("overallDepthIn", uShape.OverallDepthIn, errors);
                ValidateDimension("backDepthIn", uShape.BackDepthIn, errors);
                ValidateDimension("leftLegWidthIn", uShape.LeftLegWidthIn, errors);
                ValidateDimension("rightLegWidthIn", uShape.RightLegWidthIn, errors);

                if (uShape.BackDepthIn >= uShape.OverallDepthIn)
                    errors.Add("backDepthIn must be less than overallDepthIn.");

                if (uShape.RightLegWidthIn >= uShape.OverallWidthIn)
                    errors.Add("rightLegWidthIn must be less than overallWidthIn.");

                // Guard the addition with the maximum so malformed large values cannot
                // overflow before their own maximum error is reported.
                if (uShape.LeftLegWidthIn <= MaximumDimensionIn &&
                    uShape.RightLegWidthIn <= MaximumDimensionIn &&
                    uShape.LeftLegWidthIn + uShape.RightLegWidthIn >= uShape.OverallWidthIn)
                {
                    errors.Add("leftLegWidthIn plus rightLegWidthIn must be less than overallWidthIn.");
                }
                break;

            default:
                errors.Add("Unsupported shape.");
                break;
        }

        return errors;
    }

    private static void ValidateDimension(string name, decimal value, List<string> errors)
    {
        if (value <= 0)
            errors.Add($"{name} must be greater than zero.");
        else if (value > MaximumDimensionIn)
            errors.Add($"{name} must not exceed {MaximumDimensionIn} inches.");
        else if (FractionalDigits(value) > MaximumInputFractionalDigits)
            errors.Add($"{name} must have at most {MaximumInputFractionalDigits} fractional digits.");
    }

    private static int FractionalDigits(decimal value)
    {
        // Decimal preserves the scale supplied by JSON, including trailing zeros.
        return (decimal.GetBits(value)[3] >> 16) & 0x7F;
    }
}
