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
    public sealed record Query(Guid Id, DateOnly? ValidOn, DateTimeOffset? KnownAt) :
        IRequest<Result<IReadOnlyList<PersonRelationDto>>>;

    /// <summary>
    /// Resolves the temporal defaults and reads the person's matching relations.
    /// </summary>
    public sealed class Handler(IPersonReadService people) :
        IRequestHandler<Query, Result<IReadOnlyList<PersonRelationDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<IReadOnlyList<PersonRelationDto>>> Handle(Query request, CancellationToken cancellationToken)
        {
            var now = DateTimeOffset.UtcNow;
            var validOn = request.ValidOn ?? DateOnly.FromDateTime(now.UtcDateTime);
            var knownAt = (request.KnownAt ?? now).ToUniversalTime();
            var relations = await people.FindRelationsAsync(request.Id, validOn, knownAt, cancellationToken);
            return relations is null
                ? Result<IReadOnlyList<PersonRelationDto>>.Failure("Person not found.")
                : Result<IReadOnlyList<PersonRelationDto>>.Success(relations);
        }
    }
}
