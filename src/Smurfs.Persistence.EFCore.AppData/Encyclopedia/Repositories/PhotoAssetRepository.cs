using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.Repositories;

internal sealed class PhotoAssetRepository(DataContext context) : IPhotoAssetRepository
{
    public async Task<IReadOnlyList<PhotoSourceCollection>> ListCollectionsAsync(CancellationToken cancellationToken) =>
        await context.Set<PhotoSourceCollection>().AsNoTracking().OrderBy(row => row.NormalizedName).ToListAsync(cancellationToken);

    public async Task<bool> RenameCollectionAsync(Guid id, string expected, string name, CancellationToken token)
    {
        var key = name.ToUpperInvariant();
        try
        {
            return await context.Set<PhotoSourceCollection>()
                .Where(row => row.Id == id && row.Name == expected)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.Name, name)
                    .SetProperty(row => row.NormalizedName, key), token) == 1;
        }
        catch (Exception exception) when (exception is SqliteException { SqliteExtendedErrorCode: 2067 } or
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    public void AddCollection(PhotoSourceCollection collection) => context.Add(collection);

    public async Task<IReadOnlyList<PhotoAsset>> ListOriginalsAsync(CancellationToken cancellationToken) =>
        await context.PhotoAssets.AsNoTracking().OrderBy(asset => asset.FileHash).ToListAsync(cancellationToken);

    public Task<PhotoRegistrationReceipt?> FindRegistrationAsync(Guid operationId, CancellationToken cancellationToken) =>
        context.Set<PhotoRegistrationReceipt>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.OperationId == operationId, cancellationToken);

    public void AddRegistration(PhotoRegistrationReceipt receipt) => context.Add(receipt);

    public async Task<Guid?> FindActivePhotoAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var ids = await context.PhotoVersions.AsNoTracking()
            .Where(version => version.PhotoAssetId == assetId && version.Photo.DeletedAt == null &&
                version.SupersededAt == DateTimeOffset.MaxValue)
            .Select(version => version.PhotoId).Distinct().Take(2).ToListAsync(cancellationToken);
        return ids.Count == 1 ? ids[0] : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, (int? Year, string? Folder)>> GetPlacementsAsync(IEnumerable<Guid> assetIds, CancellationToken cancellationToken)
    {
        var placements = new Dictionary<Guid, (int? Year, string? Folder)>();
        foreach (var batch in assetIds.Distinct().Chunk(500))
        {
            var versions = await context.PhotoVersions.AsNoTracking()
                .Where(v => v.PhotoAssetId.HasValue && batch.Contains(v.PhotoAssetId.Value) &&
                    v.Photo.DeletedAt == null && v.SupersededAt == DateTimeOffset.MaxValue)
                .ToListAsync(cancellationToken);
            foreach (var group in versions.GroupBy(v => v.PhotoAssetId!.Value).Where(g => g.Count() == 1))
            {
                var version = group.Single();
                placements.Add(group.Key, (version.CaptureDate?.ConfirmedYear, version.DesiredSubfolder));
            }
        }

        return placements;
    }

    public async Task AddAsync(PhotoAsset asset, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await context.PhotoAssets.AddAsync(asset, cancellationToken);
    }

    public Task AddSourceAsync(PhotoImportSource source, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Only stage the occurrence. Its asset may have come from a detached lookup.
        context.Entry(source).State = EntityState.Added;
        return Task.CompletedTask;
    }

    public Task<PhotoAsset?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.PhotoAssets.AsNoTracking().SingleOrDefaultAsync(asset => asset.Id == id, cancellationToken);

    public Task<PhotoAsset?> FindByHashAsync(string fileHash, CancellationToken cancellationToken)
    {
        var hash = PhotoAssetConfiguration.NormalizeHash(fileHash);
        return context.PhotoAssets.AsNoTracking().SingleOrDefaultAsync(asset => asset.FileHash == hash, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, PhotoAsset>> FindByHashesAsync(IEnumerable<string> fileHashes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = new Dictionary<string, PhotoAsset>(StringComparer.OrdinalIgnoreCase);
        var hashes = fileHashes.Select(PhotoAssetConfiguration.NormalizeHash).Distinct(StringComparer.Ordinal);
        foreach (var batch in hashes.Chunk(500))
        {
            var matches = await context.PhotoAssets.AsNoTracking().Where(asset => batch.Contains(asset.FileHash))
                .ToListAsync(cancellationToken);
            foreach (var asset in matches)
            {
                result.Add(asset.FileHash, asset);
            }
        }

        return result;
    }

    public Task<PhotoAsset?> FindByRelativePathAsync(string relativePath, CancellationToken cancellationToken)
    {
        var key = DataContext.ManagedPathKey(relativePath);
        return context.PhotoAssets.AsNoTracking().SingleOrDefaultAsync(asset =>
            EF.Property<string>(asset, "NormalizedRelativePath") == key, cancellationToken);
    }

    public Task<PhotoImportSource?> FindSourceAsync(Guid sourceId, string originalRelativePath, Guid photoAssetId,
        CancellationToken cancellationToken)
    {
        var key = DataContext.NormalizePath(originalRelativePath);
        return context.PhotoImportSources.AsNoTracking().Include(source => source.PhotoAsset)
            .SingleOrDefaultAsync(source => source.SourceId == sourceId && source.PhotoAssetId == photoAssetId &&
                EF.Property<string>(source, "NormalizedOriginalRelativePath") == key, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PhotoImportSource>> GetCollectionSourcesAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await context.PhotoImportSources.AsNoTracking().Include(source => source.PhotoAsset)
            .Where(source => source.SourceId == sourceId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PhotoImportSource>> GetSourcesAsync(Guid photoAssetId,
        CancellationToken cancellationToken)
    {
        return await context.PhotoImportSources.AsNoTrackingWithIdentityResolution().Include(source => source.PhotoAsset)
            .Where(source => source.PhotoAssetId == photoAssetId).OrderBy(source => source.OriginalRelativePath)
            .ThenBy(source => source.Id).ToListAsync(cancellationToken);
    }

    public async Task<bool> TryUpdateRelativePathAsync(Guid id, string expectedRelativePath, string relativePath,
        CancellationToken cancellationToken, Guid? expectedArchiveId = null)
    {
        var key = DataContext.ManagedPathKey(relativePath);
        try
        {
            // ExecuteUpdate bypasses SaveChanges, so update the comparison key in the same statement.
            var assets = context.PhotoAssets.Where(asset => asset.Id == id && asset.RelativePath == expectedRelativePath);
            if (expectedArchiveId is { } archiveId)
            {
                assets = assets.Where(asset => context.PhotoVersions.Any(version => version.PhotoAssetId == asset.Id &&
                    version.ArchiveId == archiveId && version.SupersededAt == DateTimeOffset.MaxValue && version.Photo.DeletedAt == null));
            }

            return await assets.ExecuteUpdateAsync(setters => setters
                    .SetProperty(asset => asset.RelativePath, relativePath)
                    .SetProperty(asset => EF.Property<string>(asset, "NormalizedRelativePath"), key), cancellationToken) == 1;
        }
        catch (SqliteException exception) when (exception.SqliteExtendedErrorCode == 2067)
        {
            return false;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation &&
            exception.ConstraintName == "IX_PhotoAssets_NormalizedRelativePath")
        {
            return false;
        }
    }
}
