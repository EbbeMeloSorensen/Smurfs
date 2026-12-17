namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records a person's profile over a valid-time interval and a recording-time interval.
/// </summary>
public class PersonVersion
{
    private PersonVersion()
    {
    }

    /// <summary>
    /// Creates a profile version with a new archive ID for the supplied person.
    /// </summary>
    public PersonVersion(Person person)
    {
        ArgumentNullException.ThrowIfNull(person);

        Person = person;
        PersonId = person.Id;
    }

    /// <summary>
    /// Restores a profile version with its original archive ID and recording end.
    /// </summary>
    public PersonVersion(Person person, Guid archiveId, DateTimeOffset supersededAt) : this(person)
    {
        ArchiveId = archiveId;
        SupersededAt = supersededAt;
    }

    /// <summary>
    /// Gets the unique identifier of this recorded version.
    /// </summary>
    public Guid ArchiveId { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the stable identifier of the person described by this version.
    /// </summary>
    public Guid PersonId { get; private set; }

    /// <summary>
    /// Gets the person identity associated with this version.
    /// </summary>
    public Person Person { get; private set; } = null!;

    /// <summary>
    /// Gets the inclusive recording instant from which this version was known.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the exclusive recording end, with the maximum timestamp denoting a current version.
    /// </summary>
    public DateTimeOffset SupersededAt { get; private set; } =
        DateTimeOffset.MaxValue;

    /// <summary>
    /// Gets the first calendar date on which the profile applies.
    /// </summary>
    public required DateOnly ValidFrom { get; init; }

    /// <summary>
    /// Gets the exclusive valid end date, with the maximum date denoting an open interval.
    /// </summary>
    public DateOnly ValidTo { get; init; } = DateOnly.MaxValue;

    /// <summary>
    /// Gets the given name recorded for this interval, if known.
    /// </summary>
    public string? FirstName { get; init; }

    /// <summary>
    /// Gets the family name recorded for this interval, if known.
    /// </summary>
    public string? Surname { get; init; }

    /// <summary>
    /// Gets the informal name recorded for this interval, if supplied.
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
    /// Gets the gender recorded for this interval, or null when unknown.
    /// </summary>
    public Gender? Gender { get; init; }

    /// <summary>
    /// Gets the street address recorded for this interval, if known.
    /// </summary>
    public string? StreetAddress { get; init; }

    /// <summary>
    /// Gets the postal code associated with the recorded address, if known.
    /// </summary>
    public string? PostalCode { get; init; }

    /// <summary>
    /// Gets the city associated with the recorded address, if known.
    /// </summary>
    public string? City { get; init; }

    /// <summary>
    /// Gets the country associated with the recorded address, if known.
    /// </summary>
    public string? Country { get; init; }

    /// <summary>
    /// Gets the telephone contact recorded for this interval, if supplied.
    /// </summary>
    public string? PhoneNumber { get; init; }

    /// <summary>
    /// Gets the email contact recorded for this interval, if supplied.
    /// </summary>
    public string? EmailAddress { get; init; }

    /// <summary>
    /// Gets the latest date by which the person could have been born, or null when the bound is unknown.
    /// </summary>
    public DateOnly? LatestPossibleBirthDate { get; init; }

    /// <summary>
    /// Gets the earliest date on which the person could have died, or null when the bound is unknown.
    /// </summary>
    public DateOnly? EarliestPossibleDeathDate { get; init; }

    /// <summary>
    /// Copies these profile values to a freshly recorded interval for the same person.
    /// </summary>
    public PersonVersion CopyForInterval(DateTimeOffset recordedAt, DateOnly validFrom, DateOnly validTo)
    {
        return CopyForInterval(recordedAt, validFrom, validTo, LatestPossibleBirthDate, EarliestPossibleDeathDate);
    }

    /// <summary>
    /// Copies these profile values to a fresh interval with the supplied lifespan bounds.
    /// </summary>
    public PersonVersion CopyForInterval(DateTimeOffset recordedAt, DateOnly validFrom, DateOnly validTo,
        DateOnly? latestPossibleBirthDate, DateOnly? earliestPossibleDeathDate)
    {
        return new PersonVersion(Person)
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
}
