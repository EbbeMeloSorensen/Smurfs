using MediatR;
using Smurfs.Application.Core;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Creates a relationship identity and its first assertion in one commit.
/// </summary>
public static class CreatePersonRelation
{
    /// <summary>
    /// Supplies the participant IDs, description, and any known validity dates.
    /// </summary>
    public sealed class Request : IRequest<Result<CreatedRelation>>
    {
        /// <summary>
        /// Gets the subject person identifier.
        /// </summary>
        public required Guid SubjectPersonId { get; init; }

        /// <summary>
        /// Gets the object person identifier.
        /// </summary>
        public required Guid ObjectPersonId { get; init; }

        /// <summary>
        /// Gets the relationship wording from subject to object.
        /// </summary>
        public required string Description { get; init; }

        /// <summary>
        /// Gets the inclusive valid start date, or null when unknown.
        /// </summary>
        public DateOnly? ValidFrom { get; init; }

        /// <summary>
        /// Gets the exclusive valid end date, null when unknown, or the maximum date for an open end.
        /// </summary>
        public DateOnly? ValidTo { get; init; }
    }

    /// <summary>
    /// Identifies the relationship and the initial version saved by the request.
    /// </summary>
    public sealed record CreatedRelation(Guid Id, Guid ArchiveId);

    /// <summary>
    /// Validates the assertion and records it for the two active people.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Request, Result<CreatedRelation>>
    {
        /// <inheritdoc />
        public async Task<Result<CreatedRelation>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (request.SubjectPersonId == Guid.Empty || request.ObjectPersonId == Guid.Empty ||
                request.SubjectPersonId == request.ObjectPersonId)
            {
                return Result<CreatedRelation>.Failure("Supply two distinct person IDs.");
            }

            if (string.IsNullOrWhiteSpace(request.Description))
            {
                return Result<CreatedRelation>.Failure("A relationship description is required.");
            }

            if (request.ValidFrom >= request.ValidTo && request.ValidTo != DateOnly.MaxValue)
            {
                return Result<CreatedRelation>.Failure("ValidTo must be after ValidFrom.");
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            if (!await unit.People.AreActiveAsync(request.SubjectPersonId, request.ObjectPersonId, cancellationToken))
            {
                return Result<CreatedRelation>.Failure("Both participants must be active people.");
            }

            var now = DateTimeOffset.UtcNow;
            var relation = new PersonRelation { CreatedAt = now };
            var version = new PersonRelationVersion(relation)
            {
                SubjectPersonId = request.SubjectPersonId,
                ObjectPersonId = request.ObjectPersonId,
                Description = request.Description.Trim(),
                ValidFrom = request.ValidFrom,
                ValidTo = request.ValidTo,
                RecordedAt = now
            };
            await unit.People.AddRelationAsync(version, cancellationToken);
            await unit.CompleteAsync(cancellationToken);
            return Result<CreatedRelation>.Success(new CreatedRelation(relation.Id, version.ArchiveId));
        }
    }
}
