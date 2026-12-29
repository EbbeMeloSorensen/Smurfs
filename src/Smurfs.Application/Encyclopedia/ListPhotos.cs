using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Lists photos with paging, filtering, and ordering.
/// </summary>
public static class ListPhotos
{
    /// <summary>
    /// Requests a page using the supplied parameters.
    /// </summary>
    public sealed record Query(PhotosParams Params) : IRequest<Result<PagedList<PhotoDto>>>;

    /// <summary>
    /// Validates the parameters and reads the selected page.
    /// </summary>
    public sealed class Handler(IPhotoReadService photos) : IRequestHandler<Query, Result<PagedList<PhotoDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<PagedList<PhotoDto>>> Handle(Query request, CancellationToken cancellationToken)
        {
            var parameters = request.Params;
            if (parameters.PageNumber < 1 || parameters.PageSize < 1)
            {
                return Result<PagedList<PhotoDto>>.Failure("Page number and page size must be positive.");
            }

            if (parameters.PendingRelocation && parameters.KnownAt != null)
            {
                return Result<PagedList<PhotoDto>>.Failure("Pending relocation requires current knowledge.");
            }

            var sorting = parameters.Sorting?.Trim().ToLowerInvariant() ?? "filepath";
            if (sorting is not ("filepath" or "created"))
            {
                return Result<PagedList<PhotoDto>>.Failure("Sorting must be filePath or created.");
            }

            var kind = parameters.CaptureKind?.Trim().ToLowerInvariant();
            var match = parameters.CaptureMatch?.Trim().ToLowerInvariant();
            if (kind is not ("any" or "dated" or "unknown" or "approximate" or "timestamp" or "year" or "month" or "day" or "range") ||
                match is not ("possible" or "definite") || parameters.CaptureFrom > parameters.CaptureTo ||
                (kind == "unknown" && (parameters.CaptureFrom != null || parameters.CaptureTo != null)))
            {
                return Result<PagedList<PhotoDto>>.Failure("Invalid capture category, match mode or date interval.");
            }

            var capture = new PhotoCaptureFilter(kind, parameters.CaptureFrom, parameters.CaptureTo, match == "definite");
            var page = await photos.GetAsOfPageAsync(parameters.KnownAt ?? DateTimeOffset.UtcNow,
                parameters.PageNumber, parameters.PageSize, cancellationToken, parameters.FilePath,
                parameters.Title, sorting == "created", capture, parameters.PendingRelocation);
            return Result<PagedList<PhotoDto>>.Success(page);
        }
    }
}
