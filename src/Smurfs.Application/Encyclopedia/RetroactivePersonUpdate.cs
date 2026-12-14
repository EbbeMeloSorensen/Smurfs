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

        /// <summary>
        /// Gets the archive ID of the version whose entire old interval is replaced.
        /// </summary>
        public Guid? SourceArchiveId { get; init; }

        /// <summary>
        /// Gets the current archive IDs shown in the caller's preview.
        /// </summary>
        public Guid[]? ExpectedArchiveIds { get; init; }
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

            var expected = current.Select(version => version.ArchiveId).ToArray();
            if ((profile.ExpectedArchiveIds is { } reviewed && !expected.ToHashSet().SetEquals(reviewed)) ||
                (profile.SourceArchiveId is { } source && !expected.Contains(source)))
            {
                return new Outcome(Error: "The profile timeline has changed. Reload it and retry.", Conflict: true);
            }

            if (profile.SourceArchiveId is null && !current.Any(version => version.ValidFrom < version.ValidTo &&
                version.ValidFrom <= profile.ValidTo && profile.ValidFrom <= version.ValidTo))
            {
                return new Outcome(Error: "The correction must overlap or touch the existing timeline.");
            }

            var boundsChanged = current.Any(version => version.LatestPossibleBirthDate != profile.LatestPossibleBirthDate ||
                version.EarliestPossibleDeathDate != profile.EarliestPossibleDeathDate);
            var planned = new List<(PersonVersion Version, DateOnly From, DateOnly To)>();
            var superseded = new List<Guid>();
            foreach (var version in current)
            {
                if (version.ArchiveId == profile.SourceArchiveId)
                {
                    superseded.Add(version.ArchiveId);
                    continue;
                }

                var overlaps = version.ValidFrom < profile.ValidTo && profile.ValidFrom < version.ValidTo;
                if (overlaps || boundsChanged)
                {
                    superseded.Add(version.ArchiveId);
                }

                if (!overlaps)
                {
                    planned.Add((version, version.ValidFrom, version.ValidTo));
                    continue;
                }

                if (version.ValidFrom < profile.ValidFrom)
                {
                    planned.Add((version, version.ValidFrom, profile.ValidFrom));
                }

                if (profile.ValidTo < version.ValidTo)
                {
                    planned.Add((version, profile.ValidTo, version.ValidTo));
                }
            }

            var intervals = planned.Select(item => (item.From, item.To))
                .Append((From: profile.ValidFrom, To: profile.ValidTo)).OrderBy(item => item.From).ToArray();
            var first = intervals[0];
            var last = intervals[^1];
            var lifespanEnd = intervals[0].To;
            foreach (var interval in intervals.Skip(1))
            {
                if ((profile.SourceArchiveId is not null || profile.ExpectedArchiveIds is not null) && interval.From > lifespanEnd)
                {
                    return new Outcome(Error: $"The correction leaves a gap from {lifespanEnd:yyyy-MM-dd} to {interval.From:yyyy-MM-dd}.");
                }

                if (interval.To > lifespanEnd)
                {
                    lifespanEnd = interval.To;
                }
            }
            if (profile.LatestPossibleBirthDate is { } birth &&
                (birth < first.From || (first.To != DateOnly.MaxValue && birth >= first.To)))
            {
                return new Outcome(Error: "LatestPossibleBirthDate must be within the first resulting version's valid interval.");
            }

            if (profile.EarliestPossibleDeathDate is { } death && (death < last.From || death > last.To))
            {
                return new Outcome(Error: "EarliestPossibleDeathDate must be within the last resulting version's valid interval.");
            }

            var recordedAt = DateTimeOffset.UtcNow;
            // PostgreSQL stores timestamps at microsecond precision.
            var nextRecording = current.Max(version => version.RecordedAt).AddTicks(TimeSpan.TicksPerMicrosecond);
            if (recordedAt < nextRecording)
            {
                recordedAt = nextRecording;
            }

            var correction = profile.ToVersion(current[0].Person, recordedAt, profile.ValidFrom, profile.ValidTo);
            if ((profile.SourceArchiveId is not null || profile.ExpectedArchiveIds is not null) &&
                planned.Any(item => (item.To == correction.ValidFrom || item.From == correction.ValidTo) &&
                    ProfileValues(item.Version) == ProfileValues(correction)))
            {
                return new Outcome(Error: "This version would be adjacent to an identical profile.");
            }

            var replacements = superseded.ToHashSet();
            var additions = planned.Where(item => replacements.Contains(item.Version.ArchiveId))
                .Select(item => item.Version.CopyForInterval(recordedAt, item.From, item.To,
                    profile.LatestPossibleBirthDate, profile.EarliestPossibleDeathDate))
                .Prepend(correction).ToArray();
            return await unit.People.CorrectTimelineAsync(request.Id, expected, superseded, additions, recordedAt,
                cancellationToken)
                ? new Outcome(correction.ArchiveId)
                : new Outcome(Error: "The profile timeline has changed. Reload it and retry.", Conflict: true);
        }

        private static (string?, string?, string?, Gender?, string?, string?, string?, string?, string?, string?, string?, string?)
            ProfileValues(PersonVersion version) =>
            (version.FirstName, version.Surname, version.Nickname, version.Gender, version.Category, version.Description,
                version.StreetAddress, version.PostalCode, version.City, version.Country, version.PhoneNumber, version.EmailAddress);
    }
}
