using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Supplies the profile values for a new person version.
/// </summary>
public abstract class PersonProfile
{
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

    internal PersonVersion ToVersion(Person person, DateTimeOffset recordedAt, DateOnly validFrom, DateOnly validTo)
    {
        return ToVersion(person, recordedAt, validFrom, validTo, LatestPossibleBirthDate, EarliestPossibleDeathDate);
    }

    internal PersonVersion ToVersion(Person person, DateTimeOffset recordedAt, DateOnly validFrom, DateOnly validTo,
        DateOnly? latestPossibleBirthDate, DateOnly? earliestPossibleDeathDate)
    {
        return new PersonVersion(person)
        {
            RecordedAt = recordedAt,
            ValidFrom = validFrom,
            ValidTo = validTo,
            FirstName = FirstName,
            Surname = Surname,
            Nickname = Nickname,
            Category = Category,
            Description = Description,
            Gender = Gender,
            StreetAddress = StreetAddress,
            PostalCode = PostalCode,
            City = City,
            Country = Country,
            PhoneNumber = PhoneNumber,
            EmailAddress = EmailAddress,
            LatestPossibleBirthDate = latestPossibleBirthDate,
            EarliestPossibleDeathDate = earliestPossibleDeathDate
        };
    }

    internal static bool ContainsBirthBound(DateOnly from, DateOnly to, DateOnly birth) =>
        from <= birth && (to == DateOnly.MaxValue || birth < to);

    internal static bool ContainsDeathBound(DateOnly from, DateOnly to, DateOnly death) =>
        from <= death && death <= to;

    internal static bool HasSameValues(PersonVersion left, PersonVersion right) =>
        ProfileValues(left) == ProfileValues(right);

    private static (string?, string?, string?, Gender?, string?, string?, string?, string?, string?, string?, string?, string?)
        ProfileValues(PersonVersion version) =>
        (version.FirstName, version.Surname, version.Nickname, version.Gender, version.Category, version.Description,
            version.StreetAddress, version.PostalCode, version.City, version.Country, version.PhoneNumber, version.EmailAddress);
}
