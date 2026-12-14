using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Application.Core;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Creates an Encyclopedia person and records the initial version.
/// </summary>
public static class CreatePerson
{
    /// <summary>
    /// Supplies initial person details and returns the identifier after commit.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class Command : PersonProfile, IRequest<Result<Guid>>
    {
        /// <summary>
        /// Gets the first date on which the supplied details apply, or null to use today's UTC date.
        /// </summary>
        public DateOnly? ValidFrom { get; init; }

        /// <summary>
        /// Gets the end date for the details, or the maximum date for an open-ended version.
        /// </summary>
        public DateOnly ValidTo { get; init; } = DateOnly.MaxValue;
    }

    /// <summary>
    /// Writes the identity and version through the same persistence session.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Result<Guid>>
    {
        /// <summary>
        /// Validates the date range and commits the new person and version together.
        /// </summary>
        public async Task<Result<Guid>> Handle(Command request, CancellationToken cancellationToken)
        {
            var now = DateTimeOffset.UtcNow;
            var validFrom = request.ValidFrom ?? DateOnly.FromDateTime(now.UtcDateTime);
            if (request.ValidTo < validFrom)
            {
                return Result<Guid>.Failure("ValidTo must be on or after ValidFrom.");
            }

            if (request.LatestPossibleBirthDate is { } birth &&
                !PersonProfile.ContainsBirthBound(validFrom, request.ValidTo, birth))
            {
                return Result<Guid>.Failure("LatestPossibleBirthDate must be within the initial version's valid interval.");
            }

            if (request.EarliestPossibleDeathDate is { } death && !PersonProfile.ContainsDeathBound(validFrom, request.ValidTo, death))
            {
                return Result<Guid>.Failure("EarliestPossibleDeathDate must be within the initial version's valid interval.");
            }

            var person = new Person { CreatedAt = now };
            var version = request.ToVersion(person, now, validFrom, request.ValidTo);

            await using var unitOfWork = unitOfWorkFactory.CreateUnitOfWork();
            await unitOfWork.People.AddAsync(version, cancellationToken);
            await unitOfWork.CompleteAsync(cancellationToken);
            return Result<Guid>.Success(person.Id);
        }
    }
}
