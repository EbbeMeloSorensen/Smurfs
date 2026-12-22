namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Calculates checksums for comparing complete source files.
/// </summary>
public interface IPhotoChecksumCalculator
{
    /// <summary>
    /// Reads the entire seekable stream and returns its lowercase SHA-256 digest without closing the stream.
    /// </summary>
    string ComputeSha256(Stream stream);
}
