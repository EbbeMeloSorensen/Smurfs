namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Describes the calendar information supplied independently of certainty.
/// </summary>
public enum DatePrecision
{
    /// <summary>
    /// A calendar year.
    /// </summary>
    Year,

    /// <summary>
    /// A calendar month in a known year.
    /// </summary>
    Month,

    /// <summary>
    /// A calendar day.
    /// </summary>
    Day,

    /// <summary>
    /// An inclusive interval with at least one known bound.
    /// </summary>
    Range
}
