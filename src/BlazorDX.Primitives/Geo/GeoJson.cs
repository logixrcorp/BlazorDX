using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlazorDX.Primitives.Geo;

/// <summary>A longitude/latitude pair in degrees, in GeoJSON's order (RFC 7946 §3.1.1).</summary>
public readonly record struct GeoPosition(double Longitude, double Latitude);

/// <summary>
/// One GeoJSON feature, reduced to what a map draws: the <see cref="Id"/> its data is keyed by, a
/// display <see cref="Name"/>, and either the <see cref="Rings"/> of a Polygon or MultiPolygon or a
/// <see cref="Point"/>.
/// </summary>
/// <param name="Id">The feature's <c>id</c> (string or number); else its name; else its 1-based position.</param>
/// <param name="Name">
/// Its <c>name</c> property, matched in any case so Natural Earth's <c>NAME</c> works; else its id.
/// </param>
/// <param name="Rings">
/// Every ring of every polygon, outer rings and holes alike. A map fills them with the even-odd
/// rule, so a hole stays a hole. Empty for a point.
/// </param>
/// <param name="Point">The position of a Point feature; null for a region.</param>
public sealed record GeoFeature(
    string Id, string Name, IReadOnlyList<IReadOnlyList<GeoPosition>> Rings, GeoPosition? Point = null);

/// <summary>
/// Reads a GeoJSON FeatureCollection into <see cref="GeoFeature"/>s, through the source-generated
/// <see cref="GeoJsonContext"/> (ADR 0002: no reflection, trim- and AOT-safe).
/// </summary>
public static class GeoJsonReader
{
    /// <summary>
    /// Reads a FeatureCollection. Polygon, MultiPolygon and Point geometries are kept; any other
    /// geometry type, a position that is not two finite numbers, and a ring of fewer than three
    /// positions are skipped.
    /// </summary>
    /// <exception cref="JsonException">
    /// The text is not JSON, or not a FeatureCollection: not an object with a <c>features</c> array
    /// (e.g. <c>null</c>, a bare Feature or geometry), or one whose <c>type</c> is something else.
    /// </exception>
    public static IReadOnlyList<GeoFeature> Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (JsonSerializer.Deserialize(json, GeoJsonContext.Default.GeoJsonCollection)
            is not { Features: { } list, Type: null or "FeatureCollection" })
        {
            throw new JsonException("The text is not a GeoJSON FeatureCollection.");
        }

        List<GeoFeature> features = [];
        foreach (GeoJsonFeature? feature in list)
        {
            if (feature?.Geometry is not { } geometry)
            {
                continue;
            }

            string? name = NameOf(feature.Properties);
            string id = IdOf(feature.Id) ?? name ?? (features.Count + 1).ToString(CultureInfo.InvariantCulture);
            name ??= id;

            if (geometry.Type == "Point")
            {
                if (PositionOf(geometry.Coordinates) is { } point)
                {
                    features.Add(new GeoFeature(id, name, [], point));
                }

                continue;
            }

            List<IReadOnlyList<GeoPosition>> rings = [];
            if (geometry.Type == "Polygon")
            {
                AddRings(rings, geometry.Coordinates);
            }
            else if (geometry.Type == "MultiPolygon" && geometry.Coordinates.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement polygon in geometry.Coordinates.EnumerateArray())
                {
                    AddRings(rings, polygon);
                }
            }

            if (rings.Count > 0)
            {
                features.Add(new GeoFeature(id, name, rings));
            }
        }

        return features;
    }

    private static void AddRings(List<IReadOnlyList<GeoPosition>> rings, JsonElement polygon)
    {
        if (polygon.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement ring in polygon.EnumerateArray())
        {
            if (ring.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            List<GeoPosition> positions = [];
            foreach (JsonElement position in ring.EnumerateArray())
            {
                if (PositionOf(position) is { } p)
                {
                    positions.Add(p);
                }
            }

            if (positions.Count >= 3)
            {
                rings.Add(positions);
            }
        }
    }

    // [lon, lat] or [lon, lat, altitude]; TryGetDouble refuses a number that overflows a double.
    private static GeoPosition? PositionOf(JsonElement e) =>
        e.ValueKind == JsonValueKind.Array && e.GetArrayLength() >= 2
        && e[0].ValueKind == JsonValueKind.Number && e[0].TryGetDouble(out double lon)
        && e[1].ValueKind == JsonValueKind.Number && e[1].TryGetDouble(out double lat)
        && double.IsFinite(lon) && double.IsFinite(lat)
            ? new GeoPosition(lon, lat)
            : null;

    private static string? IdOf(JsonElement id) => id.ValueKind switch
    {
        JsonValueKind.String => id.GetString() is { Length: > 0 } s ? s : null,
        JsonValueKind.Number => id.GetRawText(),
        _ => null,
    };

    private static string? NameOf(Dictionary<string, JsonElement>? properties)
    {
        if (properties is null)
        {
            return null;
        }

        foreach ((string key, JsonElement value) in properties)
        {
            if (key.Equals("name", StringComparison.OrdinalIgnoreCase) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }
}

/// <summary>Wire shape of a GeoJSON FeatureCollection (RFC 7946 §3.3).</summary>
internal sealed class GeoJsonCollection
{
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("features")]
    public List<GeoJsonFeature?>? Features { get; init; }
}

/// <summary>Wire shape of a GeoJSON Feature (RFC 7946 §3.2).</summary>
internal sealed class GeoJsonFeature
{
    [JsonPropertyName("id")]
    public JsonElement Id { get; init; }

    [JsonPropertyName("properties")]
    public Dictionary<string, JsonElement>? Properties { get; init; }

    [JsonPropertyName("geometry")]
    public GeoJsonGeometry? Geometry { get; init; }
}

/// <summary>
/// Wire shape of a GeoJSON geometry. <see cref="Coordinates"/> stays a <see cref="JsonElement"/>
/// because its nesting depends on <see cref="Type"/>; <see cref="GeoJsonReader"/> walks it.
/// </summary>
internal sealed class GeoJsonGeometry
{
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("coordinates")]
    public JsonElement Coordinates { get; init; }
}

/// <summary>The source-generated <see cref="JsonSerializerContext"/> for the GeoJSON wire types.</summary>
[JsonSerializable(typeof(GeoJsonCollection))]
internal sealed partial class GeoJsonContext : JsonSerializerContext;
