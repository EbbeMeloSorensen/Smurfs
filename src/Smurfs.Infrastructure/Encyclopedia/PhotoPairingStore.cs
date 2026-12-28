using System.Data;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Serializes initialization and adoption against the managed assets of a single database.
/// </summary>
public sealed class PhotoPairingStore(IDbContextFactory<DataContext> factory) : IPhotoPairingStore
{
    /// <inheritdoc />
    public async Task<PhotoRepositoryIdentity?> ReadAsync(CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        return await db.Set<PhotoRepositoryIdentity>().AsNoTracking().SingleOrDefaultAsync(token);
    }

    /// <inheritdoc />
    public async Task<bool> TryPairAsync(PairPhotoRepository request, CancellationToken token)
    {
        await using var db = await factory.CreateDbContextAsync(token);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        if (await db.Set<PhotoRepositoryIdentity>().SingleOrDefaultAsync(token) is { } current)
        {
            return current == request.Repository;
        }

        if (request.ManifestDigest == null)
        {
            if (await db.PhotoAssets.AnyAsync(token))
            {
                return false;
            }
        }
        else
        {
            var assets = await db.PhotoAssets.AsNoTracking()
                .Select(a => new PhotoIntegrityAsset(a.Id, a.RelativePath, a.FileSize, a.FileHash))
                .ToListAsync(token);
            if (assets.Count == 0 || PairPhotoRepository.Fingerprint(assets) != request.ManifestDigest)
            {
                return false;
            }
        }

        db.Add(request.Repository);
        try
        {
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return true;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(token);
            if (await ReadAsync(token) is { } winner)
            {
                return winner == request.Repository;
            }

            throw;
        }
    }
}
