using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Domain.VillageLife;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;
using Smurfs.Persistence.EFCore.AppData.VillageLife.EntityConfigurations;

namespace Smurfs.Persistence.EFCore.AppData;

/// <summary>
/// EF Core persistence session for the VillageLife and Encyclopedia models.
/// </summary>
/// <remarks>
/// Village membership uses an optional shadow VillageId foreign key on Smurf. OnModelCreating invokes Configure to apply the explicit relationship mappings.
/// </remarks>
public abstract class DataContext : DbContext
{
    /// <summary>
    /// Gets or sets the Smurf entity set; queries track by default.
    /// </summary>
    public DbSet<Smurf> Smurfs { get; set; }

    /// <summary>
    /// Gets or sets the Village entity set; queries track by default.
    /// </summary>
    public DbSet<Village> Villages { get; set; }

    /// <summary>
    /// Gets or sets the Pet entity set; queries track by default.
    /// </summary>
    public DbSet<Pet> Pets { get; set; }

    /// <summary>
    /// Gets or sets the Encyclopedia person identities.
    /// </summary>
    public DbSet<Person> People { get; set; }

    /// <summary>
    /// Gets or sets the recorded versions of Encyclopedia people.
    /// </summary>
    public DbSet<PersonVersion> PersonVersions { get; set; }

    /// <summary>
    /// Gets or sets the Encyclopedia term identities.
    /// </summary>
    public DbSet<Term> Terms { get; set; }

    /// <summary>
    /// Gets or sets the recorded versions of Encyclopedia terms.
    /// </summary>
    public DbSet<TermVersion> TermVersions { get; set; }

    /// <summary>
    /// Gets or sets the Encyclopedia place identities.
    /// </summary>
    public DbSet<Place> Places { get; set; }

    /// <summary>
    /// Gets or sets the recorded versions of Encyclopedia places.
    /// </summary>
    public DbSet<PlaceVersion> PlaceVersions { get; set; }

    /// <summary>
    /// Gets or sets the Encyclopedia photo identities.
    /// </summary>
    public DbSet<Photo> Photos { get; set; }

    /// <summary>
    /// Gets or sets the managed image assets.
    /// </summary>
    public DbSet<PhotoAsset> PhotoAssets { get; set; }

    /// <summary>
    /// Gets or sets the original source occurrences of managed images.
    /// </summary>
    public DbSet<PhotoImportSource> PhotoImportSources { get; set; }

    /// <summary>
    /// Gets or sets the recorded versions of Encyclopedia photos.
    /// </summary>
    public DbSet<PhotoVersion> PhotoVersions { get; set; }

    /// <summary>
    /// Gets or sets the Encyclopedia relationship identities.
    /// </summary>
    public DbSet<PersonRelation> PersonRelations { get; set; }

    /// <summary>
    /// Gets or sets the recorded versions of Encyclopedia relationships.
    /// </summary>
    public DbSet<PersonRelationVersion> PersonRelationVersions { get; set; }

    /// <summary>
    /// Gets or sets the term relationship identities.
    /// </summary>
    public DbSet<TermRelation> TermRelations { get; set; }

    /// <summary>
    /// Gets or sets the recorded versions of term relationships.
    /// </summary>
    public DbSet<TermRelationVersion> TermRelationVersions { get; set; }

    /// <summary>
    /// Creates a context with caller-supplied provider and options.
    /// </summary>
    /// <param name="options">
    /// The EF Core configuration for this context.
    /// </param>
    protected DataContext(DbContextOptions options)
        : base(options)
    {
    }

    /// <summary>
    /// Applies the VillageLife and Encyclopedia configurations to a model builder.
    /// </summary>
    /// <param name="modelBuilder">
    /// The model builder to configure.
    /// </param>
    /// <remarks>
    /// Called by OnModelCreating; also available to callers composing the same model.
    /// </remarks>
    public static void Configure(
        ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new SmurfConfiguration());
        modelBuilder.ApplyConfiguration(new PersonVersionConfiguration());
        modelBuilder.ApplyConfiguration(new TermVersionConfiguration());
        modelBuilder.ApplyConfiguration(new PlaceVersionConfiguration());
        modelBuilder.ApplyConfiguration(new PhotoRegistrationReceiptConfiguration());
        modelBuilder.Entity<Smurfs.Persistence.Encyclopedia.Repositories.PhotoBulkReceipt>(b =>
        {
            b.ToTable("PhotoBulkReceipts");
            b.HasKey(row => row.OperationId);
            b.Property(row => row.OperationId).ValueGeneratedNever();
        });
        modelBuilder.Entity<PhotoRepositoryIdentity>(repository =>
        {
            repository.ToTable("PhotoRepositories", table =>
                table.HasCheckConstraint("CK_PhotoRepositories_Slot", "\"Slot\" = 1"));
            repository.HasKey(row => row.Id);
            repository.Property(row => row.Id).ValueGeneratedNever();
            repository.Property(row => row.Name).HasMaxLength(100);
            repository.Property<int>("Slot").HasDefaultValue(1);
            repository.HasIndex("Slot").IsUnique();
        });
        modelBuilder.Entity<PhotoSourceCollection>(collection =>
        {
            collection.ToTable("PhotoSourceCollections");
            collection.HasKey(row => row.Id);
            collection.Property(row => row.Id).ValueGeneratedNever();
            collection.Property(row => row.Name).HasMaxLength(100);
            collection.Property(row => row.NormalizedName).HasMaxLength(100);
            collection.HasIndex(row => row.NormalizedName).IsUnique();
        });
        modelBuilder.ApplyConfiguration(new PhotoAssetConfiguration());
        modelBuilder.ApplyConfiguration(new PhotoImportSourceConfiguration());
        modelBuilder.ApplyConfiguration(new PhotoVersionConfiguration());
        modelBuilder.Entity<PhotoVersion>().Property(version => version.DesiredSubfolder).HasMaxLength(255);
        modelBuilder.ApplyConfiguration(new PersonRelationVersionConfiguration());
        modelBuilder.ApplyConfiguration(new TermRelationVersionConfiguration());
        modelBuilder.ApplyConfiguration(new PersonImportReferenceConfiguration());
    }

    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PreparePhotoPaths();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc />
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PreparePhotoPaths();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Applies the explicit entity configurations during EF Core model creation.
    /// </summary>
    /// <param name="modelBuilder">
    /// The model builder supplied by EF Core.
    /// </param>
    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        Configure(modelBuilder);
    }

    private void PreparePhotoPaths()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
            {
                continue;
            }

            switch (entry.Entity)
            {
                case PhotoAsset asset:
                    entry.Property("NormalizedRelativePath").CurrentValue = ManagedPathKey(asset.RelativePath);
                    break;
                case PhotoImportSource source:
                    entry.Property("NormalizedOriginalRelativePath").CurrentValue = NormalizePath(source.OriginalRelativePath);
                    break;
            }
        }
    }

    internal static string ManagedPathKey(string path) => NormalizePath(path).ToUpperInvariant();

    internal static string NormalizePath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Contains(':') ||
            normalized.Split('/').Any(part => part is "" or "." or ".."))
        {
            throw new ArgumentException("Expected a relative photo path without traversal segments.", nameof(path));
        }

        return normalized;
    }
}
