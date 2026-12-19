using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Domain.VillageLife;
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
        modelBuilder.ApplyConfiguration(new PhotoVersionConfiguration());
        modelBuilder.ApplyConfiguration(new PersonRelationVersionConfiguration());
        modelBuilder.ApplyConfiguration(new TermRelationVersionConfiguration());
        modelBuilder.ApplyConfiguration(new PersonImportReferenceConfiguration());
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
}
