using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Describes a managed original without disclosing a local repository root or reading the file.
/// </summary>
public sealed record PhotoAssetDto(Guid Id, DateTimeOffset CreatedAt, string RelativePath, string FileHash,
    long FileSize, string FileType, int? Width, int? Height, int? Orientation, string? CameraMake, string? CameraModel)
{
    /// <summary>
    /// Gets the expected folder in inventory batches for a uniquely linked active photo.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ExpectedFolder { get; init; }

    /// <summary>
    /// Gets the accepted evidence and desired folder for a uniquely owned catalog match.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegisteredPhotoPlacement? Placement { get; init; }
}

/// <summary>
/// Describes one occurrence of an original in a source collection.
/// </summary>
public sealed record PhotoImportSourceDto(Guid Id, Guid PhotoAssetId, Guid SourceId, string OriginalFileName,
    string OriginalRelativePath, DateTimeOffset ImportedAt, string? ExtractedMetadata, string? SourceName = null);

/// <summary>
/// Looks up one managed original by stable identity.
/// </summary>
public sealed record PhotoAssetById(Guid Id) : IRequest<PhotoAssetDto?>;

/// <summary>
/// Looks up an original by the full SHA-256 digest of its bytes.
/// </summary>
public sealed record PhotoAssetByHash(string FileHash) : IRequest<PhotoAssetDto?>;

/// <summary>
/// Finds distinct registered originals from a batch of digests.
/// </summary>
public sealed record PhotoAssetsByHashes(string[] FileHashes) : IRequest<IReadOnlyList<PhotoAssetDto>>;

/// <summary>
/// Checks the registered destination independently of the local filesystem.
/// </summary>
public sealed record PhotoAssetByPath(string RelativePath) : IRequest<PhotoAssetDto?>;

/// <summary>
/// Lists the recorded source occurrences for one asset.
/// </summary>
public sealed record PhotoAssetSources(Guid PhotoAssetId) : IRequest<IReadOnlyList<PhotoImportSourceDto>>;

/// <summary>
/// Tests whether this source collection and original path have already supplied this asset.
/// </summary>
public sealed record PhotoSourceExists(Guid SourceId, string OriginalRelativePath, Guid PhotoAssetId) : IRequest<bool>;

/// <summary>
/// Requests a complete snapshot of registered originals for client-side integrity checks.
/// </summary>
public sealed record PhotoAssetManifest : IRequest<IReadOnlyList<PhotoIntegrityAsset>>;

/// <summary>
/// Describes the identity and expected bytes of one registered original without source or camera metadata.
/// </summary>
public sealed record PhotoIntegrityAsset(Guid Id, string RelativePath, long FileSize, string FileHash);

/// <summary>
/// Projects detached repository reads into API responses without committing a unit of work.
/// </summary>
public sealed class PhotoAssetLookup(IUnitOfWorkFactory factory) :
    IRequestHandler<PhotoAssetManifest, IReadOnlyList<PhotoIntegrityAsset>>,
    IRequestHandler<PhotoAssetById, PhotoAssetDto?>,
    IRequestHandler<PhotoAssetByHash, PhotoAssetDto?>,
    IRequestHandler<PhotoAssetsByHashes, IReadOnlyList<PhotoAssetDto>>,
    IRequestHandler<PhotoAssetByPath, PhotoAssetDto?>,
    IRequestHandler<PhotoAssetSources, IReadOnlyList<PhotoImportSourceDto>>,
    IRequestHandler<PhotoSourceExists, bool>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<PhotoIntegrityAsset>> Handle(PhotoAssetManifest request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var assets = await unit.PhotoAssets.ListOriginalsAsync(cancellationToken);
        return assets.Select(a => new PhotoIntegrityAsset(a.Id, a.RelativePath, a.FileSize, a.FileHash)).ToArray();
    }

    /// <inheritdoc />
    public async Task<PhotoAssetDto?> Handle(PhotoAssetById request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var asset = await unit.PhotoAssets.FindByIdAsync(request.Id, cancellationToken);
        return asset == null ? null : Map(asset);
    }

    /// <inheritdoc />
    public async Task<PhotoAssetDto?> Handle(PhotoAssetByHash request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var asset = await unit.PhotoAssets.FindByHashAsync(request.FileHash, cancellationToken);
        return asset == null ? null : Map(asset);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PhotoAssetDto>> Handle(PhotoAssetsByHashes request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var matches = await unit.PhotoAssets.FindByHashesAsync(request.FileHashes, cancellationToken);
        var placements = await unit.PhotoAssets.GetPlacementsAsync(matches.Values.Select(asset => asset.Id), cancellationToken);
        return matches.Values.OrderBy(asset => asset.FileHash, StringComparer.Ordinal)
            .Select(asset => Map(asset) with
            {
                ExpectedFolder = placements.TryGetValue(asset.Id, out var placement)
                    ? ManagedPhotoPath.Folder(placement.CaptureDate?.ConfirmedYear, placement.DesiredSubfolder) : null,
                Placement = placement == null ? null : new RegisteredPhotoPlacement(
                    new AcceptedPhotoCapture(placement.DateTaken, EncyclopediaExport.CaptureDateRow.FromVersion(placement),
                        placement.UtcOffset, placement.DateTakenEvidence), placement.DesiredSubfolder, asset.RelativePath)
            }).ToArray();
    }

    /// <inheritdoc />
    public async Task<PhotoAssetDto?> Handle(PhotoAssetByPath request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var asset = await unit.PhotoAssets.FindByRelativePathAsync(request.RelativePath, cancellationToken);
        return asset == null ? null : Map(asset);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PhotoImportSourceDto>> Handle(PhotoAssetSources request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var sources = await unit.PhotoAssets.GetSourcesAsync(request.PhotoAssetId, cancellationToken);
        var names = (await unit.PhotoAssets.ListCollectionsAsync(cancellationToken)).ToDictionary(row => row.Id, row => row.Name);
        return sources.Select(s => new PhotoImportSourceDto(s.Id, s.PhotoAssetId, s.SourceId, s.OriginalFileName,
            s.OriginalRelativePath, s.ImportedAt, s.ExtractedMetadata, names.GetValueOrDefault(s.SourceId))).ToArray();
    }

    /// <inheritdoc />
    public async Task<bool> Handle(PhotoSourceExists request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        return await unit.PhotoAssets.FindSourceAsync(request.SourceId, request.OriginalRelativePath,
            request.PhotoAssetId, cancellationToken) != null;
    }

    private static PhotoAssetDto Map(PhotoAsset a) => new(a.Id, a.CreatedAt, a.RelativePath, a.FileHash,
        a.FileSize, a.FileType, a.Width, a.Height, a.Orientation, a.CameraMake, a.CameraModel);
}
