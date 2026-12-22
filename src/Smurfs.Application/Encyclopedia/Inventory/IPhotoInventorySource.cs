namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Provides access to files below a source directory without modifying them.
/// </summary>
public interface IPhotoInventorySource
{
    /// <summary>
    /// Visits files individually and reports inaccessible entries while continuing the scan.
    /// </summary>
    void Visit(string source, Action<InventoryFile> visit, Action<string, string> report);
}

/// <summary>
/// Describes one source entry and opens a caller-owned stream on demand during the visit.
/// </summary>
public sealed record InventoryFile(string Path, string FileName, long SizeBytes, Func<Stream> OpenRead);
