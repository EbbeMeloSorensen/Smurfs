namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Checks local managed originals without reserving paths or modifying files.
/// </summary>
public interface IPhotoRepositoryStorage
{
    /// <summary>
    /// Rejects overlapping source and repository trees before scanning.
    /// </summary>
    void ValidateSource(string source);

    /// <summary>
    /// Returns true for an occupied destination and rejects unsafe relative paths.
    /// </summary>
    bool IsOccupied(string relativePath);

    /// <summary>
    /// Checks the registered original against local bytes.
    /// </summary>
    OriginalStatus Verify(string relativePath, long size, string sha256);
}

/// <summary>
/// Describes the local evidence for a catalog match.
/// </summary>
public enum OriginalStatus
{
    /// <summary>
    /// The local size and digest match the catalog.
    /// </summary>
    Verified,

    /// <summary>
    /// The registered file is absent.
    /// </summary>
    Missing,

    /// <summary>
    /// The local size or digest differs.
    /// </summary>
    Mismatch
}
