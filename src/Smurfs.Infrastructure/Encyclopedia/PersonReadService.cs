using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Core;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Projects Encyclopedia profiles from the shared AppData context without tracking.
/// </summary>
public sealed class PersonReadService(DataContext context) : IPersonReadService
{
    private static readonly Expression<Func<PersonVersion, PersonDto>> ToPerson = version => new PersonDto
    {
        Id = version.PersonId,
        CreatedAt = version.Person.CreatedAt,
        ArchiveId = version.ArchiveId,
        RecordedAt = version.RecordedAt,
        ValidFrom = version.ValidFrom,
        ValidTo = version.ValidTo,
        FirstName = version.FirstName,
        Surname = version.Surname,
        Nickname = version.Nickname,
        Category = version.Category,
        Description = version.Description,
        Gender = version.Gender,
        StreetAddress = version.StreetAddress,
        PostalCode = version.PostalCode,
        City = version.City,
        Country = version.Country,
        PhoneNumber = version.PhoneNumber,
        EmailAddress = version.EmailAddress,
        LatestPossibleBirthDate = version.LatestPossibleBirthDate,
        EarliestPossibleDeathDate = version.EarliestPossibleDeathDate
    };

    /// <inheritdoc />
    public async Task<PagedList<PersonDto>> GetPageAsync(
        int pageNumber, int pageSize, CancellationToken cancellationToken,
        string? name = null, bool newestFirst = false, bool includeNickname = true)
    {
        var versions = SelectedVersions();
        if (!string.IsNullOrWhiteSpace(name))
        {
            var search = name.Trim().ToLowerInvariant();
            versions = versions.Where(version =>
                ((version.FirstName ?? "") + " " + (version.Surname ?? "")).Trim().ToLower().Contains(search) ||
                (includeNickname && (version.Nickname ?? "").ToLower().Contains(search)));
        }

        var count = await versions.CountAsync(cancellationToken);
        var offset = (pageNumber - 1L) * pageSize;
        if (offset >= count)
        {
            return new PagedList<PersonDto>([], count, pageNumber, pageSize);
        }

        var ordered = newestFirst
            ? OrderNewestFirst(versions)
            : versions.OrderBy(version => version.Surname ?? "").ThenBy(version => version.FirstName ?? "");
        var items = await ordered.ThenBy(version => version.PersonId)
            .Skip((int) offset)
            .Take(pageSize)
            .Select(ToPerson)
            .ToListAsync(cancellationToken);

        return new PagedList<PersonDto>(items, count, pageNumber, pageSize);
    }

    /// <inheritdoc />
    public Task<PersonDto?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        return SelectedVersions().Where(version => version.PersonId == id)
            .Select(ToPerson)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private IQueryable<PersonVersion> SelectedVersions()
    {
        var current = context.PersonVersions.AsNoTracking()
            .Where(version => version.SupersededAt == DateTimeOffset.MaxValue);
        return current.Where(version => version.Person.DeletedAt == null && version.ArchiveId == current
            .Where(candidate => candidate.PersonId == version.PersonId)
            .OrderByDescending(candidate => candidate.ValidFrom)
            .ThenByDescending(candidate => candidate.ArchiveId)
            .Select(candidate => candidate.ArchiveId)
            .FirstOrDefault());
    }

    private IOrderedQueryable<PersonVersion> OrderNewestFirst(IQueryable<PersonVersion> versions)
    {
        // SQLite stores the server-assigned UTC timestamps as text and cannot order DateTimeOffset directly.
        return context.Database.IsSqlite()
            ? versions.OrderByDescending(version => version.Person.CreatedAt.ToString())
            : versions.OrderByDescending(version => version.Person.CreatedAt);
    }
}
