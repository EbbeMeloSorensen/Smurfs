using MediatR;
using Smurfs.Persistence;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Clears all persisted Encyclopedia data.
/// </summary>
public static class ClearEncyclopedia
{
    /// <summary>
    /// Requests permanent removal of people, relationships, their versions, and import references.
    /// </summary>
    public sealed record Command : IRequest<EncyclopediaClearResult>;

    /// <summary>
    /// Clears Encyclopedia in an independent persistence session.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, EncyclopediaClearResult>
    {
        /// <inheritdoc />
        public async Task<EncyclopediaClearResult> Handle(Command request, CancellationToken cancellationToken)
        {
            await using var unitOfWork = unitOfWorkFactory.CreateUnitOfWork();
            return await unitOfWork.People.ClearAsync(cancellationToken);
        }
    }
}
