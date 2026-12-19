namespace Smurfs.Application.Encyclopedia;

internal static class PlaceValidation
{
    internal static string? Validate(string name, double? latitudeDegrees, double? longitudeDegrees)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Name is required.";
        }

        return ValidateCoordinates(latitudeDegrees, longitudeDegrees);
    }

    internal static string? ValidateCoordinates(double? latitudeDegrees, double? longitudeDegrees)
    {
        if (latitudeDegrees is double latitude && (!double.IsFinite(latitude) || latitude is < -90 or > 90))
        {
            return "Latitude must be between -90 and 90 degrees.";
        }

        if (longitudeDegrees is double longitude && (!double.IsFinite(longitude) || longitude is < -180 or > 180))
        {
            return "Longitude must be between -180 and 180 degrees.";
        }

        return null;
    }
}
