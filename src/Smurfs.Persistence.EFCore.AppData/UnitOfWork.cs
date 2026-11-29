using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;
using Smurfs.Persistence.EFCore.AppData.Encyclopedia.Repositories;
using Smurfs.Persistence.EFCore.AppData.VillageLife.Repositories;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.Persistence.VillageLife.Repositories;

namespace Smurfs.Persistence.EFCore.AppData;

/// <summary>
/// Coordinates AppData operations using one owned EF Core context.
/// </summary>
/// <remarks>
/// CompleteAsync delegates to SaveChangesAsync; disposal delegates to context disposal without saving. Do not use this session concurrently.
/// </remarks>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly DataContext _context;

    /// <inheritdoc />
    public ISmurfRepository Smurfs { get; }

    /// <inheritdoc />
    public IPersonRepository People { get; }

    /// <summary>
    /// Takes ownership of the context and creates repositories sharing it.
    /// </summary>
    /// <param name="context">
    /// The context to commit and dispose.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// The context is null.
    /// </exception>
    public UnitOfWork(
        DataContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));

        Smurfs = new SmurfRepository(_context);
        People = new PersonRepository(_context);
    }

    /// <inheritdoc />
    /// <remarks>
    /// EF Core persistence, concurrency and cancellation exceptions propagate to the caller.
    /// </remarks>
    public async Task CompleteAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsImportConflict(exception))
        {
            throw new PersonImportConflictException(exception);
        }
    }

    /// <summary>
    /// Asynchronously disposes the owned context without committing staged changes.
    /// </summary>
    /// <returns>
    /// The context disposal operation.
    /// </returns>
    public ValueTask DisposeAsync()
    {
        return _context.DisposeAsync();
    }

    private static bool IsImportConflict(DbUpdateException exception)
    {
        return exception.InnerException switch
        {
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres =>
                postgres.ConstraintName == PersonImportReferenceConfiguration.PrimaryKeyName,
            SqliteException { SqliteExtendedErrorCode: 1555 } =>
                exception.Entries.Any(entry => entry.Entity is PersonImportReference),
            _ => false
        };
    }
}
