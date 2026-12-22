namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Coordinates a read-only scan and reports each result as it becomes available.
/// </summary>
public sealed class PhotoInventory(IPhotoInventorySource source, IPhotoMetadataReader reader)
{
    /// <summary>
    /// Returns totals for the scan, including files whose metadata could not be read.
    /// </summary>
    public InventorySummary Run(string root, Action<InventoryEntry> emit, Action<string, string> report)
    {
        long files = 0;
        long bytes = 0;
        var failures = 0;

        void Report(string path, string message)
        {
            failures++;
            report(path, message);
        }

        void Inspect(InventoryFile file)
        {
            PhotoMetadata metadata;
            try
            {
                using var stream = file.OpenRead();
                metadata = reader.Read(stream);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Report(file.Path, exception.Message);
                metadata = new("readError");
            }

            if (metadata.Status == "unreadable")
            {
                Report(file.Path, "Could not read image metadata.");
            }

            emit(new InventoryEntry(file.Path, file.FileName, file.SizeBytes, metadata));
            files++;
            bytes += file.SizeBytes;
        }

        source.Visit(root, Inspect, Report);
        return new InventorySummary(files, bytes, failures);
    }
}

/// <summary>
/// Contains the source-relative path, original name, byte length and metadata of a listed file.
/// </summary>
public sealed record InventoryEntry(string Path, string FileName, long SizeBytes, PhotoMetadata Metadata);

/// <summary>
/// Counts listed files, their combined byte length and failures encountered during the scan.
/// </summary>
public sealed record InventorySummary(long Files, long TotalBytes, int Failures);
