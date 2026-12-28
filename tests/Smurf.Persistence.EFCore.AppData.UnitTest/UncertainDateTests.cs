using Smurfs.Domain.Encyclopedia;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises calendar uncertainty without persistence or clock dependencies.
/// </summary>
public sealed class UncertainDateTests
{
    private static readonly DateOnly Day = new(1965, 7, 14);

    /// <summary>
    /// Verify year, month and day bounds including leap years.
    /// </summary>
    [Fact]
    public void CalendarBoundsRespectPrecision()
    {
        var year = UncertainDate.FromYear(1965);
        Assert.Equal(DatePrecision.Year, year.Precision);
        Assert.Equal(new DateOnly(1965, 1, 1), year.EarliestDate);
        Assert.Equal(new DateOnly(1965, 12, 31), year.LatestDate);
        Assert.Equal(1965, year.ConfirmedYear);
        var month = UncertainDate.FromMonth(2000, 2);
        Assert.Equal(DatePrecision.Month, month.Precision);
        Assert.Equal(new DateOnly(2000, 2, 1), month.EarliestDate);
        Assert.Equal(new DateOnly(2000, 2, 29), month.LatestDate);
        Assert.Equal(28, UncertainDate.FromMonth(1900, 2).LatestDate!.Value.Day);
        Assert.Equal(DateOnly.MaxValue, UncertainDate.FromMonth(9999, 12).LatestDate);
        Assert.Equal(DateOnly.MinValue, UncertainDate.FromYear(1).EarliestDate);
        var exact = UncertainDate.FromDate(Day);
        Assert.Equal(DatePrecision.Day, exact.Precision);
        Assert.Equal(Day, exact.EarliestDate);
        Assert.Equal(Day, exact.LatestDate);
        Assert.False(exact.IsApproximate);
    }

    /// <summary>
    /// Reject invalid dates and impossible exclusive bounds.
    /// </summary>
    [Fact]
    public void RejectsInvalidCalendarValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => UncertainDate.FromYear(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => UncertainDate.FromYear(10000));
        Assert.Throws<ArgumentOutOfRangeException>(() => UncertainDate.FromMonth(1965, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => UncertainDate.FromMonth(1965, 13));
        Assert.Throws<ArgumentOutOfRangeException>(() => UncertainDate.Before(DateOnly.MinValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => UncertainDate.After(DateOnly.MaxValue));
    }

    /// <summary>
    /// Distinguish inclusive and exclusive open intervals.
    /// </summary>
    [Fact]
    public void OpenBoundsRespectInclusivity()
    {
        var earlier = UncertainDate.Before(Day);
        var later = UncertainDate.After(Day);
        Assert.Null(earlier.EarliestDate);
        Assert.Null(later.LatestDate);
        Assert.Null(later.ConfirmedYear);
        Assert.False(earlier.CouldBe(Day));
        Assert.False(later.CouldBe(Day));
        Assert.True(earlier.CouldBe(DateOnly.MinValue));
        Assert.True(later.CouldBe(DateOnly.MaxValue));
        Assert.Equal(UncertainDate.OnOrBefore(Day.AddDays(-1)), earlier);
        Assert.Equal(UncertainDate.OnOrAfter(Day.AddDays(1)), later);
        Assert.True(UncertainDate.OnOrBefore(Day).Overlaps(UncertainDate.OnOrAfter(Day)));
        Assert.True(earlier.IsDefinitelyBefore(later));
        Assert.False(later.Overlaps(earlier));
        Assert.True(later.IsDefinitelyWithin(UncertainDate.OnOrAfter(Day)));
        Assert.False(later.IsDefinitelyWithin(UncertainDate.FromYear(1965)));
    }

    /// <summary>
    /// Reject conflicting bounds and nested estimates.
    /// </summary>
    [Fact]
    public void RejectsContradictoryEvidence()
    {
        var month = UncertainDate.FromMonth(1965, 7);
        Assert.Throws<ArgumentException>(() => UncertainDate.Between(Day, Day.AddDays(-1)));
        Assert.Throws<ArgumentNullException>(() => UncertainDate.Approximate(null!));
        Assert.Throws<ArgumentException>(() => UncertainDate.Approximate(UncertainDate.Before(Day)));
        Assert.Throws<ArgumentException>(() => UncertainDate.Approximate(UncertainDate.Between(Day, Day)));
        Assert.Throws<ArgumentException>(() => UncertainDate.Approximate(UncertainDate.Approximate(month)));
        Assert.Throws<ArgumentException>(() => UncertainDate.Approximate(month, earliest: Day));
        Assert.Throws<ArgumentException>(() => UncertainDate.Approximate(month, latest: Day));
    }

    /// <summary>
    /// Preserve nominal precision without inventing a tolerance.
    /// </summary>
    [Fact]
    public void EstimatesPreserveNominalPrecision()
    {
        var year = UncertainDate.FromYear(1965);
        var circa = UncertainDate.Approximate(year);
        Assert.True(circa.IsApproximate);
        Assert.Equal(year, circa.NominalDate);
        Assert.Equal(DatePrecision.Year, circa.Precision);
        Assert.Null(circa.EarliestDate);
        Assert.Null(circa.LatestDate);
        Assert.Null(circa.ConfirmedYear);
        Assert.True(circa.Overlaps(UncertainDate.FromYear(1980)));
        Assert.False(circa.IsDefinitelyWithin(year));
        var range = UncertainDate.Approximate(year, Day.AddYears(-2), Day.AddYears(2));
        Assert.Null(range.ConfirmedYear);
        Assert.False(range.Overlaps(UncertainDate.FromYear(1980)));
        var estimate = UncertainDate.Approximate(UncertainDate.FromDate(Day), Day.AddDays(-1), Day.AddDays(1));
        Assert.Equal(1965, estimate.ConfirmedYear);
        Assert.True(estimate.IsDefinitelyWithin(year));
        Assert.Null(UncertainDate.Approximate(year, latest: Day.AddYears(1)).ConfirmedYear);
    }

    /// <summary>
    /// Distinguish possible overlap from definite containment and ordering.
    /// </summary>
    [Fact]
    public void ComparisonUsesPossibleDays()
    {
        var first = UncertainDate.Between(Day.AddDays(-4), Day);
        var next = UncertainDate.Between(Day, Day.AddMonths(1));
        Assert.True(first.Overlaps(next));
        Assert.True(next.Overlaps(first));
        Assert.False(first.IsDefinitelyBefore(next));
        Assert.False(next.IsDefinitelyAfter(first));
        Assert.False(first.IsDefinitelyWithin(next));
        Assert.True(UncertainDate.FromDate(Day).IsDefinitelyWithin(first));
        Assert.True(UncertainDate.After(Day).IsDefinitelyAfter(first));
        Assert.True(first.IsDefinitelyWithin(UncertainDate.FromMonth(1965, 7)));
        Assert.Equal(1965, first.ConfirmedYear);
        Assert.Null(UncertainDate.Between(Day, Day.AddYears(1)).ConfirmedYear);
    }

    /// <summary>
    /// Compare date values including their original precision and estimates.
    /// </summary>
    [Fact]
    public void EqualityPreservesEvidence()
    {
        var year = UncertainDate.FromYear(1965);
        var sameDays = UncertainDate.Between(new DateOnly(1965, 1, 1), new DateOnly(1965, 12, 31));
        Assert.NotEqual(year, sameDays);
        Assert.True(year.IsDefinitelyWithin(sameDays));
        Assert.True(sameDays.IsDefinitelyWithin(year));
        var estimates = new HashSet<UncertainDate> { UncertainDate.Approximate(year) };
        Assert.Contains(UncertainDate.Approximate(UncertainDate.FromYear(1965)), estimates);
        Assert.DoesNotContain(UncertainDate.Approximate(UncertainDate.FromYear(1966)), estimates);
        Assert.NotEqual(year, UncertainDate.Approximate(year, year.EarliestDate, year.LatestDate));
    }

    /// <summary>
    /// Reject absent comparison operands.
    /// </summary>
    [Fact]
    public void ComparisonsRejectNull()
    {
        var date = UncertainDate.FromDate(Day);
        Assert.Throws<ArgumentNullException>(() => date.Overlaps(null!));
        Assert.Throws<ArgumentNullException>(() => date.IsDefinitelyWithin(null!));
        Assert.Throws<ArgumentNullException>(() => date.IsDefinitelyBefore(null!));
        Assert.Throws<ArgumentNullException>(() => date.IsDefinitelyAfter(null!));
    }
}
