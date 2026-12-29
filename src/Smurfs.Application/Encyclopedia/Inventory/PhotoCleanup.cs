using MediatR;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Connects a recorded source path with its current registered original.
/// </summary>
public sealed record CleanupOriginal(string Path, Guid AssetId, string Destination, long Size, string Sha256);

/// <summary>
/// Requests the historical occurrences for one collection, including unnamed collections.
/// </summary>
public sealed record CleanupManifest(Guid SourceId) : IRequest<IReadOnlyList<CleanupOriginal>>;

/// <summary>
/// Reads a collection and its current asset locations in a single catalog query.
/// </summary>
public sealed class CleanupManifestHandler(IUnitOfWorkFactory factory)
    : IRequestHandler<CleanupManifest, IReadOnlyList<CleanupOriginal>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<CleanupOriginal>> Handle(CleanupManifest request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var rows = await unit.PhotoAssets.GetCollectionSourcesAsync(request.SourceId, cancellationToken);
        return rows.Select(s => new CleanupOriginal(s.OriginalRelativePath, s.PhotoAssetId,
            s.PhotoAsset.RelativePath, s.PhotoAsset.FileSize, s.PhotoAsset.FileHash)).ToArray();
    }
}

/// <summary>
/// Reports one source occurrence and its matching original when known.
/// </summary>
public sealed record CleanupFinding(string Path, long SizeBytes, string Status, string? Destination = null, string? Error = null)
{
    /// <summary>
    /// Identifies incomplete verification separately from changes and unrecorded files.
    /// </summary>
    public bool Failed => Status is not ("eligible" or "changed" or "notImported" or "hidden");
}

/// <summary>
/// Describes one examined directory including totals from its examined descendants.
/// </summary>
public sealed record CleanupDirectory(string Path, int Files, int Eligible, int Retained, long PotentialSavingsBytes,
    int SkippedDirectories, string Status, string? Reason);

/// <summary>
/// Holds the complete assessment until the final writer check succeeds.
/// </summary>
public sealed record CleanupAssessment(IReadOnlyList<CleanupFinding> Findings, IReadOnlyList<CleanupDirectory> Directories,
    CleanupSummary Summary);

/// <summary>
/// Counts logical source bytes once per eligible path, including duplicate occurrences.
/// </summary>
public sealed record CleanupSummary(int Files, int Eligible, int EligibleDuplicates, long PotentialSavingsBytes,
    int Changed, int NotImported, int Failures);

/// <summary>
/// Matches exact source paths and bytes against historical occurrences and verifies each managed original once.
/// </summary>
public sealed class PhotoCleanup(IEnumerable<CleanupOriginal> manifest, IPhotoRepositoryStorage storage,
    IPhotoChecksumCalculator checksums)
{
    private readonly ILookup<string, CleanupOriginal> _paths = manifest.ToLookup(
        row => row.Path.Replace('\\', '/'), StringComparer.Ordinal);

    private readonly Dictionary<Guid, OriginalStatus> _verified = [];

    /// <summary>
    /// Assesses a single regular source file without changing either copy.
    /// </summary>
    public CleanupFinding Assess(InventoryFile file, Stream stream)
    {
        var rows = _paths[file.Path.Replace(Path.DirectorySeparatorChar, '/')];
        if (!rows.Any())
        {
            return new(file.Path, file.SizeBytes, "notImported");
        }

        var hash = checksums.ComputeSha256(stream);
        var match = rows.SingleOrDefault(r => string.Equals(r.Sha256, hash, StringComparison.OrdinalIgnoreCase) && r.Size == file.SizeBytes);
        if (match == null || stream.Length != file.SizeBytes)
        {
            var destinations = rows.Select(row => row.Destination).Distinct().Take(2).ToArray();
            return new(file.Path, file.SizeBytes, "changed", destinations.Length == 1 ? destinations[0] : null);
        }

        if (!_verified.TryGetValue(match.AssetId, out var status))
        {
            status = storage.Verify(match.Destination, match.Size, hash);
            _verified.Add(match.AssetId, status);
        }

        return new(file.Path, file.SizeBytes, status switch
        {
            OriginalStatus.Verified => "eligible",
            OriginalStatus.Missing => "missingOriginal",
            _ => "mismatchedOriginal"
        }, match.Destination);
    }

    /// <summary>
    /// Distinguishes additional verified source copies from distinct destinations.
    /// </summary>
    public static CleanupSummary Summarize(IReadOnlyList<CleanupFinding> findings)
    {
        var eligible = findings.Where(f => f.Status == "eligible").ToArray();
        var changed = findings.Count(f => f.Status == "changed");
        var fresh = findings.Count(f => f.Status == "notImported");
        return new(findings.Count, eligible.Length, eligible.Length - eligible.Select(f => f.Destination).Distinct().Count(),
            eligible.Sum(f => f.SizeBytes), changed, fresh, findings.Count(f => f.Failed));
    }
}
