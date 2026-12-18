using MediatR;
using Smurfs.Application.Core;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Hides an Encyclopedia place while retaining its recorded versions.
/// </summary>
public static class DeletePlace
{
    /// <summary>
    /// Identifies the place to delete.
    /// </summary>
    public sealed record Command(Guid Id) : IRequest<Result<Unit>>;

    /// <summary>
    /// Marks an existing place deleted, or reports a missing identity.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Result<Unit>>
    {
        /// <inheritdoc />
        public async Task<Result<Unit>> Handle(Command request, CancellationToken cancellationToken)
        {
            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var exists = await unit.Places.SoftDeleteAsync(request.Id, DateTimeOffset.UtcNow, cancellationToken);
            return exists ? Result<Unit>.Success(Unit.Value) : Result<Unit>.Failure("Place not found.");
        }
    }
}
