using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests explicit local publication without API registration.
/// </summary>
[Verb("copy-photos", HelpText = "Copy verified originals into a local repository without API registration.")]
public sealed class CopyPhotos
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
}
