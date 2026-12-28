namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Identifies the single managed original store for a catalog independently of workstation paths.
/// </summary>
public sealed record PhotoRepositoryIdentity(Guid Id, string? Name, DateTimeOffset CreatedAt);
