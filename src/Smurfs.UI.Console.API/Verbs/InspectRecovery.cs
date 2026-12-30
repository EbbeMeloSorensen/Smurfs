using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests a read-only assessment of the repository's operational state.
/// </summary>
[Verb("inspect-recovery", HelpText = "Inspect unfinished photo operations without changing files or registrations.")]
public sealed class InspectRecovery
{
    /// <summary>
    /// Gets or sets the local repository, overriding the configured root.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Gets or sets whether to verify local findings against the authenticated API.
    /// </summary>
    [Option("online", HelpText = "Verify pairing and pending registrations or relocations with the signed-in API.")]
    public bool Online { get; set; }
}
