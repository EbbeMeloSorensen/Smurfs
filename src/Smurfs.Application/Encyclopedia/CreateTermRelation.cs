using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Application.Core;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Creates a relationship identity and its first assertion in one commit.
/// </summary>
public static class CreateTermRelation
{
    /// <summary>
    /// Supplies the participant IDs and directed relationship description.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class TermRelationRequest : IRequest<Result<CreatedTermRelation>>
    {
        /// <summary>
        /// Gets the subject term identifier.
        /// </summary>
        public required Guid SubjectTermId { get; init; }

        /// <summary>
        /// Gets the object term identifier.
        /// </summary>
        public required Guid ObjectTermId { get; init; }

        /// <summary>
        /// Gets the relationship wording from subject to object.
        /// </summary>
        public required string Description { get; init; }
    }

    /// <summary>
    /// Identifies the relationship and the initial version saved by the request.
    /// </summary>
    public sealed record CreatedTermRelation(Guid Id, Guid ArchiveId);

    /// <summary>
    /// Validates the assertion and records it for the two active terms.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<TermRelationRequest, Result<CreatedTermRelation>>
    {
        /// <inheritdoc />
        public async Task<Result<CreatedTermRelation>> Handle(TermRelationRequest request, CancellationToken cancellationToken)
        {
            if (request.SubjectTermId == Guid.Empty || request.ObjectTermId == Guid.Empty ||
                request.SubjectTermId == request.ObjectTermId)
            {
                return Result<CreatedTermRelation>.Failure("Supply two distinct term IDs.");
            }

            if (string.IsNullOrWhiteSpace(request.Description))
            {
                return Result<CreatedTermRelation>.Failure("A relationship description is required.");
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var now = DateTimeOffset.UtcNow;
            var relation = new TermRelation { CreatedAt = now };
            var version = new TermRelationVersion(relation)
            {
                SubjectTermId = request.SubjectTermId,
                ObjectTermId = request.ObjectTermId,
                Description = request.Description.Trim(),
                RecordedAt = now
            };
            if (!await unit.Terms.TryCreateRelationAsync(version, cancellationToken))
            {
                return Result<CreatedTermRelation>.Failure("Both participants must be active terms.");
            }

            return Result<CreatedTermRelation>.Success(new CreatedTermRelation(relation.Id, version.ArchiveId));
        }
    }
}
