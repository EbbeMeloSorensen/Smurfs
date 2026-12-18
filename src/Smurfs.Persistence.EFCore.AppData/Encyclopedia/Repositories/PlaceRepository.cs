using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.Repositories;

internal sealed class PlaceRepository(DataContext context) : IPlaceRepository
{
    public async Task AddAsync(PlaceVersion initialVersion, CancellationToken cancellationToken = default)
    {
        await context.PlaceVersions.AddAsync(initialVersion, cancellationToken);
    }

    public Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.Places.AnyAsync(place => place.Id == id && place.DeletedAt == null, cancellationToken);
    }

    public Task<PlaceVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.PlaceVersions.AsNoTracking().Include(version => version.Place)
            .SingleOrDefaultAsync(version => version.PlaceId == id && version.Place.DeletedAt == null &&
                version.SupersededAt == DateTimeOffset.MaxValue, cancellationToken);
    }

    public async Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, PlaceVersion replacement,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Serialize revisions and deletion on the same identity row.
        var locked = await context.Places.Where(place => place.Id == replacement.PlaceId && place.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(place => place.DeletedAt, place => place.DeletedAt),
                cancellationToken);
        if (locked == 0)
        {
            return false;
        }

        var current = context.PlaceVersions.Where(version => version.PlaceId == replacement.PlaceId &&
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
        var places = context.Places.Where(place => place.Id == id);
        var updated = await places.Where(place => place.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(place => place.DeletedAt, deletedAt), cancellationToken);
        return updated == 1 || await places.AnyAsync(cancellationToken);
    }
}
