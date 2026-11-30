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
    public sealed class Command : IRequest<Result<Guid>>
    {
        /// <summary>
        /// Gets the first date on which the supplied details apply.
        /// </summary>
        public required DateOnly ValidFrom { get; init; }

        /// <summary>
        /// Gets the end date for the details, or the maximum date for an open-ended version.
        /// </summary>
        public DateOnly ValidTo { get; init; } = DateOnly.MaxValue;

        /// <summary>
        /// Gets the first name, if supplied.
        /// </summary>
        public string? FirstName { get; init; }

        /// <summary>
        /// Gets the surname, if supplied.
        /// </summary>
        public string? Surname { get; init; }

        /// <summary>
        /// Gets the nickname, if supplied.
        /// </summary>
        public string? Nickname { get; init; }

        /// <summary>
        /// Gets the category, if supplied.
        /// </summary>
        public string? Category { get; init; }

        /// <summary>
        /// Gets the description, if supplied.
        /// </summary>
        public string? Description { get; init; }

        /// <summary>
        /// Gets the gender, if supplied.
        /// </summary>
        public Gender? Gender { get; init; }

        /// <summary>
        /// Gets the street address, if supplied.
        /// </summary>
        public string? StreetAddress { get; init; }

        /// <summary>
        /// Gets the postal code, if supplied.
        /// </summary>
        public string? PostalCode { get; init; }

        /// <summary>
        /// Gets the city, if supplied.
        /// </summary>
        public string? City { get; init; }

        /// <summary>
        /// Gets the country, if supplied.
        /// </summary>
        public string? Country { get; init; }

        /// <summary>
        /// Gets the phone number, if supplied.
        /// </summary>
        public string? PhoneNumber { get; init; }

        /// <summary>
        /// Gets the email address, if supplied.
        /// </summary>
        public string? EmailAddress { get; init; }

        /// <summary>
        /// Gets the latest possible birth date, if supplied.
        /// </summary>
        public DateOnly? LatestPossibleBirthDate { get; init; }

        /// <summary>
        /// Gets the earliest possible death date, if supplied.
        /// </summary>
        public DateOnly? EarliestPossibleDeathDate { get; init; }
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
            if (request.ValidTo < request.ValidFrom)
            {
                return Result<Guid>.Failure("ValidTo must be on or after ValidFrom.");
            }

            var now = DateTimeOffset.UtcNow;
            var person = new Person { CreatedAt = now };
            var version = new PersonVersion(person)
            {
                RecordedAt = now,
                ValidFrom = request.ValidFrom,
                ValidTo = request.ValidTo,
                FirstName = request.FirstName,
                Surname = request.Surname,
                Nickname = request.Nickname,
                Category = request.Category,
                Description = request.Description,
                Gender = request.Gender,
                StreetAddress = request.StreetAddress,
                PostalCode = request.PostalCode,
                City = request.City,
                Country = request.Country,
                PhoneNumber = request.PhoneNumber,
                EmailAddress = request.EmailAddress,
                LatestPossibleBirthDate = request.LatestPossibleBirthDate,
                EarliestPossibleDeathDate = request.EarliestPossibleDeathDate
            };

            await using var unitOfWork = unitOfWorkFactory.CreateUnitOfWork();
            await unitOfWork.People.AddAsync(version, cancellationToken);
            await unitOfWork.CompleteAsync(cancellationToken);
            return Result<Guid>.Success(person.Id);
        }
    }
}
