using MediatR;
using Smurfs.Application.Core;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Hides a term relationship while retaining its recorded assertions.
/// </summary>
public static class DeleteTermRelation
{
    /// <summary>
    /// Identifies the relationship to delete.
    /// </summary>
    public sealed record Command(Guid Id) : IRequest<Result<Unit>>;

    /// <summary>
    /// Marks the relationship deleted or reports that it is missing.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Result<Unit>>
    {
        /// <inheritdoc />
        public async Task<Result<Unit>> Handle(Command request, CancellationToken cancellationToken)
        {
            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var exists = await unit.Terms.SoftDeleteRelationAsync(request.Id, DateTimeOffset.UtcNow, cancellationToken);
            return exists ? Result<Unit>.Success(Unit.Value) : Result<Unit>.Failure("Relation not found.");
        }
    }
}
