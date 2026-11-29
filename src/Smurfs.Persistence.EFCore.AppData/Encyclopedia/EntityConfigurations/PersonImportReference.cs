using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed record PersonImportReference(string Source, Guid SourceId, Guid PersonId, string Fingerprint);

internal sealed class PersonImportReferenceConfiguration : IEntityTypeConfiguration<PersonImportReference>
{
    internal const string PrimaryKeyName = "PK_PersonImportReferences";

    public void Configure(EntityTypeBuilder<PersonImportReference> builder)
    {
        builder.ToTable("PersonImportReferences");
        builder.HasKey(reference => new { reference.Source, reference.SourceId }).HasName(PrimaryKeyName);
        builder.Property(reference => reference.Source).HasMaxLength(64);
        builder.Property(reference => reference.Fingerprint).HasMaxLength(64);
        builder.HasOne<Person>().WithMany().HasForeignKey(reference => reference.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
