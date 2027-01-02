using System.Text.Json.Serialization;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Domain.Encyclopedia;
using CalendarRow = Smurfs.Application.Encyclopedia.EncyclopediaExport.CaptureDateRow;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Describes one explicit metadata edit.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoEdit(string Field, string Mode, string? Value = null, CalendarRow? Date = null);

/// <summary>
/// Pins a photo selection to the archives the operator saw.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoBatch(Guid OperationId, Dictionary<Guid, Guid> Selection, PhotoEdit[] Edits,
    string? SourceFolder = null, string? Preview = null, bool Confirm = false, bool Merge = false);

/// <summary>
/// Describes one proposed change.
/// </summary>
public sealed record PhotoDifference(string Field, string? Before, string? After);

/// <summary>
/// Reports changes and placement consequences for one photo.
/// </summary>
public sealed record PhotoReview(Guid Id, string Path, PhotoDifference[] Changes, string? Destination, bool Pending);

/// <summary>
/// Returns a review, durable result or rejection.
/// </summary>
public sealed record PhotoBatchResult(string? Preview = null, PhotoReview[]? Rows = null, int MergeCount = 0,
    Guid[]? Archives = null, string? Error = null, bool Conflict = false);

/// <summary>
/// Processes an approved preview as one catalog transaction.
/// </summary>
public interface IPhotoBulkService
{
    /// <summary>
    /// Previews or applies an operation.
    /// </summary>
    Task<PhotoBatchResult> RunAsync(PhotoBatch batch, bool apply, CancellationToken token);

    /// <summary>
    /// Returns the recorded result after a lost response.
    /// </summary>
    Task<PhotoBatchResult?> FindAsync(Guid operationId, CancellationToken token);
}

/// <summary>
/// Copies protected metadata verbatim and changes only explicitly requested fields.
/// </summary>
public static class PhotoBulk
{
    /// <summary>
    /// Constructs and validates a candidate without attaching it to a context.
    /// </summary>
    public static (PhotoReview Review, PhotoVersion? Replacement) Prepare(PhotoVersion v, PhotoEdit[] edits, DateTimeOffset now)
    {
        var differences = new List<PhotoDifference>();
        var fields = edits.ToDictionary(e => e.Field);
        string? Change(string key, string? value)
        {
            if (!fields.Remove(key, out var edit))
            {
                return value;
            }

            var text = edit.Value?.Trim();
            if (edit.Date != null || (edit.Mode == "clear" ? edit.Value != null : string.IsNullOrEmpty(text)))
            {
                throw new ArgumentException($"Invalid value for {key}.");
            }

            var result = edit.Mode switch
            {
                "set" => text,
                "fill" => string.IsNullOrWhiteSpace(value) ? text : value,
                "clear" => null,
                "append" when key is "description" or "dateTakenEvidence" =>
                    string.IsNullOrWhiteSpace(value) ? text : value + "\n" + text,
                _ => throw new ArgumentException($"Invalid operation for {key}.")
            };
            if (key == "desiredSubfolder" && value != result && string.Equals(value, result, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Case-only folder changes require a distinct intermediate name.");
            }

            if (result != value)
            {
                differences.Add(new(key, value, result));
            }

            return result;
        }

        var calendar = CalendarRow.FromVersion(v);
        var timestamp = v.DateTaken;
        var offset = v.UtcOffset;
        if (fields.Remove("captureDate", out var date))
        {
            if (date.Value != null || date.Mode is not ("set" or "fill" or "clear") ||
                (date.Mode == "clear") != (date.Date == null))
            {
                throw new ArgumentException("Invalid capture date operation.");
            }

            if (date.Mode != "fill" || (timestamp == null && calendar == null))
            {
                if (timestamp != null || calendar != date.Date || offset != null)
                {
                    differences.Add(new("captureDate", timestamp?.ToString("O") ?? calendar?.ToString(), date.Date?.ToString()));
                }

                timestamp = null;
                offset = null;
                calendar = date.Date;
            }
        }

        var content = new UpdatePhoto.PhotoRequest
        {
            ExpectedArchiveId = v.ArchiveId,
            FilePath = v.FilePath,
            Title = Change("title", v.Title),
            Description = Change("description", v.Description),
            Source = Change("source", v.Source),
            Photographer = Change("photographer", v.Photographer),
            Copyright = Change("copyright", v.Copyright),
            Category = Change("category", v.Category),
            DesiredSubfolder = Change("desiredSubfolder", v.DesiredSubfolder),
            DateTakenEvidence = Change("dateTakenEvidence", v.DateTakenEvidence),
            DateTaken = timestamp,
            CaptureDate = calendar,
            UtcOffset = offset,
            Latitude = v.Latitude,
            Longitude = v.Longitude,
            Altitude = v.Altitude,
            Width = v.Width,
            Height = v.Height,
            Orientation = v.Orientation,
            FileSize = v.FileSize,
            FileType = v.FileType,
            FileHash = v.FileHash,
            CameraMake = v.CameraMake,
            CameraModel = v.CameraModel
        };
        if (fields.Count > 0 || (v.PhotoAsset == null && edits.Any(e => e.Field == "desiredSubfolder")))
        {
            throw new ArgumentException("Unsupported field or unmanaged folder selection.");
        }

        if (content.Validate() is { } error)
        {
            throw new ArgumentException(error);
        }

        var folder = v.PhotoAsset == null ? null :
            ManagedPhotoPath.Folder(CalendarRow.ConfirmedYear(timestamp, calendar), content.DesiredSubfolder);
        var path = v.PhotoAsset?.RelativePath.Replace('\\', '/');
        var pending = path != null && !string.Equals(path[..path.LastIndexOf('/')], folder, StringComparison.OrdinalIgnoreCase);
        return (new(v.PhotoId, v.FilePath, differences.ToArray(), folder, pending),
            differences.Count == 0 ? null : content.CreateVersion(v.Photo, now, asset: v.PhotoAsset, previous: v));
    }
}
