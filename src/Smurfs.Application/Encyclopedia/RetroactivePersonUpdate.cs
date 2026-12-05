using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Replaces a profile interval and records corrections to person-wide lifespan bounds.
/// </summary>
public static class RetroactivePersonUpdate
{
    /// <summary>
    /// Supplies a complete corrected profile and its validity interval.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class CorrectionRequest : PersonProfile
    {
        /// <summary>
        /// Gets the inclusive start of the correction.
        /// </summary>
        public required DateOnly ValidFrom { get; init; }

        /// <summary>
        /// Gets the exclusive end of the correction, or the open-end sentinel.
        /// </summary>
        public required DateOnly ValidTo { get; init; }
    }

    /// <summary>
    /// Requests an interval correction for an existing person.
    /// </summary>
    public sealed record Command(Guid Id, CorrectionRequest Profile) : IRequest<Outcome>;

    /// <summary>
    /// Identifies the new version or explains why the correction was rejected.
    /// </summary>
    public sealed record Outcome(Guid? ArchiveId = null, string? Error = null,
        bool MissingPerson = false, bool Conflict = false);

    /// <summary>
    /// Plans and validates the corrected timeline before committing it.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Outcome>
    {
        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            var profile = request.Profile;
            if (profile.ValidFrom >= profile.ValidTo)
            {
                return new Outcome(Error: "ValidFrom must be earlier than ValidTo.");
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var current = await unit.People.ListCurrentVersionsAsync(request.Id, cancellationToken);
            if (current.Count == 0)
            {
                return await unit.People.IsActiveAsync(request.Id, cancellationToken)
                    ? new Outcome(Error: "The person has no non-superseded version.")
                    : new Outcome(MissingPerson: true);
            }

            if (!current.Any(version => version.ValidFrom < version.ValidTo &&
                version.ValidFrom <= profile.ValidTo && profile.ValidFrom <= version.ValidTo))
            {
                return new Outcome(Error: "The correction must overlap or touch the existing timeline.");
            }

            var firstDate = current.Min(version => version.ValidFrom);
            var lastDate = current.Max(version => version.ValidTo);
            var lifespanStart = profile.ValidFrom < firstDate ? profile.ValidFrom : firstDate;
            var lifespanEnd = profile.ValidTo > lastDate ? profile.ValidTo : lastDate;
            if (profile.LatestPossibleBirthDate is { } birth &&
                (birth < lifespanStart || (lifespanEnd != DateOnly.MaxValue && birth >= lifespanEnd)))
            {
                return new Outcome(Error: "LatestPossibleBirthDate must be within the resulting possible lifespan.");
            }

            if (profile.EarliestPossibleDeathDate is { } death && (death < lifespanStart || death > lifespanEnd))
            {
                return new Outcome(Error: "EarliestPossibleDeathDate must be within the resulting possible lifespan.");
            }

            var recordedAt = DateTimeOffset.UtcNow;
            // PostgreSQL stores timestamps at microsecond precision.
            var nextRecording = current.Max(version => version.RecordedAt).AddTicks(TimeSpan.TicksPerMicrosecond);
            if (recordedAt < nextRecording)
            {
                recordedAt = nextRecording;
            }

            var correction = profile.ToVersion(current[0].Person, recordedAt, profile.ValidFrom, profile.ValidTo);
            var boundsChanged = current.Any(version => version.LatestPossibleBirthDate != profile.LatestPossibleBirthDate ||
                version.EarliestPossibleDeathDate != profile.EarliestPossibleDeathDate);
            var superseded = new List<Guid>();
            var additions = new List<PersonVersion> { correction };
            foreach (var version in current)
            {
                var overlaps = version.ValidFrom < profile.ValidTo && profile.ValidFrom < version.ValidTo;
                if (!overlaps && !boundsChanged)
                {
                    continue;
                }

                superseded.Add(version.ArchiveId);
                if (!overlaps)
                {
                    additions.Add(Copy(version, version.ValidFrom, version.ValidTo));
                    continue;
                }

                if (version.ValidFrom < profile.ValidFrom)
                {
                    additions.Add(Copy(version, version.ValidFrom, profile.ValidFrom));
                }

                if (profile.ValidTo < version.ValidTo)
                {
                    additions.Add(Copy(version, profile.ValidTo, version.ValidTo));
                }
            }

            var expected = current.Select(version => version.ArchiveId).ToArray();
            return await unit.People.CorrectTimelineAsync(request.Id, expected, superseded, additions, recordedAt,
                cancellationToken)
                ? new Outcome(correction.ArchiveId)
                : new Outcome(Error: "The profile timeline has changed. Reload it and retry.", Conflict: true);

            PersonVersion Copy(PersonVersion version, DateOnly from, DateOnly to) =>
                version.CopyForInterval(recordedAt, from, to, profile.LatestPossibleBirthDate,
                    profile.EarliestPossibleDeathDate);
        }
    }
}
