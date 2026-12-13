using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Re-records the description and validity of an existing relation.
/// </summary>
public static class RevisePersonRelation
{
    /// <summary>
    /// Supplies a replacement assertion for the expected current archive ID.
    /// </summary>
    public sealed record Revision(Guid ExpectedArchiveId, string Description, DateOnly? ValidFrom, DateOnly? ValidTo);

    /// <summary>
    /// Identifies the relation to revise.
    /// </summary>
    public sealed record Command(Guid Id, Revision Profile) : IRequest<Outcome>;

    /// <summary>
    /// Reports the new assertion or the reason the revision could not be saved.
    /// </summary>
    public sealed record Outcome(CreatePersonRelation.CreatedRelation? Relation = null, string? Error = null,
        bool Missing = false, bool Conflict = false);

    /// <summary>
    /// Validates and atomically records a revision.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Outcome>
    {
        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            var profile = request.Profile;
            if (profile.ExpectedArchiveId == Guid.Empty || string.IsNullOrWhiteSpace(profile.Description))
            {
                return new(Error: "Supply an expected archive ID and a relationship description.");
            }

            if (profile.ValidFrom >= profile.ValidTo)
            {
                return new(Error: "ValidTo must be after ValidFrom.");
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var current = await unit.People.FindCurrentRelationAsync(request.Id, cancellationToken);
            if (current is null)
            {
                return new(Missing: true);
            }

            if (current.ArchiveId != profile.ExpectedArchiveId)
            {
                return new(Error: "The relationship has changed. Reload it and retry.", Conflict: true);
            }

            if (!await unit.People.AreActiveAsync(current.SubjectPersonId, current.ObjectPersonId, cancellationToken))
            {
                return new(Error: "Both participants must be active people.");
            }

            var now = DateTimeOffset.UtcNow;
            var next = current.RecordedAt.AddTicks(TimeSpan.TicksPerMicrosecond);
            var revised = new PersonRelationVersion(current.Relation)
            {
                SubjectPersonId = current.SubjectPersonId,
                ObjectPersonId = current.ObjectPersonId,
                Description = profile.Description.Trim(),
                ValidFrom = profile.ValidFrom,
                ValidTo = profile.ValidTo,
                RecordedAt = now < next ? next : now
            };
            return await unit.People.ReplaceRelationAsync(current.ArchiveId, revised, cancellationToken)
                ? new(new CreatePersonRelation.CreatedRelation(request.Id, revised.ArchiveId))
                : new(Error: "The relationship has changed. Reload it and retry.", Conflict: true);
        }
    }
}
