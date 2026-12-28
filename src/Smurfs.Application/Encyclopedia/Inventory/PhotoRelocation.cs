namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Coordinates current placement, destination occupancy and the conditional catalog switch.
/// </summary>
public interface IPhotoRelocationCatalog
{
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
    string Destination, string? RetainedPath, bool Copied);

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
        var path = original.RelativePath.Replace('\\', '/');
        RequireVerified(original, path);
        var name = path.Split('/')[^1];
        foreach (var target in ManagedPhotoPath.Candidates(name, original.CaptureYear, original.FileHash, ManagedPhotoPath.Subfolder(path)))
        {
            token.ThrowIfCancellationRequested();
            if (path.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                return new(assetId, original.ArchiveId, "current", path, path, null, false);
            }

            if (await catalog.FindPhotoAssetByPathAsync(target, token) != null)
            {
                continue;
            }

            var status = storage.Verify(target, original.FileSize, original.FileHash);
            if (status == OriginalStatus.Mismatch)
            {
                continue;
            }

            if (!apply)
            {
                return new(assetId, original.ArchiveId, "pending", path, target, null, false);
            }

            var copy = status == OriginalStatus.Missing;
            if (copy)
            {
                storage.CopyOriginal(original, target);
            }

            RequireVerified(original, target);
            RequireVerified(original, path);
            var command = new SwitchPhotoPath(assetId, original.ArchiveId, original.RelativePath, target,
                original.FileHash, original.FileSize);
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
                return new(assetId, original.ArchiveId, "relocated", target, target, path, copy);
            }
            catch (Exception exception) when (!token.IsCancellationRequested &&
                exception is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
            {
                throw new IOException($"Relocation unconfirmed. Keep both {path} and {target} and preview again. {exception.Message}", exception);
            }
        }

        throw new IOException("No safe relocation destination is available.");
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
