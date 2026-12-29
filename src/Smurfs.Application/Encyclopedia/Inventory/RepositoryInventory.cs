namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Provides the read-only catalog operations needed to preview a local collection.
/// </summary>
public interface IPhotoInventoryCatalog
{
    /// <summary>
    /// Finds managed originals keyed by full digest, omitting misses.
    /// </summary>
    Task<IReadOnlyDictionary<string, PhotoAssetDto>> FindPhotoAssetsByHashesAsync(
        IEnumerable<string> fileHashes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the registered occupant of a proposed destination.
    /// </summary>
    Task<PhotoAssetDto?> FindPhotoAssetByPathAsync(string relativePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks an exact source occurrence for a known original.
    /// </summary>
    Task<bool> PhotoImportSourceExistsAsync(Guid sourceId, string originalRelativePath,
        Guid photoAssetId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Describes the registered original or proposed placement. A null source status means no occurrence check was made.
/// </summary>
public sealed record RepositoryMatch(string Status, Guid? PhotoAssetId, bool? SourceRecorded, bool DestinationCollision,
    string? ExpectedFolder = null, bool? RelocationPending = null);

/// <summary>
/// Counts distinct registered and proposed originals separately from source file occurrences.
/// </summary>
public sealed record RepositoryTotals(Guid? SourceId, int RegisteredAssets, int RegisteredFiles,
    int ProposedAssets, int RecordedSources, int NewSources, int DestinationCollisions, int SizeMismatches);

/// <summary>
/// Plans a read-only inventory against registered assets. No rows are emitted until all API reads succeed.
/// </summary>
public sealed class RepositoryInventory(PhotoInventory inventory, IPhotoInventoryCatalog? catalog,
    IPhotoRepositoryStorage? storage = null, Action<int, int>? progress = null)
{
    /// <summary>
    /// Preserves source traversal and duplicate ordering, using the registered destination for matching bytes.
    /// </summary>
    public Task<InventorySummary> RunAsync(string root, Guid? sourceId, Action<InventoryEntry> emit,
        Action<string, string> report, CancellationToken cancellationToken = default) =>
        PlanAsync(root, sourceId, emit, report, false, cancellationToken);

    internal async Task<InventorySummary> PlanAsync(string root, Guid? sourceId, Action<InventoryEntry> emit,
        Action<string, string> report, bool reuseVerified, CancellationToken cancellationToken, RegisterPhoto.Command? pending = null)
    {
        if (sourceId == Guid.Empty)
        {
            throw new ArgumentException("Supply a nonempty source ID.", nameof(sourceId));
        }

        if (catalog == null && (storage == null || sourceId != null))
        {
            throw new ArgumentException("Local preview requires a repository root and no source ID.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        storage?.ValidateSource(root);
        var rows = new List<InventoryEntry>();
        var summary = inventory.Scan(root, entry =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(entry);
        }, report, planDestinations: false);
        var hashes = rows.Select(row => row.Sha256).OfType<string>().Distinct(StringComparer.Ordinal);
        var matches = catalog == null
            ? new Dictionary<string, PhotoAssetDto>()
            : await catalog.FindPhotoAssetsByHashesAsync(hashes, cancellationToken);
        var verified = new Dictionary<Guid, OriginalStatus>();
        var localFailures = 0;
        var reserved = new HashSet<string>(matches.Values.Select(a => a.RelativePath.Replace('\\', '/')),
            StringComparer.OrdinalIgnoreCase);
        var plans = new Dictionary<string, (string? Destination, bool Collision)>(StringComparer.Ordinal);
        if (pending != null && pending.FileHash is { } digest && !matches.ContainsKey(digest))
        {
            // Reserve the original selection before any newly arrived file can claim it.
            reserved.Add(pending.FilePath);
            plans.Add(digest, (pending.FilePath, false));
        }

        var registered = new HashSet<Guid>();
        var registeredFiles = 0;
        var recordedSources = 0;
        var newSources = 0;
        var mismatches = 0;
        var proposed = 0;
        var collisions = 0;

        for (var index = 0; index < rows.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Invoke(index, rows.Count);
            var row = rows[index];
            var decision = row.Decision;
            RepositoryMatch match;
            string? destination = null;
            string? localStatus = null;
            if (row.Sha256 is not { } hash)
            {
                match = new("notChecked", null, null, false);
            }
            else if (matches.TryGetValue(hash, out var asset))
            {
                decision = asset.Placement == null || !ManagedPhotoPath.IsValid(asset.RelativePath)
                    ? null : inventory.Policy.Decide(row.Metadata, asset.Placement with { RelativePath = asset.RelativePath });
                if (asset.FileSize != row.SizeBytes)
                {
                    report(row.Path, "Registered size disagrees with the source. Reconcile this asset before import.");
                    mismatches++;
                    match = new("sizeMismatch", asset.Id, null, false);
                }
                else
                {
                    registered.Add(asset.Id);
                    registeredFiles++;
                    destination = asset.RelativePath;
                    bool? recorded = null;
                    if (storage != null)
                    {
                        if (!verified.TryGetValue(asset.Id, out var status))
                        {
                            status = storage.Verify(asset.RelativePath, asset.FileSize, hash);
                            verified.Add(asset.Id, status);
                        }

                        localStatus = status switch
                        {
                            OriginalStatus.Verified => "verified",
                            OriginalStatus.Missing => "missing",
                            _ => "mismatch"
                        };
                        if (status != OriginalStatus.Verified)
                        {
                            destination = null;
                            localFailures++;
                            report(row.Path, status == OriginalStatus.Missing
                                ? "The registered original is missing from the local repository."
                                : "The local original does not match the registered size or SHA-256.");
                        }
                    }

                    if (catalog != null && sourceId is { } collection)
                    {
                        recorded = await catalog.PhotoImportSourceExistsAsync(collection, row.Path, asset.Id, cancellationToken);
                        if (recorded.Value)
                        {
                            recordedSources++;
                        }
                        else
                        {
                            newSources++;
                        }
                    }

                    var folder = asset.ExpectedFolder;
                    var path = asset.RelativePath.Replace('\\', '/');
                    match = new("registered", asset.Id, recorded, false, folder,
                        folder == null ? null : !string.Equals(Path.GetDirectoryName(path)?.Replace('\\', '/'), folder,
                            StringComparison.OrdinalIgnoreCase));
                }
            }
            else
            {
                if (!plans.TryGetValue(hash, out var plan))
                {
                    if (row.Metadata.Status is "read" or "partial")
                    {
                        plan = await ReserveAsync(row, hash, reserved, reuseVerified, cancellationToken);
                        proposed++;
                        if (plan.Collision)
                        {
                            collisions++;
                        }
                    }

                    plans.Add(hash, plan);
                }

                destination = plan.Destination;
                if (storage != null && destination != null)
                {
                    localStatus = reuseVerified ? null : "available";
                }
                match = new(destination == null ? "unrecognized" : "new", null, null, plan.Collision);
            }

            rows[index] = row with
            {
                SuggestedDestination = destination,
                Repository = catalog == null ? null : match,
                Decision = decision,
                Collision = match.DestinationCollision,
                LocalStatus = localStatus
            };
        }

        foreach (var row in rows)
        {
            emit(row);
        }

        return summary with
        {
            Failures = summary.Failures + mismatches + localFailures,
            Repository = catalog == null ? null : new RepositoryTotals(sourceId, registered.Count, registeredFiles, proposed, recordedSources,
                newSources, collisions, mismatches)
        };
    }

    private async Task<(string Destination, bool Collision)> ReserveAsync(InventoryEntry row, string hash,
        HashSet<string> reserved, bool reuseVerified, CancellationToken cancellationToken, RegisterPhoto.Command? pending = null)
    {
        var collision = false;
        foreach (var candidate in inventory.Policy.Decide(row.Metadata).Candidates(row.FileName, hash))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reserved.Add(candidate) &&
                (storage?.IsOccupied(candidate) != true ||
                    (reuseVerified && storage.Verify(candidate, row.SizeBytes, hash) == OriginalStatus.Verified)) &&
                (catalog == null || await catalog.FindPhotoAssetByPathAsync(candidate, cancellationToken) == null))
            {
                return (candidate, collision);
            }

            collision = true;
        }

        throw new InvalidOperationException("No destination could be proposed.");
    }
}
