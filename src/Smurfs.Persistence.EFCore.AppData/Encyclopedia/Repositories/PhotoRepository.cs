using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.Repositories;

internal sealed class PhotoRepository(DataContext context) : IPhotoRepository
{
    public async Task AddAsync(PhotoVersion initialVersion, CancellationToken cancellationToken = default)
    {
        if (initialVersion.PhotoAssetId == null)
        {
            await context.PhotoVersions.AddAsync(initialVersion, cancellationToken);
            return;
        }

        // Assets are staged separately or already stored. Do not mark the entire navigation graph as new.
        cancellationToken.ThrowIfCancellationRequested();
        context.Entry(initialVersion.Photo).State = EntityState.Added;
        context.Entry(initialVersion).State = EntityState.Added;
    }

    public Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.Photos.AnyAsync(photo => photo.Id == id && photo.DeletedAt == null, cancellationToken);
    }

    public Task<PhotoVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.PhotoVersions.AsNoTracking().Include(version => version.Photo).Include(version => version.PhotoAsset)
            .SingleOrDefaultAsync(version => version.PhotoId == id && version.Photo.DeletedAt == null &&
                version.SupersededAt == DateTimeOffset.MaxValue, cancellationToken);
    }

    public async Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, PhotoVersion replacement,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Serialize revisions and deletion on the same identity row.
        var locked = await context.Photos.Where(photo => photo.Id == replacement.PhotoId && photo.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.DeletedAt, photo => photo.DeletedAt),
                cancellationToken);
        if (locked == 0)
        {
            return false;
        }

        var current = context.PhotoVersions.Where(version => version.PhotoId == replacement.PhotoId &&
            version.ArchiveId == expectedArchiveId && version.SupersededAt == DateTimeOffset.MaxValue);
        var recordedAt = await current.Select(version => (DateTimeOffset?) version.RecordedAt)
            .SingleOrDefaultAsync(cancellationToken);
        if (recordedAt == null || replacement.RecordedAt <= recordedAt || replacement.RecordedAt == DateTimeOffset.MaxValue ||
            replacement.SupersededAt != DateTimeOffset.MaxValue)
        {
            return false;
        }

        await current.ExecuteUpdateAsync(setters => setters.SetProperty(version => version.SupersededAt,
            replacement.RecordedAt), cancellationToken);
        context.Entry(replacement).State = EntityState.Added;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken)
    {
        var photos = context.Photos.Where(photo => photo.Id == id);
        var updated = await photos.Where(photo => photo.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.DeletedAt, deletedAt), cancellationToken);
        return updated == 1 || await photos.AnyAsync(cancellationToken);
    }
}
