using MediatR;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Describes the registered bytes and the current photo version that determines their destination year.
/// </summary>
public sealed record PhotoPlacement(Guid AssetId, Guid PhotoId, Guid ArchiveId, string RelativePath,
    string FileHash, long FileSize, int? CaptureYear, string? DesiredSubfolder = null);

/// <summary>
/// Queries the placement of an asset with exactly one active photograph.
/// </summary>
public sealed record ReadPhotoPlacement(Guid AssetId) : IRequest<PhotoPlacement?>;

/// <summary>
/// Requests a conditional catalog switch after the client has verified the destination bytes.
/// </summary>
public sealed record SwitchPhotoPath(Guid AssetId, Guid ArchiveId, string ExpectedPath, string Destination,
    string FileHash, long FileSize) : IRequest<bool>;

/// <summary>
/// Resolves placement from current knowledge and guards the path switch against stale requests.
/// </summary>
public sealed class PhotoPlacementHandler(IUnitOfWorkFactory factory) :
    IRequestHandler<ReadPhotoPlacement, PhotoPlacement?>, IRequestHandler<SwitchPhotoPath, bool>
{
    /// <inheritdoc />
    public async Task<PhotoPlacement?> Handle(ReadPhotoPlacement request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        if (await unit.PhotoAssets.FindActivePhotoAsync(request.AssetId, cancellationToken) is not { } photoId ||
            await unit.Photos.FindLatestVersionAsync(photoId, cancellationToken) is not { PhotoAsset: { } asset } version ||
            asset.Id != request.AssetId)
        {
            return null;
        }

        return new(asset.Id, photoId, version.ArchiveId, asset.RelativePath, asset.FileHash, asset.FileSize, version.CaptureDate?.ConfirmedYear, version.DesiredSubfolder);
    }

    /// <inheritdoc />
    public async Task<bool> Handle(SwitchPhotoPath request, CancellationToken cancellationToken)
    {
        var placement = await Handle(new ReadPhotoPlacement(request.AssetId), cancellationToken);
        if (placement == null || placement.ArchiveId != request.ArchiveId || placement.RelativePath != request.ExpectedPath ||
            placement.FileHash != request.FileHash || placement.FileSize != request.FileSize ||
            !IsCandidate(placement, request.Destination))
        {
            return false;
        }

        await using var unit = factory.CreateUnitOfWork();
        return await unit.PhotoAssets.TryUpdateRelativePathAsync(request.AssetId, request.ExpectedPath,
            request.Destination, cancellationToken, request.ArchiveId);
    }

    internal static bool IsCandidate(PhotoPlacement placement, string destination)
    {
        var current = placement.RelativePath.Replace('\\', '/');
        var name = current.Split('/')[^1];
        var candidates = ManagedPhotoPath.Candidates(name, placement.CaptureYear, placement.FileHash,
            placement.DesiredSubfolder, numericFallback: false).ToArray();
        var first = candidates[0];
        if (current.Equals(first, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (candidates.Contains(destination, StringComparer.Ordinal))
        {
            return true;
        }

        var extension = Path.GetExtension(name);
        var prefix = candidates[^1][..^extension.Length] + "_";
        return destination.StartsWith(prefix, StringComparison.Ordinal) &&
            destination.EndsWith(extension, StringComparison.Ordinal) && destination.Length > prefix.Length + extension.Length &&
            int.TryParse(destination.AsSpan(prefix.Length, destination.Length - prefix.Length - extension.Length),
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= 2 &&
            destination[prefix.Length] != '0';
    }
}
