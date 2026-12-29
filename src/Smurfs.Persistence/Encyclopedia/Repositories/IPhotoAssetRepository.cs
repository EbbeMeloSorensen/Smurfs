using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Manages image assets and source occurrences without accessing the physical image repository.
/// </summary>
/// <remarks>
/// Reads return committed data. Stage new records in one session and commit with CompleteAsync.
/// The database enforces checksum, destination and source uniqueness at commit time.
/// </remarks>
public interface IPhotoAssetRepository
{
    /// <summary>
    /// Reads all recorded paths and their assets for a single source collection.
    /// </summary>
    Task<IReadOnlyList<PhotoImportSource>> GetCollectionSourcesAsync(Guid sourceId, CancellationToken cancellationToken);

    /// <summary>
    /// Lists named source collections independently of recorded occurrences.
    /// </summary>
    Task<IReadOnlyList<PhotoSourceCollection>> ListCollectionsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Stages a unique name and collection identity for the next commit.
    /// </summary>
    void AddCollection(PhotoSourceCollection collection);

    /// <summary>
    /// Immediately renames a collection only if its ID and current name still match.
    /// </summary>
    Task<bool> RenameCollectionAsync(Guid id, string expected, string name, CancellationToken token);

    /// <summary>
    /// Reads all registered originals, including assets without a current photo version.
    /// </summary>
    Task<IReadOnlyList<PhotoAsset>> ListOriginalsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns the committed outcome of a registration operation, if present.
    /// </summary>
    Task<PhotoRegistrationReceipt?> FindRegistrationAsync(Guid operationId, CancellationToken cancellationToken);

    /// <summary>
    /// Stages retry evidence with the new registration in the same commit.
    /// </summary>
    void AddRegistration(PhotoRegistrationReceipt receipt);

    /// <summary>
    /// Returns the sole active photo currently linked to this asset, or null for missing or ambiguous links.
    /// </summary>
    Task<Guid?> FindActivePhotoAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>
    /// Maps each uniquely linked asset to its current confirmed year and desired descriptive folder.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, (int? Year, string? Folder)>> GetPlacementsAsync(IEnumerable<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>
    /// Stages an asset for the next unit of work commit.
    /// </summary>
    Task AddAsync(PhotoAsset asset, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages one source occurrence for an asset already stored or staged in this session.
    /// </summary>
    Task AddSourceAsync(PhotoImportSource source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the asset with this stable identity, or null if absent.
    /// </summary>
    Task<PhotoAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the asset matching the full hexadecimal SHA-256 digest, or null if absent.
    /// </summary>
    Task<PhotoAsset?> FindByHashAsync(string fileHash, CancellationToken cancellationToken);

    /// <summary>
    /// Returns matching assets keyed by digest, ignoring case and omitting missing hashes.
    /// </summary>
    Task<IReadOnlyDictionary<string, PhotoAsset>> FindByHashesAsync(IEnumerable<string> fileHashes,
        CancellationToken cancellationToken);

    /// <summary>
    /// Looks up a managed destination using the same case and separator rules as registration.
    /// </summary>
    Task<PhotoAsset?> FindByRelativePathAsync(string relativePath, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the occurrence for a source collection, case-sensitive relative path and asset, or null.
    /// </summary>
    Task<PhotoImportSource?> FindSourceAsync(Guid sourceId, string originalRelativePath, Guid photoAssetId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lists the recorded source occurrences and their asset for a managed image.
    /// </summary>
    Task<IReadOnlyList<PhotoImportSource>> GetSourcesAsync(Guid photoAssetId, CancellationToken cancellationToken);

    /// <summary>
    /// Immediately updates the registered location if the asset still has the exact expected path.
    /// An optional archive ID also requires the same active photo version.
    /// Returns false for a missing asset, stale path or occupied destination. Does not move files or commit staged changes.
    /// </summary>
    Task<bool> TryUpdateRelativePathAsync(Guid id, string expectedRelativePath, string relativePath,
        CancellationToken cancellationToken, Guid? expectedArchiveId = null);
}
