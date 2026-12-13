using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves relationship assertions for one person at two independent times.
/// </summary>
public static class ListPersonRelations
{
    /// <summary>
    /// Identifies the person and optionally overrides the current UTC date or instant.
    /// </summary>
    public sealed record Query(Guid Id, RelationParams Params) : IRequest<Result<PagedList<PersonRelationDto>>?>;

    /// <summary>
    /// Supplies paging and temporal coordinates for a person's relations.
    /// </summary>
    public sealed class RelationParams : PagingParams
    {
        /// <summary>
        /// Gets or sets the date for which relations must apply.
        /// </summary>
        public DateOnly? ValidOn { get; set; }

        /// <summary>
        /// Gets or sets the recording instant to query.
        /// </summary>
        public DateTimeOffset? KnownAt { get; set; }
    }

    /// <summary>
    /// Resolves the temporal defaults and reads the person's matching relations.
    /// </summary>
    public sealed class Handler(IPersonReadService people) :
        IRequestHandler<Query, Result<PagedList<PersonRelationDto>>?>
    {
        /// <inheritdoc />
        public async Task<Result<PagedList<PersonRelationDto>>?> Handle(Query request, CancellationToken cancellationToken)
        {
            var parameters = request.Params;
            if (parameters.PageNumber < 1 || parameters.PageSize < 1)
            {
                return Result<PagedList<PersonRelationDto>>.Failure("Page number and page size must be positive.");
            }

            var now = DateTimeOffset.UtcNow;
            var validOn = parameters.ValidOn ?? DateOnly.FromDateTime(now.UtcDateTime);
            var knownAt = (parameters.KnownAt ?? now).ToUniversalTime();
            var relations = await people.FindRelationsAsync(request.Id, validOn, knownAt, cancellationToken,
                parameters.PageNumber, parameters.PageSize);
            return relations is null ? null : Result<PagedList<PersonRelationDto>>.Success(relations);
        }
    }
}
