using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests verified copying and authenticated registration.
/// </summary>
[Verb("import-photos", HelpText = "Verify local originals and register each source occurrence with the API. Requires sign-in.")]
public sealed class ImportPhotos
{
    /// <summary>
    /// Gets or sets the separate source tree to inventory.
    /// </summary>
    [Option('s', "source", Required = true, HelpText = "Collection or inbox to copy from.")]
    public string Source { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the existing repository directory, overriding local settings.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Gets or sets the persistent identifier of this source collection.
    /// </summary>
    [Option("source-id", Required = true, HelpText = "Stable nonempty collection GUID. Reuse it for retries.")]
    public Guid SourceId { get; set; }
}
