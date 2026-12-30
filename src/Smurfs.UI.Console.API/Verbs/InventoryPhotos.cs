using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests a local photo inventory with optional authenticated catalog comparison.
/// </summary>
[Verb("inventory-photos", HelpText = "Preview metadata, SHA-256 duplicates and destination paths without changing files.")]
public sealed class InventoryPhotos : PhotoPlacementOptions
{
    /// <summary>
    /// Gets or sets whether to compare against the authenticated API catalog.
    /// </summary>
    [Option("repository", HelpText = "Compare with the API. Implied for a named or default source. Requires sign-in.")]
    public bool Repository { get; set; }
}
