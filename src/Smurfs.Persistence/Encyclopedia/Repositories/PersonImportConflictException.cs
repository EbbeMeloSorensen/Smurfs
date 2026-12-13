namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Indicates that another import saved the same source identity before this commit.
/// </summary>
public sealed class PersonImportConflictException : Exception
{
    /// <summary>
    /// Wraps the persistence conflict that rolled back the import.
    /// </summary>
    public PersonImportConflictException(Exception innerException)
        : base("Another import saved one or more source records. Retry the import.", innerException)
    {
    }

    /// <summary>
    /// Describes a concurrent dataset change that prevents the import.
    /// </summary>
    public PersonImportConflictException(string message) : base(message)
    {
    }
}
