using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Associates an empty local repository with an empty catalog.
/// </summary>
[Verb("initialize-repository", HelpText = "Pair an empty repository and catalog, then save the local root.")]
public sealed class InitializeRepository
{
    /// <summary>
    /// Gets or sets the existing empty directory.
    /// </summary>
    [Option("root", Required = true, HelpText = "Existing empty absolute repository directory. Requires an empty photo catalog.")]
    public string Root { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional display name.
    /// </summary>
    [Option("name", HelpText = "Optional repository display name.")]
    public string? Name { get; set; }
}

/// <summary>
/// Sets this user's local repository for the configured API.
/// </summary>
[Verb("configure-repository", HelpText = "Save an existing local repository directory for the current API.")]
public sealed class ConfigureRepository
{
    /// <summary>
    /// Gets or sets whether to pair verified legacy originals with an unpaired catalog.
    /// </summary>
    [Option("adopt", HelpText = "Verify and associate an existing legacy collection.")]
    public bool Adopt { get; set; }

    /// <summary>
    /// Gets or sets the absolute local repository path.
    /// </summary>
    [Option("root", Required = true, HelpText = "Existing absolute repository directory.")]
    public string Root { get; set; } = string.Empty;
}

/// <summary>
/// Associates a catalog source collection with a local directory.
/// </summary>
[Verb("add-source", HelpText = "Register or connect a named photo collection and save its local folder.")]
public sealed class AddPhotoSource
{
    /// <summary>
    /// Gets or sets the human-readable collection name.
    /// </summary>
    [Option("name", Required = true, HelpText = "Collection name, for example Inbox.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the existing local source directory.
    /// </summary>
    [Option("folder", Required = true, HelpText = "Local folder containing the collection.")]
    public string Folder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets an existing collection ID to keep earlier imports linked.
    /// </summary>
    [Option("source-id", HelpText = "Optional existing source GUID for a previously imported collection.")]
    public Guid? SourceId { get; set; }
}

/// <summary>
/// Show local settings and optionally verify the catalog.
/// </summary>
[Verb("inspect-configuration", HelpText = "Show local settings and optionally verify the catalog.")]
public sealed class InspectConfiguration
{
    /// <summary>
    /// Verify the repository and bindings online.
    /// </summary>
    [Option("online", HelpText = "Verify the repository and bindings online.")]
    public bool Online { get; set; }
}

/// <summary>
/// Forget saved photo settings for this API only.
/// </summary>
[Verb("reset-configuration", HelpText = "Forget saved photo settings for this API only.")]
public sealed class ResetConfiguration
{
}

/// <summary>
/// Change a folder, rename a collection or reconnect by ID.
/// </summary>
[Verb("update-source", HelpText = "Change --folder, rename or reconnect with --new-name, or do both.")]
public sealed class UpdateSource
{
    /// <summary>
    /// Select the local source.
    /// </summary>
    [Option("name", Required = true, HelpText = "Select the local source.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Use a different absolute folder.
    /// </summary>
    [Option("folder", HelpText = "Use a different absolute folder.")]
    public string? Folder { get; set; }

    /// <summary>
    /// Rename or reconnect to this catalog name.
    /// </summary>
    [Option("new-name", HelpText = "Rename or reconnect to this catalog name.")]
    public string? NewName { get; set; }
}

/// <summary>
/// Forget one local binding.
/// </summary>
[Verb("remove-source", HelpText = "Forget one local binding.")]
public sealed class RemoveSource
{
    /// <summary>
    /// Select the local source.
    /// </summary>
    [Option("name", Required = true, HelpText = "Select the local source.")]
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// Select or clear the default source.
/// </summary>
[Verb("set-default-source", HelpText = "Select the default with --name or clear it with --clear.")]
public sealed class SetDefaultSource
{
    /// <summary>
    /// Select the local source.
    /// </summary>
    [Option("name", HelpText = "Select the local source.")]
    public string? Name { get; set; }

    /// <summary>
    /// Clear the default.
    /// </summary>
    [Option("clear", HelpText = "Clear the default.")]
    public bool Clear { get; set; }
}
