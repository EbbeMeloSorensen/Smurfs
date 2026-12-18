using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Lists places with paging, filtering, and ordering.
/// </summary>
public static class ListPlaces
{
    /// <summary>
    /// Requests a page using the supplied parameters.
    /// </summary>
    public sealed record Query(PlacesParams Params) : IRequest<Result<PagedList<PlaceDto>>>;

    /// <summary>
    /// Validates the parameters and reads the selected page.
    /// </summary>
    public sealed class Handler(IPlaceReadService places) : IRequestHandler<Query, Result<PagedList<PlaceDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<PagedList<PlaceDto>>> Handle(Query request, CancellationToken cancellationToken)
        {
            var parameters = request.Params;
            if (parameters.PageNumber < 1 || parameters.PageSize < 1)
            {
                return Result<PagedList<PlaceDto>>.Failure("Page number and page size must be positive.");
            }

            var sorting = parameters.Sorting?.Trim().ToLowerInvariant() ?? "name";
            if (sorting is not ("name" or "created"))
            {
                return Result<PagedList<PlaceDto>>.Failure("Sorting must be name or created.");
            }

            var page = await places.GetAsOfPageAsync(parameters.KnownAt ?? DateTimeOffset.UtcNow,
                parameters.PageNumber, parameters.PageSize, cancellationToken, parameters.Name, sorting == "created");
            return Result<PagedList<PlaceDto>>.Success(page);
        }
    }
}
