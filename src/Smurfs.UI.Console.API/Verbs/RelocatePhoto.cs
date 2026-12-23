using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Previews a managed original's location or explicitly applies verified relocation.
/// </summary>
[Verb("relocate-photo", HelpText = "Preview placement for a managed asset. Use --apply to copy and update the catalog.")]
public sealed class RelocatePhoto
{
    /// <summary>
    /// Gets or sets the managed original to reconcile.
    /// </summary>
    [Option("asset-id", Required = true, HelpText = "Managed photo asset GUID.")]
    public Guid AssetId { get; set; }

    /// <summary>
    /// Gets or sets the existing repository root.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Gets or sets whether to publish a verified copy and switch the registered location.
    /// </summary>
    [Option("apply", HelpText = "Apply relocation and retain the previous copy for review.")]
    public bool Apply { get; set; }
}
