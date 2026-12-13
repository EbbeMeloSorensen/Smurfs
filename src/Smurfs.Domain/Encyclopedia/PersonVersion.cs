namespace Smurfs.Domain.Encyclopedia;

public class PersonVersion
{
    private PersonVersion()
    {
    }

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

    public Guid ArchiveId { get; private set; } = Guid.NewGuid();

    public Guid PersonId { get; private set; }

    public Person Person { get; private set; } = null!;

    public required DateTimeOffset RecordedAt { get; init; }

    public DateTimeOffset SupersededAt { get; private set; } =
        DateTimeOffset.MaxValue;

    public required DateOnly ValidFrom { get; init; }

    public DateOnly ValidTo { get; init; } = DateOnly.MaxValue;

    public string? FirstName { get; init; }

    public string? Surname { get; init; }

    public string? Nickname { get; init; }

    /// <summary>
    /// Gets the category, if supplied.
    /// </summary>
    public string? Category { get; init; }

    /// <summary>
    /// Gets the description, if supplied.
    /// </summary>
    public string? Description { get; init; }

    public Gender? Gender { get; init; }

    public string? StreetAddress { get; init; }

    public string? PostalCode { get; init; }

    public string? City { get; init; }

    public string? Country { get; init; }

    public string? PhoneNumber { get; init; }

    public string? EmailAddress { get; init; }

    public DateOnly? LatestPossibleBirthDate { get; init; }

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
