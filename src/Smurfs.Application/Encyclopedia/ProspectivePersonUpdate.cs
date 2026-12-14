using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Records a replacement profile in the latest recorded validity interval.
/// </summary>
public static class ProspectivePersonUpdate
{
    /// <summary>
    /// Supplies a complete profile and identifies its source version.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class ProfileRequest : PersonProfile
    {
        /// <summary>
        /// Gets the date on which the replacement takes effect.
        /// </summary>
        public required DateOnly ValidFrom { get; init; }

        /// <summary>
        /// Gets the expected archive ID of the latest non-superseded version.
        /// </summary>
        public required Guid ExpectedArchiveId { get; init; }
    }

    /// <summary>
    /// Identifies the person and its newly recorded version.
    /// </summary>
    public sealed record CreatedVersion(Guid Id, Guid ArchiveId);

    /// <summary>
    /// Requests a prospective replacement for one person.
    /// </summary>
    public sealed record Command(Guid Id, ProfileRequest Profile) : IRequest<Outcome>;

    /// <summary>
    /// Reports the saved version or why no write occurred.
    /// </summary>
    public sealed record Outcome(CreatedVersion? Version = null, string? Error = null,
        bool MissingPerson = false, bool Conflict = false);

    /// <summary>
    /// Validates and records a prospective update without changing the prior snapshot.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Outcome>
    {
        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            var profile = request.Profile;
            if (profile.ExpectedArchiveId == Guid.Empty)
            {
                return new Outcome(Error: "Supply a nonempty expectedArchiveId.");
            }

            if (profile.ValidFrom > DateOnly.FromDateTime(DateTime.UtcNow))
            {
                return new Outcome(Error: "ValidFrom must be on or before today's UTC date.");
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var current = await unit.People.FindLatestVersionAsync(request.Id, cancellationToken);
            if (current is null)
            {
                return await unit.People.IsActiveAsync(request.Id, cancellationToken)
                    ? new Outcome(Error: "The person has no non-superseded version.")
                    : new Outcome(MissingPerson: true);
            }

            if (current.ArchiveId != profile.ExpectedArchiveId)
            {
                return new Outcome(Error: "The profile version has changed. Reload it and retry.", Conflict: true);
            }

            if (profile.ValidFrom <= current.ValidFrom)
            {
                return new Outcome(Error: "ValidFrom must be later than the latest version's ValidFrom.");
            }

            if (profile.ValidFrom >= current.ValidTo)
            {
                return new Outcome(Error: "ValidFrom must be before the latest version's ValidTo.");
            }

            if ((profile.LatestPossibleBirthDate is { } birth && birth != current.LatestPossibleBirthDate) ||
                (profile.EarliestPossibleDeathDate is { } death && death != current.EarliestPossibleDeathDate))
            {
                return new Outcome(Error: "Use a retroactive update to change the person's lifespan bounds.");
            }

            if (current.LatestPossibleBirthDate is { } latestBirth && profile.ValidFrom <= latestBirth)
            {
                return new Outcome(Error: "ValidFrom must be after LatestPossibleBirthDate.");
            }

            if (current.EarliestPossibleDeathDate is { } earliestDeath && profile.ValidFrom > earliestDeath)
            {
                return new Outcome(Error: "ValidFrom must be on or before EarliestPossibleDeathDate.");
            }

            var now = DateTimeOffset.UtcNow;
            var replacement = profile.ToVersion(current.Person, now, profile.ValidFrom, current.ValidTo,
                current.LatestPossibleBirthDate, current.EarliestPossibleDeathDate);
            if (PersonProfile.HasSameValues(current, replacement))
            {
                return new Outcome(Error: "Change at least one profile field before recording a new version.");
            }

            var prefix = current.CopyForInterval(now, current.ValidFrom, profile.ValidFrom);
            if (!await unit.People.ReplaceVersionAsync(current.ArchiveId, replacement, prefix, cancellationToken))
            {
                return new Outcome(Error: "The profile version has changed. Reload it and retry.", Conflict: true);
            }

            return new Outcome(new CreatedVersion(request.Id, replacement.ArchiveId));
        }
    }
}
