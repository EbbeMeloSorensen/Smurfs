namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Selects independent collections for native Encyclopedia operations.
/// </summary>
public enum DataScope
{
    /// <summary>
    /// People, relationships and their histories.
    /// </summary>
    People = 1,

    /// <summary>
    /// Terms and their transaction-time histories.
    /// </summary>
    Glossary = 2,

    /// <summary>
    /// Places and their transaction-time histories.
    /// </summary>
    Places = 8,

    /// <summary>
    /// Photo registrations and metadata history, excluding image files.
    /// </summary>
    Photos = 16,

    /// <summary>
    /// People, Glossary, Places and Photos together, including their histories.
    /// </summary>
    Entire = 4
}
