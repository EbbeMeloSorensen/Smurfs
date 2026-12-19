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

    public async Task<bool> TryCreateRelationAsync(TermRelationVersion initialVersion, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (initialVersion.RecordedAt != initialVersion.Relation.CreatedAt ||
            !await LockRelationParticipantsAsync(initialVersion, cancellationToken))
        {
            return false;
        }

        context.TermRelationVersions.Add(initialVersion);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<TermRelationVersion?> FindCurrentRelationAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.TermRelationVersions.AsNoTracking().Include(version => version.Relation)
            .SingleOrDefaultAsync(version => version.RelationId == id && version.Relation.DeletedAt == null &&
                version.SupersededAt == DateTimeOffset.MaxValue, cancellationToken);
    }

    public async Task<bool> ReplaceRelationAsync(Guid expectedArchiveId, TermRelationVersion replacement,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (!await LockRelationParticipantsAsync(replacement, cancellationToken))
        {
            return false;
        }

        var activeRelation = await context.TermRelations
            .Where(relation => relation.Id == replacement.RelationId && relation.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(relation => relation.DeletedAt, relation => relation.DeletedAt),
                cancellationToken);
        if (activeRelation == 0)
        {
            return false;
        }

        var current = context.TermRelationVersions.Where(version => version.ArchiveId == expectedArchiveId &&
            version.RelationId == replacement.RelationId && version.SupersededAt == DateTimeOffset.MaxValue);
        var recordedAt = await current.Select(version => (DateTimeOffset?) version.RecordedAt)
            .SingleOrDefaultAsync(cancellationToken);
        if (recordedAt == null || replacement.RecordedAt <= recordedAt)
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
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var terms = context.Terms.Where(term => term.Id == id);
        var updated = await terms.Where(term => term.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(term => term.DeletedAt, deletedAt), cancellationToken);
        if (updated == 0)
        {
            return await terms.AnyAsync(cancellationToken);
        }

        var relationIds = context.TermRelationVersions
            .Where(version => version.SupersededAt == DateTimeOffset.MaxValue &&
                (version.SubjectTermId == id || version.ObjectTermId == id))
            .Select(version => version.RelationId);
        await context.TermRelations.Where(relation => relation.DeletedAt == null && relationIds.Contains(relation.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(relation => relation.DeletedAt, deletedAt), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SoftDeleteRelationAsync(Guid id, DateTimeOffset deletedAt,
        CancellationToken cancellationToken)
    {
        var relations = context.TermRelations.Where(relation => relation.Id == id);
        var updated = await relations.Where(relation => relation.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(relation => relation.DeletedAt, deletedAt), cancellationToken);
        return updated > 0 || await relations.AnyAsync(cancellationToken);
    }

    private async Task<bool> LockRelationParticipantsAsync(TermRelationVersion version, CancellationToken cancellationToken)
    {
        if (version.SubjectTermId == version.ObjectTermId || string.IsNullOrWhiteSpace(version.Description) ||
            version.SupersededAt != DateTimeOffset.MaxValue || version.RecordedAt >= version.SupersededAt)
        {
            return false;
        }

        foreach (var participant in new[] { version.SubjectTermId, version.ObjectTermId }.Order())
        {
            if (!await LockActiveTermAsync(participant, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<bool> LockActiveTermAsync(Guid id, CancellationToken cancellationToken)
    {
        // Acquire the identity's write lock before checking or changing its timeline.
        return await context.Terms.Where(term => term.Id == id && term.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(term => term.DeletedAt, term => term.DeletedAt),
                cancellationToken) == 1;
    }
}
