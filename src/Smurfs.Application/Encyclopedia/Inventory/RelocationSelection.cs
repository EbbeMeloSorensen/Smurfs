using System.Net;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Filters the current repository paths and accepted target years without overriding catalog knowledge.
/// </summary>
public sealed record RelocationSelection(Guid? AssetId, string? FromYear, string? ToYear, string? FromDirectory)
{
    /// <summary>
    /// Rejects ambiguous selection and nonportable directory names.
    /// </summary>
    public void Validate()
    {
        if (AssetId == Guid.Empty || AssetId != null && (FromYear != null || ToYear != null || FromDirectory != null))
        {
            throw new ArgumentException("Use one nonempty --asset-id or combine the placement filters.");
        }

        foreach (var year in new[] { FromYear, ToYear })
        {
            if (year != null && year != "UnknownYear")
            {
                PhotoPlacementPolicy.ParseYear(year);
            }
        }

        if (FromDirectory != null && (!ManagedPhotoPath.IsValid(FromDirectory + "/file.jpg") ||
            FromYear != null && !FromDirectory.Split('/')[1].Equals(FromYear, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Use --from-directory Originals/YYYY[/Folder] consistent with --from-year.");
        }
    }

    /// <summary>
    /// Rebuilds the selected work on every pass and isolates preflight failures before any publication.
    /// </summary>
    public async Task<RelocationPlan> ResolveAsync(IPhotoRelocationCatalog catalog, IPhotoRelocationStorage storage,
        Action<int>? progress, CancellationToken token, PhotoRelocationResult? previous = null)
    {
        Validate();
        var manifest = await catalog.GetPhotoManifestAsync(token);
        var moves = new List<PlannedRelocation>();
        var exceptions = new List<PhotoRelocationResult>();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in manifest)
        {
            if (asset == null || asset.Id == Guid.Empty || !ids.Add(asset.Id) || !ManagedPhotoPath.IsValid(asset.RelativePath) ||
                !reserved.Add(asset.RelativePath.Replace('\\', '/')) || asset.FileSize < 0 ||
                asset.FileHash is not { Length: 64 } || !asset.FileHash.All(Uri.IsHexDigit) || !hashes.Add(asset.FileHash))
            {
                throw new InvalidDataException("Unsafe or ambiguous asset manifest. Check the catalog before relocation.");
            }
        }

        var relocation = new PhotoRelocation(catalog, storage);
        var scanned = 0;
        foreach (var asset in manifest.OrderByDescending(item => item.Id == previous?.AssetId).ThenBy(item => item.Id))
        {
            token.ThrowIfCancellationRequested();
            progress?.Invoke(++scanned);
            var path = asset.RelativePath.Replace('\\', '/');
            var directory = path[..path.LastIndexOf('/')];
            if (AssetId.HasValue && AssetId != asset.Id ||
                FromYear != null && !path.Split('/')[1].Equals(FromYear, StringComparison.OrdinalIgnoreCase) ||
                FromDirectory != null && !directory.Equals(FromDirectory, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            PhotoPlacement placement;
            try
            {
                placement = await catalog.GetPlacementAsync(asset.Id, token);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                exceptions.Add(new(asset.Id, Guid.Empty, "excluded", path, "", null, false,
                    Error: "No unique active owner. Check missing or ambiguous photo versions."));
                continue;
            }

            if (placement.RelativePath != asset.RelativePath || placement.FileSize != asset.FileSize ||
                !placement.FileHash.Equals(asset.FileHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The catalog changed during selection. Preview again.");
            }

            var target = ManagedPhotoPath.Folder(placement.CaptureYear, placement.DesiredSubfolder);
            if (ToYear != null && target.Split('/')[1] != ToYear ||
                AssetId == null && directory.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var reuse = previous?.AssetId == placement.AssetId ? previous.Destination : null;
                var move = await relocation.PlanAsync(placement, reserved, token, reuse);
                if (move.Current)
                {
                    exceptions.Add(move.Preview());
                }
                else
                {
                    moves.Add(move);
                }
            }
            catch (Exception exception) when (exception is IOException and not HttpIOException or UnauthorizedAccessException)
            {
                exceptions.Add(new(asset.Id, placement.ArchiveId, "excluded", path, target, null, false, Error: exception.Message));
            }
        }

        if (AssetId is { } id && !ids.Contains(id))
        {
            exceptions.Add(new(id, Guid.Empty, "excluded", "", "", null, false, Error: "Asset not found in the repository catalog."));
        }

        return new(moves, exceptions);
    }
}

/// <summary>
/// Carries one in-memory pass only. Subsequent previews always read the live catalog again.
/// </summary>
public sealed record RelocationPlan(IReadOnlyList<PlannedRelocation> Moves, IReadOnlyList<PhotoRelocationResult> Other)
{
    /// <summary>
    /// Gets the space needed for new copies, excluding verified destinations.
    /// </summary>
    public long RequiredBytes => Moves.Where(move => move.Copy).Sum(move => move.Original.FileSize);
}
