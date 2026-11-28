using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PersonVersionConfiguration : IEntityTypeConfiguration<PersonVersion>
{
    public void Configure(EntityTypeBuilder<PersonVersion> builder)
    {
        builder.HasKey(version => version.ArchiveId);
        builder.HasOne(version => version.Person)
            .WithMany()
            .HasForeignKey(version => version.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
