using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Core;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Projects term versions visible at a transaction-time instant without tracking them.
/// </summary>
public sealed class TermReadService(DataContext context) : ITermReadService
{
    /// <inheritdoc />
    public async Task<PagedList<TermDto>> GetAsOfPageAsync(DateTimeOffset knownAt, int pageNumber, int pageSize,
        CancellationToken cancellationToken, string? name = null, bool newestFirst = false)
    {
        var matches = TermsKnownAt(knownAt);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var search = name.Trim().ToLowerInvariant();
            matches = matches.Where(version => version.Name.ToLower().Contains(search));
        }

        var count = await matches.CountAsync(cancellationToken);
        var offset = (pageNumber - 1L) * pageSize;
        if (offset >= count)
        {
            return new PagedList<TermDto>([], count, pageNumber, pageSize);
        }

        var ordered = matches.OrderBy(version => version.Name);
        if (newestFirst)
        {
            ordered = context.Database.IsSqlite()
                ? matches.OrderByDescending(version => version.CreatedAt.ToString())
                : matches.OrderByDescending(version => version.CreatedAt);
        }

        var rows = await ordered.ThenBy(version => version.Id).Skip((int) offset).Take(pageSize)
            .ToListAsync(cancellationToken);
        return new PagedList<TermDto>(rows, count, pageNumber, pageSize);
    }

    /// <inheritdoc />
    public Task<TermDto?> FindAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null)
    {
        return TermsKnownAt(knownAt ?? DateTimeOffset.UtcNow)
            .SingleOrDefaultAsync(term => term.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<PagedList<TermRelationDto>?> FindRelationsAsync(Guid id, DateTimeOffset knownAt,
        CancellationToken cancellationToken, int pageNumber = 1, int pageSize = 25)
    {
        knownAt = knownAt.ToUniversalTime();
        var terms = TermsKnownAt(knownAt);
        if (!await terms.AnyAsync(term => term.Id == id, cancellationToken))
        {
            return null;
        }

        var assertions = context.TermRelationVersions.AsNoTracking()
            .Where(version => version.SubjectTermId == id || version.ObjectTermId == id);
        if (context.Database.IsSqlite())
        {
            // SQLite stores UTC instants as sortable text and cannot compare DateTimeOffset values directly.
            var utc = knownAt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture);
            assertions = assertions.Where(version => version.RecordedAt.ToString().CompareTo(utc) <= 0 &&
                version.SupersededAt.ToString().CompareTo(utc) > 0 &&
                (version.Relation.DeletedAt == null || version.Relation.DeletedAt.Value.ToString().CompareTo(utc) > 0));
        }
        else
        {
            assertions = assertions.Where(version => version.RecordedAt <= knownAt && knownAt < version.SupersededAt &&
                (version.Relation.DeletedAt == null || knownAt < version.Relation.DeletedAt));
        }

        var matches = from version in assertions
                      join subject in terms on version.SubjectTermId equals subject.Id
                      join target in terms on version.ObjectTermId equals target.Id
                      orderby version.RelationId
                      select new TermRelationDto(version.RelationId, version.ArchiveId, version.SubjectTermId,
                          version.ObjectTermId, version.Description, subject.Name, target.Name);
        var count = await matches.CountAsync(cancellationToken);
        var offset = (pageNumber - 1L) * pageSize;
        if (offset >= count)
        {
            return new PagedList<TermRelationDto>([], count, pageNumber, pageSize);
        }

        var rows = await matches.Skip((int) offset).Take(pageSize).ToListAsync(cancellationToken);
        return new PagedList<TermRelationDto>(rows, count, pageNumber, pageSize);
    }

    private IQueryable<TermDto> TermsKnownAt(DateTimeOffset knownAt)
    {
        knownAt = knownAt.ToUniversalTime();
        var matches = context.TermVersions.AsNoTracking();
        if (context.Database.IsSqlite())
        {
            // SQLite stores UTC instants as sortable text and cannot compare DateTimeOffset values directly.
            var utc = knownAt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture);
            matches = matches.Where(version => version.RecordedAt.ToString().CompareTo(utc) <= 0 &&
                version.SupersededAt.ToString().CompareTo(utc) > 0 &&
                (version.Term.DeletedAt == null || version.Term.DeletedAt.Value.ToString().CompareTo(utc) > 0));
        }
        else
        {
            matches = matches.Where(version => version.RecordedAt <= knownAt && knownAt < version.SupersededAt &&
                (version.Term.DeletedAt == null || knownAt < version.Term.DeletedAt));
        }

        return matches.Select(version => new TermDto
        {
            Id = version.TermId,
            CreatedAt = version.Term.CreatedAt,
            ArchiveId = version.ArchiveId,
            RecordedAt = version.RecordedAt,
            Name = version.Name,
            Description = version.Description,
            Category = version.Category,
            Source = version.Source
        });
    }
}
