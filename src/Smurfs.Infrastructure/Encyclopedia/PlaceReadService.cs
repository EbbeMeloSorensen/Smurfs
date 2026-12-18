using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Core;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Projects place versions visible at a transaction-time instant without tracking them.
/// </summary>
public sealed class PlaceReadService(DataContext context) : IPlaceReadService
{
    /// <inheritdoc />
    public async Task<PagedList<PlaceDto>> GetAsOfPageAsync(DateTimeOffset knownAt, int pageNumber, int pageSize,
        CancellationToken cancellationToken, string? name = null, bool newestFirst = false)
    {
        var matches = PlacesKnownAt(knownAt);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var search = name.Trim().ToLowerInvariant();
            matches = matches.Where(version => version.Name.ToLower().Contains(search));
        }

        var count = await matches.CountAsync(cancellationToken);
        var offset = (pageNumber - 1L) * pageSize;
        if (offset >= count)
        {
            return new PagedList<PlaceDto>([], count, pageNumber, pageSize);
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
        return new PagedList<PlaceDto>(rows, count, pageNumber, pageSize);
    }

    /// <inheritdoc />
    public Task<PlaceDto?> FindAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null)
    {
        return PlacesKnownAt(knownAt ?? DateTimeOffset.UtcNow)
            .SingleOrDefaultAsync(place => place.Id == id, cancellationToken);
    }

    private IQueryable<PlaceDto> PlacesKnownAt(DateTimeOffset knownAt)
    {
        knownAt = knownAt.ToUniversalTime();
        var matches = context.PlaceVersions.AsNoTracking();
        if (context.Database.IsSqlite())
        {
            // SQLite stores UTC instants as sortable text and cannot compare DateTimeOffset values directly.
            var utc = knownAt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture);
            matches = matches.Where(version => version.RecordedAt.ToString().CompareTo(utc) <= 0 &&
                version.SupersededAt.ToString().CompareTo(utc) > 0 &&
                (version.Place.DeletedAt == null || version.Place.DeletedAt.Value.ToString().CompareTo(utc) > 0));
        }
        else
        {
            matches = matches.Where(version => version.RecordedAt <= knownAt && knownAt < version.SupersededAt &&
                (version.Place.DeletedAt == null || knownAt < version.Place.DeletedAt));
        }

        return matches.Select(version => new PlaceDto
        {
            Id = version.PlaceId,
            CreatedAt = version.Place.CreatedAt,
            ArchiveId = version.ArchiveId,
            RecordedAt = version.RecordedAt,
            Name = version.Name,
            Latitude = version.Latitude,
            Longitude = version.Longitude
        });
    }
}
