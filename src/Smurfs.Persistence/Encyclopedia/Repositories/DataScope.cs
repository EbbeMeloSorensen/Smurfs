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
    /// People, Glossary and Places together, including their histories.
    /// </summary>
    Entire = 4
}
