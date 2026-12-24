using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests verified copying and authenticated registration.
/// </summary>
[Verb("import-photos", HelpText = "Verify local originals and register each source occurrence with the API. Requires sign-in.")]
public sealed class ImportPhotos : PhotoSourceOptions
{
}

/// <summary>
/// Requests a read-only assessment of source copies and their logical sizes.
/// </summary>
[Verb("cleanup-photos", HelpText = "Assess source copies and potential savings without deleting files. Requires sign-in.")]
public sealed class CleanupPhotos : PhotoSourceOptions
{
}

/// <summary>
/// Selects a named source or an explicit folder and collection ID.
/// </summary>
public abstract class PhotoSourceOptions
{
    /// <summary>
    /// Gets or sets the separate source tree to inventory.
    /// </summary>
    [Option('s', "source", HelpText = "Named collection or local folder. Omit for the configured default.")]
    public string Source { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the existing repository directory, overriding local settings.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Gets or sets the persistent identifier of this source collection.
    /// </summary>
    [Option("source-id", HelpText = "Required with an explicit folder. Named sources supply their own ID.")]
    public Guid? SourceId { get; set; }
}
