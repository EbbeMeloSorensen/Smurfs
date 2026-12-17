namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Specifies the gender values that can be recorded in an Encyclopedia profile.
/// </summary>
public enum Gender
{
    /// <summary>
    /// Identifies a profile with male gender.
    /// </summary>
    Male,
    /// <summary>
    /// Identifies a profile with female gender.
    /// </summary>
    Female,
    /// <summary>
    /// Identifies a supplied gender outside the male and female categories.
    /// </summary>
    Other
}
