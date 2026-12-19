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

            var sorting = parameters.Sorting?.Trim().ToLowerInvariant() ?? "filepath";
            if (sorting is not ("filepath" or "created"))
            {
                return Result<PagedList<PhotoDto>>.Failure("Sorting must be filePath or created.");
            }

            var page = await photos.GetAsOfPageAsync(parameters.KnownAt ?? DateTimeOffset.UtcNow,
                parameters.PageNumber, parameters.PageSize, cancellationToken, parameters.FilePath,
                parameters.Title, sorting == "created");
            return Result<PagedList<PhotoDto>>.Success(page);
        }
    }
}
