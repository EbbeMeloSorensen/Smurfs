namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Maps a stable import collection ID to a catalog-wide display name without storing any machine paths.
/// </summary>
public sealed record PhotoSourceCollection(Guid Id, string Name, string NormalizedName);
