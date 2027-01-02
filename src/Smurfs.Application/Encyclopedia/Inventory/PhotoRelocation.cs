namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Coordinates current placement, destination occupancy and the conditional catalog switch.
/// </summary>
public interface IPhotoRelocationCatalog
{
    /// <summary>
    /// Lists every original, including assets without a unique active owner.
    /// </summary>
    Task<IReadOnlyList<PhotoIntegrityAsset>> GetPhotoManifestAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves an original and its single current photo version.
    /// </summary>
    Task<PhotoPlacement> GetPlacementAsync(Guid assetId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the registered occupant of a candidate location.
    /// </summary>
    Task<PhotoAssetDto?> FindPhotoAssetByPathAsync(string relativePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests the path switch after local verification.
    /// </summary>
    Task SwitchPathAsync(SwitchPhotoPath command, CancellationToken cancellationToken = default);
}

/// <summary>
/// Publishes a verified copy inside the repository while preserving the previous location.
/// </summary>
public interface IPhotoRelocationStorage : IPhotoRepositoryStorage
{
    /// <summary>
    /// Copies the registered original without overwriting any destination.
    /// </summary>
    void CopyOriginal(PhotoPlacement original, string destination);
}

/// <summary>
/// Reports actual and proposed locations and any old copy to review.
/// </summary>
public sealed record PhotoRelocationResult(Guid AssetId, Guid ArchiveId, string Status, string CurrentPath,
    string Destination, string? RetainedPath, bool Copied, long Bytes = 0, string? Error = null);

/// <summary>
/// Describes one freshly resolved move and its additional storage requirement.
/// </summary>
public sealed record PlannedRelocation(PhotoPlacement Original, string Destination, bool Copy)
{
    /// <summary>
    /// Gets whether the physical location already agrees with the catalog.
    /// </summary>
    public bool Current => Original.RelativePath.Replace('\\', '/').Equals(Destination, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reports the current physical path separately from a proposed destination.
    /// </summary>
    public PhotoRelocationResult Preview() => new(Original.AssetId, Original.ArchiveId, Current ? "current" : "pending",
        Original.RelativePath, Destination, null, false, Copy ? Original.FileSize : 0);
}

/// <summary>
/// Marks durable boundaries around a conditional catalog switch.
/// </summary>
public enum RelocationStage
{
    /// <summary>
    /// The intended paths have been recorded before publication.
    /// </summary>
    Prepared,

    /// <summary>
    /// Both copies have verified.
    /// </summary>
    Verified,

    /// <summary>
    /// The switch may have reached the server.
    /// </summary>
    Requested,

    /// <summary>
    /// The registered destination was read back and verified.
    /// </summary>
    Confirmed,

    /// <summary>
    /// The registered destination is verified and the previous file may be staged.
    /// </summary>
    Removing,

    /// <summary>
    /// The previous file was moved to the private retirement name.
    /// </summary>
    Staged,

    /// <summary>
    /// The previous copy was retired.
    /// </summary>
    Removed
}

/// <summary>
/// Previews or reconciles one registered original to the current capture year.
/// </summary>
public sealed class PhotoRelocation(IPhotoRelocationCatalog catalog, IPhotoRelocationStorage storage)
{
    /// <summary>
    /// Verifies both copies before the conditional update and reads back the authoritative location.
    /// </summary>
    public async Task<PhotoRelocationResult> RunAsync(Guid assetId, bool apply, CancellationToken token = default)
    {
        var original = await catalog.GetPlacementAsync(assetId, token);
        var plan = await PlanAsync(original, null, token);
        return apply && !plan.Current ? await ApplyAsync(plan, _ => { }, token) : plan.Preview();
    }

    /// <summary>
    /// Verifies the source and reserves one collision-free candidate for this pass.
    /// </summary>
    public async Task<PlannedRelocation> PlanAsync(PhotoPlacement original, ISet<string>? reserved, CancellationToken token,
        string? previousDestination = null)
    {
        var path = original.RelativePath.Replace('\\', '/');
        RequireVerified(original, path);
        if (previousDestination != null && PhotoPlacementHandler.IsCandidate(original, previousDestination) &&
            reserved?.Contains(previousDestination) != true &&
            await catalog.FindPhotoAssetByPathAsync(previousDestination, token) == null &&
            storage.Verify(previousDestination, original.FileSize, original.FileHash) == OriginalStatus.Verified)
        {
            reserved?.Add(previousDestination);
            return new(original, previousDestination, false);
        }

        var name = path.Split('/')[^1];
        foreach (var target in ManagedPhotoPath.Candidates(name, original.CaptureYear, original.FileHash, original.DesiredSubfolder))
        {
            token.ThrowIfCancellationRequested();
            if (path.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                return new(original, path, false);
            }

            if (reserved?.Contains(target) == true || await catalog.FindPhotoAssetByPathAsync(target, token) != null)
            {
                continue;
            }

            var status = storage.Verify(target, original.FileSize, original.FileHash);
            if (status != OriginalStatus.Mismatch)
            {
                reserved?.Add(target);
                return new(original, target, status == OriginalStatus.Missing);
            }
        }

        throw new IOException("No safe relocation destination is available.");
    }

    /// <summary>
    /// Rechecks the version immediately before copying and records each durable boundary.
    /// </summary>
    public async Task<PhotoRelocationResult> ApplyAsync(PlannedRelocation plan, Action<RelocationStage> save, CancellationToken token)
    {
        var original = plan.Original;
        var target = plan.Destination;
        var path = original.RelativePath.Replace('\\', '/');
        if (plan.Current || !PhotoPlacementHandler.IsCandidate(original, target) || await catalog.GetPlacementAsync(original.AssetId, token) != original ||
            await catalog.FindPhotoAssetByPathAsync(target, token) != null)
        {
            throw new IOException("Placement or reservation changed. Preview the current selection again.");
        }

        RequireVerified(original, path);
        save(RelocationStage.Prepared);
        token.ThrowIfCancellationRequested();
        if (plan.Copy)
        {
            storage.CopyOriginal(original, target);
        }

        RequireVerified(original, target);
        RequireVerified(original, path);
        save(RelocationStage.Verified);
        token.ThrowIfCancellationRequested();
        var command = new SwitchPhotoPath(original.AssetId, original.ArchiveId, original.RelativePath, target,
            original.FileHash, original.FileSize);
        save(RelocationStage.Requested);
        try
        {
            var confirmed = await SwitchAndReadAsync(command, token);
            if (confirmed.RelativePath != target || confirmed.FileHash != original.FileHash ||
                confirmed.FileSize != original.FileSize || confirmed.PhotoId != original.PhotoId ||
                confirmed.ArchiveId != original.ArchiveId)
            {
                throw new IOException("The current catalog placement differs from the requested change.");
            }

            RequireVerified(confirmed, target);
            save(RelocationStage.Confirmed);
            return new(original.AssetId, original.ArchiveId, "relocated", target, target, path, plan.Copy,
                plan.Copy ? original.FileSize : 0);
        }
        catch (Exception exception) when (!token.IsCancellationRequested &&
            exception is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
        {
            throw new IOException($"Relocation unconfirmed. Keep both {path} and {target} and preview again. {exception.Message}", exception);
        }
    }

    private async Task<PhotoPlacement> SwitchAndReadAsync(SwitchPhotoPath command, CancellationToken token)
    {
        try
        {
            await catalog.SwitchPathAsync(command, token);
        }
        catch (Exception exception) when (!token.IsCancellationRequested &&
            exception is HttpRequestException { StatusCode: null or >= System.Net.HttpStatusCode.InternalServerError }
                or IOException or InvalidDataException or OperationCanceledException)
        {
            // A disconnected request may already have committed. Resolve it by reading, never replaying.
        }

        return await catalog.GetPlacementAsync(command.AssetId, token);
    }

    private void RequireVerified(PhotoPlacement original, string path)
    {
        if (storage.Verify(path, original.FileSize, original.FileHash) != OriginalStatus.Verified)
        {
            throw new IOException($"Original missing or changed at {path}. Run check-photos before relocation.");
        }
    }
}
