namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Publishes a single inventoried source after checking the staged bytes.
/// </summary>
public interface IPhotoPublisher : IPhotoRepositoryStorage
{
    /// <summary>
    /// Copies to a new relative destination or throws without replacing an existing original.
    /// </summary>
    void Publish(string source, InventoryEntry entry, string destination);

    /// <summary>
    /// Rejects a changed or inaccessible source occurrence before recording its provenance.
    /// </summary>
    void VerifySource(string source, InventoryEntry entry);
}

/// <summary>
/// Reports the outcome for one source path, including the actual destination on retries.
/// </summary>
public sealed record PhotoCopyResult(string Path, string? Sha256, string? Destination, string Status);

/// <summary>
/// Counts completed actions and reports incomplete scans or publication failures.
/// </summary>
public sealed record PhotoCopySummary(int Copied, int Reused, int Duplicates, int Skipped, int Failures);

/// <summary>
/// Copies one original per distinct image digest after a successful local inventory.
/// </summary>
public sealed class PhotoCopy(PhotoInventory inventory, IPhotoPublisher storage)
{
    /// <summary>
    /// Stops at the first publication failure. Previously published originals remain available for retry.
    /// </summary>
    public PhotoCopySummary Run(string source, Action<PhotoCopyResult> emit, Action<string, string> report)
    {
        storage.ValidateSource(source);
        var entries = new List<InventoryEntry>();
        var scan = inventory.Scan(source, entries.Add, report, planDestinations: false);
        if (scan.Failures != 0)
        {
            return new(0, 0, 0, 0, scan.Failures);
        }

        var destinations = new Dictionary<string, string>(StringComparer.Ordinal);
        int copied = 0, reused = 0, duplicates = 0, skipped = 0;
        foreach (var entry in entries)
        {
            if (entry.Sha256 is not { } hash || entry.Metadata.Status is not ("read" or "partial"))
            {
                skipped++;
                emit(new(entry.Path, entry.Sha256, null, "skipped"));
                continue;
            }

            if (destinations.TryGetValue(hash, out var previous))
            {
                duplicates++;
                emit(new(entry.Path, hash, previous, "duplicate"));
                continue;
            }

            try
            {
                foreach (var candidate in PhotoPlacementPolicy.Default.Decide(entry.Metadata).Candidates(entry.FileName, hash))
                {
                    var status = storage.Verify(candidate, entry.SizeBytes, hash);
                    if (status == OriginalStatus.Mismatch)
                    {
                        continue;
                    }

                    if (status == OriginalStatus.Missing)
                    {
                        storage.Publish(source, entry, candidate);
                        copied++;
                    }
                    else
                    {
                        reused++;
                    }

                    destinations.Add(hash, candidate);
                    emit(new(entry.Path, hash, candidate, status == OriginalStatus.Missing ? "copied" : "reused"));
                    break;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                report(entry.Path, exception.Message);
                emit(new(entry.Path, hash, null, "failed"));
                return new(copied, reused, duplicates, skipped, 1);
            }
        }

        return new(copied, reused, duplicates, skipped, 0);
    }
}
