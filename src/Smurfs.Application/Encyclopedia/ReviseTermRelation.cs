using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Records a new description for an existing term relation.
/// </summary>
public static class ReviseTermRelation
{
    /// <summary>
    /// Supplies a replacement assertion for the expected current archive ID.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record TermRelationRevision(Guid ExpectedArchiveId, string Description);

    /// <summary>
    /// Identifies the relation to revise.
    /// </summary>
    public sealed record Command(Guid Id, TermRelationRevision Revision) : IRequest<Outcome>;

    /// <summary>
    /// Reports the new assertion or the reason the revision could not be saved.
    /// </summary>
    public sealed record Outcome(CreateTermRelation.CreatedTermRelation? Relation = null, string? Error = null,
        bool Missing = false, bool Conflict = false);

    /// <summary>
    /// Validates and atomically records a revision.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Outcome>
    {
        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            var revision = request.Revision;
            if (revision.ExpectedArchiveId == Guid.Empty || string.IsNullOrWhiteSpace(revision.Description))
            {
                return new(Error: "Supply an expected archive ID and a relationship description.");
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var current = await unit.Terms.FindCurrentRelationAsync(request.Id, cancellationToken);
            if (current is null)
            {
                return new(Missing: true);
            }

            if (current.ArchiveId != revision.ExpectedArchiveId)
            {
                return new(Error: "The relationship has changed. Reload it and retry.", Conflict: true);
            }

            if (!await unit.Terms.IsActiveAsync(current.SubjectTermId, cancellationToken) ||
                !await unit.Terms.IsActiveAsync(current.ObjectTermId, cancellationToken))
            {
                return new(Error: "Both participants must be active terms.");
            }

            var now = DateTimeOffset.UtcNow;
            var next = current.RecordedAt.AddTicks(TimeSpan.TicksPerMicrosecond);
            var revised = new TermRelationVersion(current.Relation)
            {
                SubjectTermId = current.SubjectTermId,
                ObjectTermId = current.ObjectTermId,
                Description = revision.Description.Trim(),
                RecordedAt = now < next ? next : now
            };
            return await unit.Terms.ReplaceRelationAsync(current.ArchiveId, revised, cancellationToken)
                ? new(new CreateTermRelation.CreatedTermRelation(request.Id, revised.ArchiveId))
                : new(Error: "The relationship has changed. Reload it and retry.", Conflict: true);
        }
    }
}
