using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PersonRelationVersionConfiguration : IEntityTypeConfiguration<PersonRelationVersion>
{
    public void Configure(EntityTypeBuilder<PersonRelationVersion> builder)
    {
        builder.HasKey(version => version.ArchiveId);
        builder.HasOne(version => version.Relation).WithMany().HasForeignKey(version => version.RelationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(version => version.SubjectPerson).WithMany().HasForeignKey(version => version.SubjectPersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(version => version.ObjectPerson).WithMany().HasForeignKey(version => version.ObjectPersonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
