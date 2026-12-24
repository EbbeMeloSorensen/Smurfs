using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smurfs.Domain.Encyclopedia;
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

    /// <inheritdoc />
    public ITermRepository Terms { get; }

    /// <inheritdoc />
    public IPlaceRepository Places { get; }

    /// <inheritdoc />
    public IPhotoRepository Photos { get; }

    /// <inheritdoc />
    public IPhotoAssetRepository PhotoAssets { get; }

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
        Terms = new TermRepository(_context);
        Places = new PlaceRepository(_context);
        Photos = new PhotoRepository(_context);
        PhotoAssets = new PhotoAssetRepository(_context);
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
            var relations = _context.ChangeTracker.Entries<PersonRelationVersion>()
                .Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity).ToList();
            var newPeople = _context.ChangeTracker.Entries<Person>()
                .Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity.Id).ToHashSet();
            var participants = relations.SelectMany(relation => new[] { relation.SubjectPersonId, relation.ObjectPersonId })
                .Where(id => !newPeople.Contains(id)).Distinct().Order().ToArray();
            if (participants.Length == 0)
            {
                await _context.SaveChangesAsync(cancellationToken);
                return;
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            foreach (var id in participants)
            {
                var locked = await _context.People.Where(person => person.Id == id && person.DeletedAt == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeletedAt, person => person.DeletedAt),
                        cancellationToken);
                if (locked == 0)
                {
                    throw new PersonImportConflictException("A relationship participant was deleted during the import.");
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
                or SqliteException { SqliteExtendedErrorCode: 1555 or 2067 } &&
            (_context.ChangeTracker.Entries<PhotoRegistrationReceipt>().Any(entry => entry.State == EntityState.Added) ||
             _context.ChangeTracker.Entries<PhotoSourceCollection>().Any(entry => entry.State == EntityState.Added)))
        {
            throw new PhotoRegistrationConflictException(exception);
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
                postgres.ConstraintName == PersonImportReferenceConfiguration.PrimaryKeyName ||
                exception.Entries.Any(entry => entry.Entity is PersonRelation),
            SqliteException { SqliteExtendedErrorCode: 1555 } =>
                exception.Entries.Any(entry => entry.Entity is PersonImportReference or PersonRelation),
            _ => false
        };
    }
}
