using MediatR;
using Smurfs.Application.Core;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Hides an Encyclopedia term while retaining its recorded versions.
/// </summary>
public static class DeleteTerm
{
    /// <summary>
    /// Identifies the term to delete.
    /// </summary>
    public sealed record Command(Guid Id) : IRequest<Result<Unit>>;

    /// <summary>
    /// Marks an existing term deleted, or reports a missing identity.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Result<Unit>>
    {
        /// <inheritdoc />
        public async Task<Result<Unit>> Handle(Command request, CancellationToken cancellationToken)
        {
            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var exists = await unit.Terms.SoftDeleteAsync(request.Id, DateTimeOffset.UtcNow, cancellationToken);
            return exists ? Result<Unit>.Success(Unit.Value) : Result<Unit>.Failure("Term not found.");
        }
    }
}
