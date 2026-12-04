namespace BlazorDX.Primitives.Geo;

/// <summary>The map projections <see cref="GeoProjection"/> draws with.</summary>
public enum GeoProjectionKind
{
    /// <summary>Plate carrée: longitude and latitude as plain x and y. Fine for small areas and world overviews.</summary>
    Equirectangular,

    /// <summary>Web Mercator (EPSG:3857), the projection of web tile maps. Latitude is clamped to ±85.0511°.</summary>
    WebMercator,

    /// <summary>
    /// Albers equal-area conic, the usual choice for a choropleth because it keeps areas true. Its
    /// standard parallels sit at one sixth and five sixths of the data's latitude span and its
    /// central meridian at the span's middle, so it suits whatever region the data covers.
    /// </summary>
    Albers,

    /// <summary>
    /// The United States as one composite, as US maps usually draw it: the lower 48 in Albers
    /// equal-area (standard parallels 29.5° and 45.5° N, central meridian 96° W), with Alaska
    /// (55° and 65° N, 154° W) at 0.35 scale and Hawaii (8° and 18° N, 157° W) at full scale moved
    /// into framed insets at the lower left, under California and Arizona. A position north
    /// of 50° N and west of 129° W (or east of 170° E, the far Aleutians) is Alaska's; one between
    /// 15° and 25° N and 165° and 150° W is Hawaii's; any other draws in the lower 48's
    /// projection. <see cref="GeoProjection.Insets"/> frames each inset that holds a position.
    /// </summary>
    AlbersUsa,
}

/// <summary>
/// Projects longitude/latitude onto SVG coordinates, fitted into a width × height box with a
/// uniform scale, centred, north up. Pure math, no DOM: build one per layout, then
/// <see cref="Project"/> every position.
/// </summary>
/// <remarks>
/// ponytail: no antimeridian handling. Data crossing ±180° (Alaska's Aleutians, Fiji, eastern
/// Russia) fits to its full longitude span and draws stretched; split or shift such features
/// before passing them, or add a wrap step here when a consumer needs one.
/// </remarks>
public sealed class GeoProjection
{
    private const double MaxMercatorLatitude = 85.05112878;

    // AlbersUsa's inset frames clear their shapes by this much, in the lower 48's units (radians
    // on the unit sphere: about 38 km).
    private const double InsetMargin = 0.006;

    // AlbersUsa: the lower 48's conic, then each inset's conic, scale and offset in the lower 48's
    // units. The offsets put Alaska's frame at the lower 48's west edge and Hawaii's beside it,
    // their bottoms level, clear of California, Arizona and Texas (worked out from Natural Earth's
    // 1:110m states; the frames then sit 0.016 or more from any lower-48 border).
    private static readonly Conic Lower48 = Conic.Of(29.5, 45.5, -96, 37.5);
    private static readonly (Conic Conic, double Scale, double X, double Y)[] UsInsets =
    [
        (Conic.Of(55, 65, -154, 50), 0.35, -0.315, -0.25),   // Alaska
        (Conic.Of(8, 18, -157, 3), 1, -0.165, -0.497),        // Hawaii
    ];

    private readonly GeoProjectionKind kind;
    private readonly double lon0;
    private readonly Conic albers;
    private readonly double scale;
    private readonly double offsetX;
    private readonly double offsetY;
    private readonly double maxY;

    /// <param name="kind">The projection.</param>
    /// <param name="fitTo">The positions the box must hold; empty fits the whole world.</param>
    /// <param name="width">The box width, in SVG user units.</param>
    /// <param name="height">The box height.</param>
    /// <param name="padding">Space kept clear on every side (room for point markers).</param>
    public GeoProjection(GeoProjectionKind kind, IReadOnlyList<GeoPosition> fitTo, double width, double height, double padding = 8)
    {
        ArgumentNullException.ThrowIfNull(fitTo);
        this.kind = kind;
        IReadOnlyList<GeoPosition> extent = fitTo.Count > 0 ? fitTo : [new(-180, -85), new(180, 85)];

        double minLon = extent.Min(p => p.Longitude), maxLon = extent.Max(p => p.Longitude);
        double minLat = extent.Min(p => p.Latitude), maxLat = extent.Max(p => p.Latitude);
        lon0 = (minLon + maxLon) / 2;
        albers = Conic.Of(minLat + ((maxLat - minLat) / 6), maxLat - ((maxLat - minLat) / 6), lon0, (minLat + maxLat) / 2);

        // The box to fit, and AlbersUsa's inset frames: each holds the positions drawn in it (the
        // whole-world stand-in's corner is not one, or an empty map would show Alaska's frame).
        (double MinX, double MinY, double MaxX, double MaxY) box = Empty;
        (double MinX, double MinY, double MaxX, double MaxY)[] frames = [Empty, Empty];
        foreach (GeoPosition p in extent)
        {
            (double x, double y) = Raw(p);
            box = Grow(box, x, y, 0);
            if (kind == GeoProjectionKind.AlbersUsa && fitTo.Count > 0 && UsInset(p) is int i and >= 0)
            {
                frames[i] = Grow(frames[i], x, y, InsetMargin);
                box = Grow(box, x, y, InsetMargin);
            }
        }

        // A zero span (one point, or points on one parallel or meridian) scales as if it were one
        // radian, but centres on its real width of zero.
        double spanX = box.MaxX - box.MinX, spanY = box.MaxY - box.MinY;
        maxY = box.MaxY;
        scale = Math.Max(0, Math.Min((width - (2 * padding)) / (spanX > 0 ? spanX : 1), (height - (2 * padding)) / (spanY > 0 ? spanY : 1)));
        offsetX = ((width - (spanX * scale)) / 2) - (box.MinX * scale);
        offsetY = (height - (spanY * scale)) / 2;
        Insets = [.. frames.Where(f => f.MinX <= f.MaxX).Select(f =>
            (offsetX + (f.MinX * scale), offsetY + ((maxY - f.MaxY) * scale), (f.MaxX - f.MinX) * scale, (f.MaxY - f.MinY) * scale))];
    }

    /// <summary>
    /// The frames of <see cref="GeoProjectionKind.AlbersUsa"/>'s insets (Alaska, then Hawaii) that
    /// hold a fitted position, in SVG coordinates, each a little larger than what it holds. Empty
    /// for every other projection.
    /// </summary>
    public IReadOnlyList<(double X, double Y, double Width, double Height)> Insets { get; }

    private static (double MinX, double MinY, double MaxX, double MaxY) Empty =>
        (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);

    /// <summary>The SVG coordinates of <paramref name="position"/>: x grows east, y grows south.</summary>
    public (double X, double Y) Project(GeoPosition position)
    {
        (double x, double y) = Raw(position);
        return (offsetX + (x * scale), offsetY + ((maxY - y) * scale));
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) Grow(
        (double MinX, double MinY, double MaxX, double MaxY) b, double x, double y, double margin) =>
        (Math.Min(b.MinX, x - margin), Math.Min(b.MinY, y - margin), Math.Max(b.MaxX, x + margin), Math.Max(b.MaxY, y + margin));

    // Which AlbersUsa inset a position belongs to: 0 Alaska, 1 Hawaii, -1 the lower 48.
    private static int UsInset(GeoPosition p) =>
        p.Latitude > 50 && (p.Longitude < -129 || p.Longitude > 170) ? 0
        : p.Latitude is > 15 and < 25 && p.Longitude is > -165 and < -150 ? 1
        : -1;

    // Unscaled projected coordinates, y growing north.
    private (double X, double Y) Raw(GeoPosition p)
    {
        double lambda = Rad(p.Longitude - lon0);
        switch (kind)
        {
            case GeoProjectionKind.WebMercator:
                double phi = Rad(Math.Clamp(p.Latitude, -MaxMercatorLatitude, MaxMercatorLatitude));
                return (lambda, Math.Log(Math.Tan((Math.PI / 4) + (phi / 2))));
            case GeoProjectionKind.Albers:
                return albers.Raw(p);
            case GeoProjectionKind.AlbersUsa:
                int part = UsInset(p);
                if (part < 0)
                {
                    return Lower48.Raw(p);
                }

                (Conic conic, double k, double dx, double dy) = UsInsets[part];
                (double x, double y) = conic.Raw(p);
                return ((k * x) + dx, (k * y) + dy);
            default:
                return (lambda, Rad(p.Latitude));
        }
    }

    private static double Rad(double degrees) => degrees * Math.PI / 180;

    /// <summary>An Albers equal-area conic on the unit sphere (Snyder, Map Projections: A Working Manual, eq. 14-1 to 14-6).</summary>
    private readonly record struct Conic(double Lon0, double N, double C, double Rho0)
    {
        public static Conic Of(double parallel1, double parallel2, double lon0, double lat0)
        {
            double phi1 = Rad(parallel1), phi2 = Rad(parallel2);
            double n = (Math.Sin(phi1) + Math.Sin(phi2)) / 2;

            // Parallels symmetric about the equator give n = 0, a cone flattened into a cylinder;
            // a tiny n is that cylinder (equal-area cylindrical) without the division by zero.
            if (Math.Abs(n) < 1e-3)
            {
                n = Math.CopySign(1e-3, n);
            }

            double c = (Math.Cos(phi1) * Math.Cos(phi1)) + (2 * n * Math.Sin(phi1));
            return new(lon0, n, c, Rho(c, n, lat0));
        }

        // The longitude difference wraps into ±180°, so the far Aleutians (east of 180°) sit west
        // of Alaska's central meridian with the rest of the chain.
        public (double X, double Y) Raw(GeoPosition p)
        {
            double theta = N * Rad(Math.IEEERemainder(p.Longitude - Lon0, 360));
            double rho = Rho(C, N, p.Latitude);
            return (rho * Math.Sin(theta), Rho0 - (rho * Math.Cos(theta)));
        }

        private static double Rho(double c, double n, double latitude) => Math.Sqrt(Math.Max(0, c - (2 * n * Math.Sin(Rad(latitude))))) / n;
    }
}
