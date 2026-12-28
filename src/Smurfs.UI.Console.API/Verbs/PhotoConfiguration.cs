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
    [Option("root", Required = true)]
    public string Root { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional display name.
    /// </summary>
    [Option("name")]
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

    /// <summary>
    /// Gets or sets whether to make this the default collection.
    /// </summary>
    [Option("default", HelpText = "Use this source when --source is omitted.")]
    public bool MakeDefault { get; set; }

    /// <summary>
    /// Gets or sets whether an existing binding may move to another folder.
    /// </summary>
    [Option("update-folder", HelpText = "Change this collection's local folder, retaining its identity.")]
    public bool UpdateFolder { get; set; }
}

/// <summary>
/// Shows locally configured collections for this API.
/// </summary>
[Verb("list-sources", HelpText = "Show local named photo folders and the default for this API.")]
public sealed class ListPhotoSources
{
}
