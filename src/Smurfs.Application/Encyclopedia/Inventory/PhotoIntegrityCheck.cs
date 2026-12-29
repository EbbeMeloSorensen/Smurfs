namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Provides the local repository tree without opening paths supplied by the catalog.
/// </summary>
public interface IPhotoIntegritySource
{
    /// <summary>
    /// Rejects unsafe or unsupported managed path layouts.
    /// </summary>
    void ValidateLayout(string relativePath);

    /// <summary>
    /// Visits local files and reports inaccessible paths without following links.
    /// </summary>
    void VisitOriginals(Action<InventoryFile> visit, Action<string, string> report);
}

/// <summary>
/// Reports a physical file or absent catalog entry, including the expected location of recognized bytes.
/// </summary>
public sealed record PhotoIntegrityFinding(string Status, string Path, Guid? PhotoAssetId = null,
    string? ExpectedPath = null, long? SizeBytes = null, string? Sha256 = null, string? Error = null, bool RemovalCandidate = false)
{
    /// <summary>
    /// Distinguishes verified files from surplus content and integrity failures.
    /// </summary>
    public string Severity => Status switch
    {
        "verified" => "info",
        "duplicate" or "unregistered" => "warning",
        _ => "error"
    };
}

/// <summary>
/// Separates content and location discrepancies from incomplete checks.
/// </summary>
public sealed record PhotoIntegritySummary(int Registered, int Verified, int Missing, int Changed,
    int Misplaced, int Duplicates, int Unregistered, int Failures, int RecoveryArtifacts = 0)
{
    /// <summary>
    /// Counts errors independently of extra files.
    /// </summary>
    public int Errors => Missing + Changed + Misplaced + Failures;

    /// <summary>
    /// Counts files requiring review without invalidating verified originals.
    /// </summary>
    public int Warnings => Duplicates + Unregistered;
}

/// <summary>
/// Compares all catalog originals with a single read-only traversal of the local repository.
/// </summary>
public sealed class PhotoIntegrityCheck(IPhotoIntegritySource source, IPhotoChecksumCalculator checksums, Action? progress = null)
{
    /// <summary>
    /// Validates the manifest first, then hashes each readable file once and reconciles both directions.
    /// </summary>
    public PhotoIntegritySummary Run(IReadOnlyList<PhotoIntegrityAsset> manifest, Action<PhotoIntegrityFinding> emit)
    {
        var byPath = new Dictionary<string, PhotoIntegrityAsset>(StringComparer.OrdinalIgnoreCase);
        var byHash = new Dictionary<string, PhotoIntegrityAsset>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        foreach (var asset in manifest)
        {
            if (asset == null || asset.Id == Guid.Empty || !ids.Add(asset.Id) || asset.FileSize < 0 ||
                string.IsNullOrWhiteSpace(asset.RelativePath) || asset.FileHash is not { Length: 64 } ||
                !asset.FileHash.All(Uri.IsHexDigit) || !byHash.TryAdd(asset.FileHash, asset) ||
                !byPath.TryAdd(asset.RelativePath.Replace('\\', '/'), asset))
            {
                throw new InvalidDataException("Invalid or ambiguous photo manifest. Check the catalog before continuing.");
            }

            source.ValidateLayout(asset.RelativePath);
        }

        var files = new Dictionary<string, (long Size, string Hash)>(StringComparer.OrdinalIgnoreCase);
        var unavailable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int artifacts = 0, failures = 0, verified = 0, missing = 0, changed = 0, misplaced = 0, duplicates = 0, unregistered = 0;

        void Report(string path, string error)
        {
            var relative = path.Replace(Path.DirectorySeparatorChar, '/');
            failures++;
            unavailable.Add(relative);
            var name = Path.GetFileName(relative);
            var recovery = relative.StartsWith(".smurfs/", StringComparison.OrdinalIgnoreCase) ||
                relative.Equals(".smurfs-import.json", StringComparison.OrdinalIgnoreCase) ||
                relative.Equals(".smurfs-import.lock", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith(".smurfs-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
            if (recovery)
            {
                artifacts++;
            }

            emit(new(recovery ? "recovery" : "error", relative, Error: error));
        }

        source.VisitOriginals(file =>
        {
            progress?.Invoke();
            var path = file.Path.Replace(Path.DirectorySeparatorChar, '/');
            if (files.ContainsKey(path))
            {
                Report(path, "Ambiguous case-insensitive repository path.");
                return;
            }

            using var stream = file.OpenRead();
            var hash = checksums.ComputeSha256(stream);
            if (stream.Length != file.SizeBytes)
            {
                Report(path, "File size changed during the check.");
                return;
            }

            files.Add(path, (file.SizeBytes, hash));
        }, Report);

        var located = new HashSet<Guid>();
        var verifiedAtPath = new HashSet<Guid>();
        var occupied = new HashSet<Guid>();
        foreach (var (path, file) in files)
        {
            if (unavailable.Contains(path) || !byPath.TryGetValue(path, out var expected))
            {
                continue;
            }

            occupied.Add(expected.Id);
            if (expected.FileSize == file.Size && string.Equals(expected.FileHash, file.Hash, StringComparison.OrdinalIgnoreCase))
            {
                located.Add(expected.Id);
                verifiedAtPath.Add(expected.Id);
                verified++;
                emit(new("verified", path, expected.Id, expected.RelativePath, file.Size, file.Hash));
            }
            else
            {
                changed++;
                byHash.TryGetValue(file.Hash, out var match);
                emit(new("changed", path, expected.Id, match?.RelativePath ?? expected.RelativePath, file.Size, file.Hash));
            }
        }

        foreach (var (path, file) in files)
        {
            if (unavailable.Contains(path) || byPath.ContainsKey(path))
            {
                continue;
            }

            if (!byHash.TryGetValue(file.Hash, out var match) || match.FileSize != file.Size)
            {
                unregistered++;
                emit(new("unregistered", path, SizeBytes: file.Size, Sha256: file.Hash));
            }
            else if (located.Add(match.Id))
            {
                misplaced++;
                emit(new("misplaced", path, match.Id, match.RelativePath, file.Size, file.Hash));
            }
            else
            {
                duplicates++;
                emit(new("duplicate", path, match.Id, match.RelativePath, file.Size, file.Hash,
                    RemovalCandidate: verifiedAtPath.Contains(match.Id) && failures == 0));
            }
        }

        foreach (var (path, asset) in byPath)
        {
            if (!occupied.Contains(asset.Id) && !located.Contains(asset.Id) &&
                !unavailable.Any(p => p == "." || p.Equals(path, StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)))
            {
                missing++;
                emit(new("missing", path, asset.Id, asset.RelativePath));
            }
        }

        return new(manifest.Count, verified, missing, changed, misplaced, duplicates, unregistered, failures, artifacts);
    }
}
