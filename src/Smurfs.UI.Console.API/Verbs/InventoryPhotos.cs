using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests a local photo inventory with optional authenticated catalog comparison.
/// </summary>
[Verb("inventory-photos", HelpText = "Preview metadata, SHA-256 duplicates and destination paths without changing files.")]
public sealed class InventoryPhotos : PhotoSourceOptions
{
    /// <summary>
    /// Gets or sets whether to compare against the authenticated API catalog.
    /// </summary>
    [Option("repository", HelpText = "Compare digests and proposed destinations with the API. Requires sign-in.")]
    public bool Repository { get; set; }

    internal string? CollectionName { get; set; }
}
