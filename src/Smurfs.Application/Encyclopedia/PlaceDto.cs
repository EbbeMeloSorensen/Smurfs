namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Describes a place as recorded at the requested instant.
/// </summary>
public sealed class PlaceDto
{
    /// <summary>
    /// Gets the stable place identifier.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// Gets the UTC creation instant of the place.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the identifier of the selected version.
    /// </summary>
    public required Guid ArchiveId { get; init; }

    /// <summary>
    /// Gets the recording instant of the selected version.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the recorded place name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the latitude in degrees, if known.
    /// </summary>
    public double? Latitude { get; init; }

    /// <summary>
    /// Gets the longitude in degrees, if known.
    /// </summary>
    public double? Longitude { get; init; }
}
