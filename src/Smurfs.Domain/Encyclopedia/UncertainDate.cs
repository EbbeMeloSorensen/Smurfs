namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Describes a calendar date with inclusive possible bounds. Use null for a wholly unknown date.
/// </summary>
/// <remarks>
/// Equality compares the supplied precision, estimate and bounds. Chronological comparisons
/// use only possible bounds and never infer a tolerance from an estimate.
/// </remarks>
public sealed record UncertainDate
{
    /// <summary>
    /// Gets the supplied precision, or the precision of the nominal estimate.
    /// </summary>
    public DatePrecision Precision { get; }

    /// <summary>
    /// Gets the first possible day, or null when the lower bound is unknown.
    /// </summary>
    public DateOnly? EarliestDate { get; }

    /// <summary>
    /// Gets the last possible day, or null when the upper bound is unknown.
    /// </summary>
    public DateOnly? LatestDate { get; }

    /// <summary>
    /// Gets the original year, month or day for an approximate date only.
    /// </summary>
    public UncertainDate? NominalDate { get; }

    /// <summary>
    /// Gets whether the date expresses an estimate.
    /// </summary>
    public bool IsApproximate => NominalDate != null;

    /// <summary>
    /// Gets the year only when both possible bounds establish the same year.
    /// </summary>
    public int? ConfirmedYear => EarliestDate?.Year == LatestDate?.Year ? EarliestDate?.Year : null;

    /// <summary>
    /// Gets the estimated year without assigning an unstated month or day.
    /// </summary>
    public int? NominalYear => NominalDate?.EarliestDate?.Year;

    /// <summary>
    /// Gets the estimated month when the nominal precision includes it.
    /// </summary>
    public int? NominalMonth => Precision is DatePrecision.Month or DatePrecision.Day ? NominalDate?.EarliestDate?.Month : null;

    /// <summary>
    /// Gets the estimated day of the month only for a nominal day.
    /// </summary>
    public int? NominalDay => Precision == DatePrecision.Day ? NominalDate?.EarliestDate?.Day : null;

    private UncertainDate(DatePrecision precision, DateOnly? earliest, DateOnly? latest, UncertainDate? nominal = null)
    {
        if (earliest > latest)
        {
            throw new ArgumentException("The upper bound must be on or after the lower bound.", nameof(latest));
        }

        Precision = precision;
        EarliestDate = earliest;
        LatestDate = latest;
        NominalDate = nominal;
    }

    /// <summary>
    /// Creates a year with no asserted month or day.
    /// </summary>
    public static UncertainDate FromYear(int year) =>
        new(DatePrecision.Year, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));

    /// <summary>
    /// Creates a calendar month including its last valid day.
    /// </summary>
    public static UncertainDate FromMonth(int year, int month) =>
        new(DatePrecision.Month, new DateOnly(year, month, 1), new DateOnly(year, month, DateTime.DaysInMonth(year, month)));

    /// <summary>
    /// Creates a single known day.
    /// </summary>
    public static UncertainDate FromDate(DateOnly date) => new(DatePrecision.Day, date, date);

    /// <summary>
    /// Creates an explicit interval including both endpoints.
    /// </summary>
    public static UncertainDate Between(DateOnly earliest, DateOnly latest) => new(DatePrecision.Range, earliest, latest);

    /// <summary>
    /// Includes the given day and every later day.
    /// </summary>
    public static UncertainDate OnOrAfter(DateOnly date) => new(DatePrecision.Range, date, null);

    /// <summary>
    /// Includes the given day and every earlier day.
    /// </summary>
    public static UncertainDate OnOrBefore(DateOnly date) => new(DatePrecision.Range, null, date);

    /// <summary>
    /// Excludes the boundary day. The minimum representable day has no predecessor.
    /// </summary>
    public static UncertainDate Before(DateOnly date) => OnOrBefore(date.AddDays(-1));

    /// <summary>
    /// Excludes the boundary day. The maximum representable day has no successor.
    /// </summary>
    public static UncertainDate After(DateOnly date) => OnOrAfter(date.AddDays(1));

    /// <summary>
    /// Preserves a nominal year, month or day. Any supplied bounds must encompass that full calendar period.
    /// </summary>
    public static UncertainDate Approximate(UncertainDate nominal, DateOnly? earliest = null, DateOnly? latest = null)
    {
        ArgumentNullException.ThrowIfNull(nominal);
        if (nominal.IsApproximate || nominal.Precision == DatePrecision.Range)
        {
            throw new ArgumentException("Supply a single year, month or day as the estimate.", nameof(nominal));
        }

        if (earliest > nominal.EarliestDate || latest < nominal.LatestDate)
        {
            throw new ArgumentException("The possible dates must include the nominal period.");
        }

        return new(nominal.Precision, earliest, latest, nominal);
    }

    /// <summary>
    /// Reconstructs stored bounds and optional nominal calendar components through the validated factories.
    /// </summary>
    public static UncertainDate FromParts(DatePrecision precision, DateOnly? earliest, DateOnly? latest,
        int? nominalYear, int? nominalMonth, int? nominalDay)
    {
        if (nominalYear != null || nominalMonth != null || nominalDay != null)
        {
            var nominal = (precision, nominalYear, nominalMonth, nominalDay) switch
            {
                (DatePrecision.Year, int year, null, null) => FromYear(year),
                (DatePrecision.Month, int year, int month, null) => FromMonth(year, month),
                (DatePrecision.Day, int year, int month, int day) => FromDate(new DateOnly(year, month, day)),
                _ => throw new ArgumentException("Nominal components must match the stated precision.")
            };
            return Approximate(nominal, earliest, latest);
        }

        var value = (precision, earliest, latest) switch
        {
            (DatePrecision.Year, DateOnly start, _) => FromYear(start.Year),
            (DatePrecision.Month, DateOnly start, _) => FromMonth(start.Year, start.Month),
            (DatePrecision.Day, DateOnly start, _) => FromDate(start),
            (DatePrecision.Range, DateOnly start, DateOnly end) => Between(start, end),
            (DatePrecision.Range, DateOnly start, null) => OnOrAfter(start),
            (DatePrecision.Range, null, DateOnly end) => OnOrBefore(end),
            _ => throw new ArgumentException("Supply valid bounds for the stated precision.")
        };
        if (value.EarliestDate != earliest || value.LatestDate != latest)
        {
            throw new ArgumentException("The bounds do not match the stated precision.");
        }

        return value;
    }

    /// <summary>
    /// Returns true when the supplied day lies within the possible bounds.
    /// </summary>
    public bool CouldBe(DateOnly day) => !(day < EarliestDate || day > LatestDate);

    /// <summary>
    /// Returns true when every possible day precedes every day of the other date.
    /// </summary>
    public bool IsDefinitelyBefore(UncertainDate other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return LatestDate < other.EarliestDate;
    }

    /// <summary>
    /// Returns true when every possible day follows every day of the other date.
    /// </summary>
    public bool IsDefinitelyAfter(UncertainDate other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return EarliestDate > other.LatestDate;
    }

    /// <summary>
    /// Returns true when the two sets of possible days share at least one day.
    /// </summary>
    public bool Overlaps(UncertainDate other) => !IsDefinitelyBefore(other) && !IsDefinitelyAfter(other);

    /// <summary>
    /// Returns true when all possible days fall inside the supplied search interval.
    /// </summary>
    public bool IsDefinitelyWithin(UncertainDate interval)
    {
        ArgumentNullException.ThrowIfNull(interval);
        return (interval.EarliestDate == null || EarliestDate >= interval.EarliestDate) &&
            (interval.LatestDate == null || LatestDate <= interval.LatestDate);
    }
}
