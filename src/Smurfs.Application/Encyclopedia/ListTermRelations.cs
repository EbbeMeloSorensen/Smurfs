using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves relationship assertions for one term at a knowledge instant.
/// </summary>
public static class ListTermRelations
{
    /// <summary>
    /// Identifies the term and optionally overrides the current UTC instant.
    /// </summary>
    public sealed record Query(Guid Id, RelationParams Params) : IRequest<Result<PagedList<TermRelationDto>>?>;

    /// <summary>
    /// Supplies paging and a knowledge instant for a term's relations.
    /// </summary>
    public sealed class RelationParams : PagingParams
    {
        /// <summary>
        /// Gets or sets the recording instant to query.
        /// </summary>
        public DateTimeOffset? KnownAt { get; set; }
    }

    /// <summary>
    /// Resolves the knowledge instant and reads the term's matching relations.
    /// </summary>
    public sealed class Handler(ITermReadService terms) :
        IRequestHandler<Query, Result<PagedList<TermRelationDto>>?>
    {
        /// <inheritdoc />
        public async Task<Result<PagedList<TermRelationDto>>?> Handle(Query request, CancellationToken cancellationToken)
        {
            var parameters = request.Params;
            if (parameters.PageNumber < 1 || parameters.PageSize < 1)
            {
                return Result<PagedList<TermRelationDto>>.Failure("Page number and page size must be positive.");
            }

            var now = DateTimeOffset.UtcNow;
            var knownAt = (parameters.KnownAt ?? now).ToUniversalTime();
            var relations = await terms.FindRelationsAsync(request.Id, knownAt, cancellationToken,
                parameters.PageNumber, parameters.PageSize);
            return relations is null ? null : Result<PagedList<TermRelationDto>>.Success(relations);
        }
    }
}
