namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Reads photo metadata without taking ownership of the input stream.
/// </summary>
public interface IPhotoMetadataReader
{
    /// <summary>
    /// Inspects a readable, seekable stream positioned at the start of a file.
    /// </summary>
    PhotoMetadata Read(Stream stream);
}
