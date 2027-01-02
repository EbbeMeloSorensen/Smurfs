using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Core;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Projects photo versions visible at a transaction-time instant without tracking them.
/// </summary>
public sealed class PhotoReadService(DataContext context) : IPhotoReadService
{
    /// <inheritdoc />
    public async Task<PhotoFolder[]> FoldersAsync(DateTimeOffset? knownAt, CancellationToken token)
    {
        var photos = await PhotosKnownAt(knownAt ?? DateTimeOffset.UtcNow)
            .Where(p => p.PhotoAssetId != null).ToListAsync(token);
        return photos.OrderBy(p => p.FilePath, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id)
            .GroupBy(p => p.ExpectedFolder!, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new PhotoFolder(group.Key, group.Select(p =>
                new FolderMember(p.Id, p.ArchiveId, p.FilePath, knownAt == null ? p.DiffersFromExpectedFolder : null))
                .ToArray())).ToArray();
    }

    /// <inheritdoc />
    public async Task<PagedList<PhotoDto>> GetAsOfPageAsync(DateTimeOffset knownAt, int pageNumber, int pageSize,
        CancellationToken cancellationToken, string? filePath = null, string? title = null, bool newestFirst = false,
        PhotoCaptureFilter? capture = null, bool pendingRelocation = false)
    {
        var matches = PhotosKnownAt(knownAt, capture);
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

        if (pendingRelocation)
        {
            matches = matches.Where(photo => photo.PhotoAssetId != null);
        }

        var ordered = matches.OrderBy(version => version.FilePath);
        if (newestFirst)
        {
            ordered = context.Database.IsSqlite()
                ? matches.OrderByDescending(version => version.CreatedAt.ToString())
                : matches.OrderByDescending(version => version.CreatedAt);
        }

        var sorted = ordered.ThenBy(version => version.Id);
        var offset = (pageNumber - 1L) * pageSize;
        if (pendingRelocation)
        {
            // Use the portable folder policy on both providers. Retain only the requested page.
            var pending = new List<PhotoDto>();
            var total = 0;
            await foreach (var photo in sorted.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                if (photo.DiffersFromExpectedFolder)
                {
                    if (total >= offset && pending.Count < pageSize)
                    {
                        pending.Add(photo);
                    }

                    total++;
                }
            }

            return new PagedList<PhotoDto>(pending, total, pageNumber, pageSize);
        }

        var count = await matches.CountAsync(cancellationToken);
        if (offset >= count)
        {
            return new PagedList<PhotoDto>([], count, pageNumber, pageSize);
        }

        var rows = await sorted.Skip((int) offset).Take(pageSize)
            .ToListAsync(cancellationToken);
        return new PagedList<PhotoDto>(rows, count, pageNumber, pageSize);
    }

    /// <inheritdoc />
    public Task<PhotoDto?> FindAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null)
    {
        return PhotosKnownAt(knownAt ?? DateTimeOffset.UtcNow)
            .SingleOrDefaultAsync(photo => photo.Id == id, cancellationToken);
    }

    private static IQueryable<PhotoVersion> FilterCapture(IQueryable<PhotoVersion> versions, PhotoCaptureFilter filter)
    {
        if (filter.Kind == "unknown")
        {
            return versions.Where(v => v.DateTaken == null && EF.Property<DatePrecision?>(v, "_capturePrecision") == null);
        }

        if (filter.Kind == "dated" || filter.From != null || filter.To != null)
        {
            versions = versions.Where(v => v.DateTaken != null || EF.Property<DatePrecision?>(v, "_capturePrecision") != null);
        }

        if (filter.Kind == "timestamp")
        {
            versions = versions.Where(v => v.DateTaken != null);
        }
        else if (filter.Kind == "approximate")
        {
            versions = versions.Where(v => EF.Property<int?>(v, "_nominalYear") != null);
        }
        else if (Enum.TryParse<DatePrecision>(filter.Kind, true, out var precision))
        {
            versions = versions.Where(v => EF.Property<DatePrecision?>(v, "_capturePrecision") == precision);
        }

        // Overlap compares opposite endpoints. Containment needs a known bound on each requested side.
        if (filter.From is { } from)
        {
            versions = versions.Where(v => v.DateTaken != null
                ? DateOnly.FromDateTime(v.DateTaken.Value) >= from
                : filter.Definite
                    ? EF.Property<DateOnly?>(v, "_earliestCaptureDate") >= from
                    : EF.Property<DateOnly?>(v, "_latestCaptureDate") == null || EF.Property<DateOnly?>(v, "_latestCaptureDate") >= from);
        }

        if (filter.To is { } to)
        {
            versions = versions.Where(v => v.DateTaken != null
                ? DateOnly.FromDateTime(v.DateTaken.Value) <= to
                : filter.Definite
                    ? EF.Property<DateOnly?>(v, "_latestCaptureDate") <= to
                    : EF.Property<DateOnly?>(v, "_earliestCaptureDate") == null || EF.Property<DateOnly?>(v, "_earliestCaptureDate") <= to);
        }

        return versions;
    }

    private IQueryable<PhotoDto> PhotosKnownAt(DateTimeOffset knownAt, PhotoCaptureFilter? capture = null)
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

        if (capture != null)
        {
            matches = FilterCapture(matches, capture);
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
            DesiredSubfolder = version.DesiredSubfolder,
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
