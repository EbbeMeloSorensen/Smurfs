using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Contains a person's identity and any profile applicable on the requested date.
/// </summary>
public sealed class PersonDto
{
    /// <summary>
    /// Gets the person identifier.
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>
    /// Gets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the selected version identifier, if a profile applies.
    /// </summary>
    public Guid? ArchiveId { get; init; }

    /// <summary>
    /// Gets the selected profile's UTC recording timestamp, if applicable.
    /// </summary>
    public DateTimeOffset? RecordedAt { get; init; }

    /// <summary>
    /// Gets the selected profile's validity start date, if applicable.
    /// </summary>
    public DateOnly? ValidFrom { get; init; }

    /// <summary>
    /// Gets the selected profile's validity end date, if applicable.
    /// </summary>
    public DateOnly? ValidTo { get; init; }

    /// <summary>
    /// Gets the first name.
    /// </summary>
    public string? FirstName { get; init; }

    /// <summary>
    /// Gets the surname.
    /// </summary>
    public string? Surname { get; init; }

    /// <summary>
    /// Gets the nickname.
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
    /// Gets the gender.
    /// </summary>
    public Gender? Gender { get; init; }

    /// <summary>
    /// Gets the street address.
    /// </summary>
    public string? StreetAddress { get; init; }

    /// <summary>
    /// Gets the postal code.
    /// </summary>
    public string? PostalCode { get; init; }

    /// <summary>
    /// Gets the city.
    /// </summary>
    public string? City { get; init; }

    /// <summary>
    /// Gets the country.
    /// </summary>
    public string? Country { get; init; }

    /// <summary>
    /// Gets the phone number.
    /// </summary>
    public string? PhoneNumber { get; init; }

    /// <summary>
    /// Gets the email address.
    /// </summary>
    public string? EmailAddress { get; init; }

    /// <summary>
    /// Gets the latest possible birth date.
    /// </summary>
    public DateOnly? LatestPossibleBirthDate { get; init; }

    /// <summary>
    /// Gets the earliest possible death date.
    /// </summary>
    public DateOnly? EarliestPossibleDeathDate { get; init; }
}
