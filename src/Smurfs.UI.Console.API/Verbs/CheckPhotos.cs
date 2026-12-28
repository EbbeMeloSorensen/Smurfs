using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests a read-only comparison of local originals and registered assets.
/// </summary>
[Verb("check-photos", HelpText = "Check the local photo repository against the signed-in catalog without modifying files.")]
public sealed class CheckPhotos
{
    /// <summary>
    /// Gets or sets whether to assess unpaired legacy data before adoption.
    /// </summary>
    [Option("legacy", HelpText = "Assess an unpaired repository and catalog without adopting them.")]
    public bool Legacy { get; set; }

    /// <summary>
    /// Gets or sets the repository directory, overriding local settings.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }
}
