using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.Repositories;

internal sealed class TermRepository(DataContext context) : ITermRepository
{
    public async Task AddAsync(TermVersion initialVersion, CancellationToken cancellationToken = default)
    {
        await context.TermVersions.AddAsync(initialVersion, cancellationToken);
    }

    public Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.Terms.AnyAsync(term => term.Id == id && term.DeletedAt == null, cancellationToken);
    }

    public Task<TermVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.TermVersions.AsNoTracking().Include(version => version.Term)
            .SingleOrDefaultAsync(version => version.TermId == id && version.Term.DeletedAt == null &&
                version.SupersededAt == DateTimeOffset.MaxValue, cancellationToken);
    }

    public async Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, TermVersion replacement,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Serialize revisions and deletion on the same identity row.
        var locked = await context.Terms.Where(term => term.Id == replacement.TermId && term.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(term => term.DeletedAt, term => term.DeletedAt),
                cancellationToken);
        if (locked == 0)
        {
            return false;
        }

        var current = context.TermVersions.Where(version => version.TermId == replacement.TermId &&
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
        var terms = context.Terms.Where(term => term.Id == id);
        var updated = await terms.Where(term => term.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(term => term.DeletedAt, deletedAt), cancellationToken);
        return updated == 1 || await terms.AnyAsync(cancellationToken);
    }
}
