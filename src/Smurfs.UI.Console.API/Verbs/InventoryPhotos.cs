using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests an offline inventory of a local photo collection.
/// </summary>
[Verb("inventory-photos", HelpText = "List files, sizes and available image metadata recursively without contacting the API.")]
public sealed class InventoryPhotos
{
    /// <summary>
    /// Gets or sets the root directory to inspect.
    /// </summary>
    [Option('s', "source", Required = true, HelpText = "Local directory containing the collection or inbox.")]
    public string Source { get; set; } = string.Empty;
}
