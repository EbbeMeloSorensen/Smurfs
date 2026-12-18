using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves one Encyclopedia place by identifier.
/// </summary>
public static class PlaceDetails
{
    /// <summary>
    /// Identifies the place to retrieve.
    /// </summary>
    public sealed record Query(Guid Id, DateTimeOffset? KnownAt = null) : IRequest<Result<PlaceDto>>;

    /// <summary>
    /// Retrieves the selected place version or reports that it is unavailable.
    /// </summary>
    public sealed class Handler(IPlaceReadService places) : IRequestHandler<Query, Result<PlaceDto>>
    {
        /// <inheritdoc />
        public async Task<Result<PlaceDto>> Handle(Query request, CancellationToken cancellationToken)
        {
            var place = await places.FindAsync(request.Id, cancellationToken, request.KnownAt);
            return place is null
                ? Result<PlaceDto>.Failure("Place not found.")
                : Result<PlaceDto>.Success(place);
        }
    }
}
