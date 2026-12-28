using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Core;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Projects photo versions visible at a transaction-time instant without tracking them.
/// </summary>
public sealed class PhotoReadService(DataContext context) : IPhotoReadService
{
    /// <inheritdoc />
    public async Task<PagedList<PhotoDto>> GetAsOfPageAsync(DateTimeOffset knownAt, int pageNumber, int pageSize,
        CancellationToken cancellationToken, string? filePath = null, string? title = null, bool newestFirst = false)
    {
        var matches = PhotosKnownAt(knownAt);
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            var search = filePath.Trim().ToLowerInvariant();
            matches = matches.Where(version => version.FilePath.ToLower().Contains(search));
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            var search = title.Trim().ToLowerInvariant();
            matches = matches.Where(version => version.Title != null && version.Title.ToLower().Contains(search));
        }

        var count = await matches.CountAsync(cancellationToken);
        var offset = (pageNumber - 1L) * pageSize;
        if (offset >= count)
        {
            return new PagedList<PhotoDto>([], count, pageNumber, pageSize);
        }

        var ordered = matches.OrderBy(version => version.FilePath);
        if (newestFirst)
        {
            ordered = context.Database.IsSqlite()
                ? matches.OrderByDescending(version => version.CreatedAt.ToString())
                : matches.OrderByDescending(version => version.CreatedAt);
        }

        var rows = await ordered.ThenBy(version => version.Id).Skip((int) offset).Take(pageSize)
            .ToListAsync(cancellationToken);
        return new PagedList<PhotoDto>(rows, count, pageNumber, pageSize);
    }

    /// <inheritdoc />
    public Task<PhotoDto?> FindAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null)
    {
        return PhotosKnownAt(knownAt ?? DateTimeOffset.UtcNow)
            .SingleOrDefaultAsync(photo => photo.Id == id, cancellationToken);
    }

    private IQueryable<PhotoDto> PhotosKnownAt(DateTimeOffset knownAt)
    {
        knownAt = knownAt.ToUniversalTime();
        var matches = context.PhotoVersions.AsNoTracking();
        if (context.Database.IsSqlite())
        {
            // SQLite stores UTC instants as sortable text and cannot compare DateTimeOffset values directly.
            var utc = knownAt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture);
            matches = matches.Where(version => version.RecordedAt.ToString().CompareTo(utc) <= 0 &&
                version.SupersededAt.ToString().CompareTo(utc) > 0 &&
                (version.Photo.DeletedAt == null || version.Photo.DeletedAt.Value.ToString().CompareTo(utc) > 0));
        }
        else
        {
            matches = matches.Where(version => version.RecordedAt <= knownAt && knownAt < version.SupersededAt &&
                (version.Photo.DeletedAt == null || knownAt < version.Photo.DeletedAt));
        }

        return matches.Select(version => new PhotoDto
        {
            Id = version.PhotoId,
            CreatedAt = version.Photo.CreatedAt,
            ArchiveId = version.ArchiveId,
            RecordedAt = version.RecordedAt,
            FilePath = version.FilePath,
            PhotoAssetId = version.PhotoAssetId,
            ManagedRelativePath = version.PhotoAsset == null ? null : version.PhotoAsset.RelativePath,
            Title = version.Title,
            Description = version.Description,
            Category = version.Category,
            Source = version.Source,
            Photographer = version.Photographer,
            Copyright = version.Copyright,
            DateTaken = version.DateTaken,
            CaptureDate = EncyclopediaExport.CaptureDateRow.FromVersion(version),
            DateTakenEvidence = version.DateTakenEvidence,
            UtcOffset = version.UtcOffset,
            Latitude = version.Latitude,
            Longitude = version.Longitude,
            Altitude = version.Altitude,
            Width = version.Width,
            Height = version.Height,
            Orientation = version.Orientation,
            FileSize = version.FileSize,
            FileType = version.FileType,
            CameraMake = version.CameraMake,
            CameraModel = version.CameraModel,
            FileHash = version.FileHash
        });
    }
}
