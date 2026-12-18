using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Lists terms with paging, filtering, and ordering.
/// </summary>
public static class ListTerms
{
    /// <summary>
    /// Requests a page using the supplied parameters.
    /// </summary>
    public sealed record Query(TermsParams Params) : IRequest<Result<PagedList<TermDto>>>;

    /// <summary>
    /// Validates the parameters and reads the selected page.
    /// </summary>
    public sealed class Handler(ITermReadService terms) : IRequestHandler<Query, Result<PagedList<TermDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<PagedList<TermDto>>> Handle(Query request, CancellationToken cancellationToken)
        {
            var parameters = request.Params;
            if (parameters.PageNumber < 1 || parameters.PageSize < 1)
            {
                return Result<PagedList<TermDto>>.Failure("Page number and page size must be positive.");
            }

            var sorting = parameters.Sorting?.Trim().ToLowerInvariant() ?? "name";
            if (sorting is not ("name" or "created"))
            {
                return Result<PagedList<TermDto>>.Failure("Sorting must be name or created.");
            }

            var page = await terms.GetAsOfPageAsync(parameters.KnownAt ?? DateTimeOffset.UtcNow,
                parameters.PageNumber, parameters.PageSize, cancellationToken, parameters.Name, sorting == "created");
            return Result<PagedList<TermDto>>.Success(page);
        }
    }
}
