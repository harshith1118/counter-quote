using System.Globalization;
using System.Text.Json;

namespace CounterQuote.Api.Tests;

public static class TestFixtures
{
    public const string FixedVectorDesignJson =
        "{\"shape\":\"rectangle\",\"dimensions\":{\"widthIn\":84,\"depthIn\":60}," +
        "\"edges\":[" +
        "{\"id\":\"edge-0\",\"role\":\"wall\",\"profileId\":null}," +
        "{\"id\":\"edge-1\",\"role\":\"finish\",\"profileId\":\"eased\"}," +
        "{\"id\":\"edge-2\",\"role\":\"wall\",\"profileId\":null}," +
        "{\"id\":\"edge-3\",\"role\":\"none\",\"profileId\":null}]," +
        "\"corners\":[" +
        "{\"id\":\"corner-0\",\"role\":\"wall\",\"treatmentId\":null}," +
        "{\"id\":\"corner-1\",\"role\":\"finish\",\"treatmentId\":\"square\"}," +
        "{\"id\":\"corner-2\",\"role\":\"none\",\"treatmentId\":null}," +
        "{\"id\":\"corner-3\",\"role\":\"unclassified\",\"treatmentId\":null}]," +
        "\"sinkCutouts\":{\"count\":0}}";

    public const string FixedVectorFingerprint =
        "sha256:10d397658d2d1f73f76cfe59abffd3ad20aace6610b7f33b0491e77f9b8f843d";

    public static JsonElement DesignElement(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static string SimpleRectangle(
        string widthIn = "84",
        string depthIn = "60",
        int sinkCount = 0,
        bool finishCorner = false) =>
        Build(
            "rectangle",
            [("widthIn", widthIn), ("depthIn", depthIn)],
            4,
            sinkCount,
            finishCorner);

    public static string LShape() =>
        Build(
            "lShape",
            [
                ("overallWidthIn", "84"),
                ("overallDepthIn", "60"),
                ("legDepthIn", "24"),
                ("legWidthIn", "30")
            ],
            6,
            0,
            false);

    public static string UShape() =>
        Build(
            "uShape",
            [
                ("overallWidthIn", "96"),
                ("overallDepthIn", "60"),
                ("backDepthIn", "24"),
                ("leftLegWidthIn", "24"),
                ("rightLegWidthIn", "24")
            ],
            8,
            0,
            false);

    public static string WithRawWidth(string designJson, string rawWidth) =>
        designJson.Replace("\"widthIn\":84", $"\"widthIn\":{rawWidth}", StringComparison.Ordinal);

    private static string Build(
        string shape,
        IReadOnlyList<(string Name, string Value)> dimensions,
        int pointCount,
        int sinkCount,
        bool finishCorner)
    {
        string dimensionJson = string.Join(",", dimensions.Select(dimension =>
            $"\"{dimension.Name}\":{dimension.Value}"));

        string edges = string.Join(",", Enumerable.Range(0, pointCount).Select(index =>
            $"{{\"id\":\"edge-{index}\",\"role\":\"none\",\"profileId\":null}}"));

        string corners = string.Join(",", Enumerable.Range(0, pointCount).Select(index =>
            index == 1 && finishCorner
                ? "{\"id\":\"corner-1\",\"role\":\"finish\",\"treatmentId\":\"square\"}"
                : $"{{\"id\":\"corner-{index}\",\"role\":\"none\",\"treatmentId\":null}}"));

        return "{\"shape\":\"" + shape + "\",\"dimensions\":{" + dimensionJson + "}," +
               "\"edges\":[" + edges + "],\"corners\":[" + corners + "]," +
               "\"sinkCutouts\":{\"count\":" + sinkCount.ToString(CultureInfo.InvariantCulture) + "}}";
    }
}
