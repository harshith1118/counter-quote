using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Pricing;

/// <summary>
/// Converts validated Phase 1 designs to and from canonical persisted JSON.
/// Derived geometry is not stored on the design.
/// </summary>
public sealed class DesignPersistenceMapper(DesignValidator validator)
{
    public string Serialize(ValidatedDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);

        using var buffer = new MemoryStream();
        using (var writer = CreateWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("shape", CanonicalJson.EnumName(design.Shape));
            WriteDimensions(writer, design.ShapeData);
            WriteEdges(writer, design.Edges);
            WriteCorners(writer, design.Corners);

            writer.WritePropertyName("sinkCutouts");
            writer.WriteStartObject();
            writer.WriteNumber("count", design.SinkCutoutCount);
            writer.WriteEndObject();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    public bool TryReadCanonicalDesign(
        string json,
        out ValidatedDesign design,
        out string? error)
    {
        design = null!;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Stored design JSON is missing.";
            return false;
        }

        try
        {
            ValidatedDesign validated = validator.ValidateJson(json);
            string canonical = Serialize(validated);

            if (!string.Equals(canonical, json, StringComparison.Ordinal))
            {
                error = "Stored design JSON is not canonical.";
                return false;
            }

            design = validated;
            return true;
        }
        catch (DesignValidationException exception)
        {
            error = $"Stored design JSON is invalid: {exception.Message}";
            return false;
        }
        catch (JsonException exception)
        {
            error = $"Stored design JSON is invalid: {exception.Message}";
            return false;
        }
    }

    public static JsonElement ParseStoredJson(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static Utf8JsonWriter CreateWriter(Stream buffer) => new(
        buffer,
        new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Indented = false
        });

    private static void WriteDimensions(Utf8JsonWriter writer, IShapeDesign shape)
    {
        writer.WritePropertyName("dimensions");
        writer.WriteStartObject();

        switch (shape)
        {
            case RectangleDesign rectangle:
                CanonicalJson.WriteDecimal(writer, "widthIn", rectangle.WidthIn);
                CanonicalJson.WriteDecimal(writer, "depthIn", rectangle.DepthIn);
                break;

            case LShapeDesign lShape:
                CanonicalJson.WriteDecimal(writer, "overallWidthIn", lShape.OverallWidthIn);
                CanonicalJson.WriteDecimal(writer, "overallDepthIn", lShape.OverallDepthIn);
                CanonicalJson.WriteDecimal(writer, "legDepthIn", lShape.LegDepthIn);
                CanonicalJson.WriteDecimal(writer, "legWidthIn", lShape.LegWidthIn);
                break;

            case UShapeDesign uShape:
                CanonicalJson.WriteDecimal(writer, "overallWidthIn", uShape.OverallWidthIn);
                CanonicalJson.WriteDecimal(writer, "overallDepthIn", uShape.OverallDepthIn);
                CanonicalJson.WriteDecimal(writer, "backDepthIn", uShape.BackDepthIn);
                CanonicalJson.WriteDecimal(writer, "leftLegWidthIn", uShape.LeftLegWidthIn);
                CanonicalJson.WriteDecimal(writer, "rightLegWidthIn", uShape.RightLegWidthIn);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unsupported shape.");
        }

        writer.WriteEndObject();
    }

    private static void WriteEdges(
        Utf8JsonWriter writer,
        IReadOnlyList<CanonicalEdgeSelection> edges)
    {
        writer.WritePropertyName("edges");
        writer.WriteStartArray();

        foreach (CanonicalEdgeSelection edge in edges)
        {
            writer.WriteStartObject();
            writer.WriteString("id", edge.Id);
            writer.WriteString("role", CanonicalJson.EnumName(edge.Role));

            if (edge.ProfileId is null)
                writer.WriteNull("profileId");
            else
                writer.WriteString("profileId", CanonicalJson.EnumName(edge.ProfileId.Value));

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteCorners(
        Utf8JsonWriter writer,
        IReadOnlyList<CanonicalCornerSelection> corners)
    {
        writer.WritePropertyName("corners");
        writer.WriteStartArray();

        foreach (CanonicalCornerSelection corner in corners)
        {
            writer.WriteStartObject();
            writer.WriteString("id", corner.Id);
            writer.WriteString("role", CanonicalJson.EnumName(corner.Role));

            if (corner.TreatmentId is null)
                writer.WriteNull("treatmentId");
            else
                writer.WriteString("treatmentId", CanonicalJson.EnumName(corner.TreatmentId.Value));

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}
