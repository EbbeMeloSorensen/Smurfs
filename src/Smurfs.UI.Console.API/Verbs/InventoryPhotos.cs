using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests an offline inventory of a local photo collection.
/// </summary>
[Verb("inventory-photos", HelpText = "Preview metadata, SHA-256 duplicates and destination paths recursively without changing files.")]
public sealed class InventoryPhotos
{
    /// <summary>
    /// Gets or sets the root directory to inspect.
    /// </summary>
    [Option('s', "source", Required = true, HelpText = "Local directory containing the collection or inbox.")]
    public string Source { get; set; } = string.Empty;
}
