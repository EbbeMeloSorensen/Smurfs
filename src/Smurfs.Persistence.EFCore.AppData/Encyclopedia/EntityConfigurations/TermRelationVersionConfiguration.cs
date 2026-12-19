using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class TermRelationVersionConfiguration : IEntityTypeConfiguration<TermRelationVersion>
{
    public void Configure(EntityTypeBuilder<TermRelationVersion> builder)
    {
        builder.HasKey(version => version.ArchiveId);
        builder.HasIndex(version => new { version.RelationId, version.SupersededAt }).IsUnique();
        builder.HasOne(version => version.Relation).WithMany().HasForeignKey(version => version.RelationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(version => version.SubjectTerm).WithMany().HasForeignKey(version => version.SubjectTermId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(version => version.ObjectTerm).WithMany().HasForeignKey(version => version.ObjectTermId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
