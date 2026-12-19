namespace RaceDay.Modules.Positioning.Domain;

public readonly record struct GeoPoint(double Latitude, double Longitude)
{
    public bool IsValid => Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}

public static class GeoDistance
{
    private const double EarthRadiusMeters = 6_371_008.8;

    /// <summary>Great-circle (haversine) distance in meters.</summary>
    public static double Meters(GeoPoint from, GeoPoint to)
    {
        var latitude = Radians(to.Latitude - from.Latitude);
        var longitude = Radians(to.Longitude - from.Longitude);
        var haversine = Math.Pow(Math.Sin(latitude / 2), 2)
            + Math.Cos(Radians(from.Latitude)) * Math.Cos(Radians(to.Latitude))
            * Math.Pow(Math.Sin(longitude / 2), 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Sqrt(Math.Clamp(haversine, 0, 1)));
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;
}
