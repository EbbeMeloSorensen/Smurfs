using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Lists people with paging, filtering, and ordering.
/// </summary>
public static class ListPeople
{
    /// <summary>
    /// Requests a page using the supplied parameters.
    /// </summary>
    public sealed record Query(PeopleParams Params) : IRequest<Result<PagedList<PersonDto>>>;

    /// <summary>
    /// Validates the parameters and reads the selected page.
    /// </summary>
    public sealed class Handler(IPersonReadService people) : IRequestHandler<Query, Result<PagedList<PersonDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<PagedList<PersonDto>>> Handle(Query request, CancellationToken cancellationToken)
        {
            var parameters = request.Params;
            if (parameters.PageNumber < 1 || parameters.PageSize < 1)
            {
                return Result<PagedList<PersonDto>>.Failure("Page number and page size must be positive.");
            }

            var sorting = parameters.Sorting?.Trim().ToLowerInvariant() ?? "name";
            if (sorting is not ("name" or "created"))
            {
                return Result<PagedList<PersonDto>>.Failure("Sorting must be name or created.");
            }

            var now = DateTimeOffset.UtcNow;
            var validOn = parameters.ValidOn ?? DateOnly.FromDateTime(now.UtcDateTime);
            var knownAt = parameters.KnownAt ?? now;
            var page = await people.GetAsOfPageAsync(validOn, knownAt,
                parameters.PageNumber, parameters.PageSize, parameters.IncludeNotAlive, cancellationToken,
                parameters.FullName ?? parameters.Name, sorting == "created", includeNickname: parameters.FullName is null);
            return Result<PagedList<PersonDto>>.Success(page);
        }
    }
}
