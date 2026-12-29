using System.Text.Json.Serialization;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Coordinates a read-only scan and reports each result as it becomes available.
/// </summary>
public sealed class PhotoInventory(IPhotoInventorySource source, IPhotoMetadataReader reader,
    IPhotoChecksumCalculator checksums, PhotoPlacementPolicy? policy = null, Action<long>? progress = null)
{
    internal PhotoPlacementPolicy Policy { get; } = policy ?? PhotoPlacementPolicy.Default;

    /// <summary>
    /// Returns totals for the scan, including files whose metadata could not be read.
    /// </summary>
    public InventorySummary Run(string root, Action<InventoryEntry> emit, Action<string, string> report) =>
        Scan(root, emit, report, planDestinations: true);

    internal InventorySummary Scan(string root, Action<InventoryEntry> emit, Action<string, string> report,
        bool planDestinations)
    {
        long files = 0;
        long bytes = 0;
        var failures = 0;
        var preview = new InventoryPreview(planDestinations, Policy);

        void Report(string path, string message)
        {
            failures++;
            report(path, message);
        }

        void Inspect(InventoryFile file)
        {
            PhotoMetadata metadata;
            string? sha256 = null;
            try
            {
                using var stream = file.OpenRead();
                metadata = reader.Read(stream);
                if (stream.Length != file.SizeBytes)
                {
                    throw new IOException("File size changed during inventory.");
                }

                var digest = checksums.ComputeSha256(stream);
                if (stream.Length != file.SizeBytes)
                {
                    throw new IOException("File size changed during inventory.");
                }

                sha256 = digest;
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

            progress?.Invoke(files + 1);
            emit(preview.Add(file, metadata, sha256));
            files++;
            bytes += file.SizeBytes;
        }

        source.Visit(root, Inspect, Report);
        return new InventorySummary(files, bytes, failures, preview.UniqueFiles, preview.DuplicateGroups,
            preview.DuplicateFiles, preview.DuplicateBytes);
    }
}

/// <summary>
/// Describes a listed file, its checksum, the first matching path for duplicates and a provisional archive path.
/// </summary>
public sealed record InventoryEntry(string Path, string FileName, long SizeBytes, PhotoMetadata Metadata,
    string? Sha256, string? DuplicateOf, string? SuggestedDestination)
{
    /// <summary>
    /// Gets the optional catalog comparison for this particular occurrence.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RepositoryMatch? Repository { get; init; }

    /// <summary>
    /// Gets the local destination check when a physical repository was consulted.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LocalStatus { get; init; }

    /// <summary>
    /// Gets the accepted preview decision, when the catalog and source provide enough information.
    /// </summary>
    [JsonIgnore]
    public PhotoPlacementDecision? Decision { get; init; }

    /// <summary>
    /// Gets whether a proposed filename needed a collision suffix.
    /// </summary>
    public bool Collision { get; init; }
}

/// <summary>
/// Counts listed files and failures, distinct hashes, repeated groups, and extra occurrences and their bytes.
/// </summary>
public sealed record InventorySummary(long Files, long TotalBytes, int Failures,
    int UniqueFiles, int DuplicateGroups, long DuplicateFiles, long DuplicateBytes)
{
    /// <summary>
    /// Gets the optional totals for the API comparison.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RepositoryTotals? Repository { get; init; }
}
