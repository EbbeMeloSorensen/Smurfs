using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class TermVersionConfiguration : IEntityTypeConfiguration<TermVersion>
{
    public void Configure(EntityTypeBuilder<TermVersion> builder)
    {
        builder.HasKey(version => version.ArchiveId);
        builder.HasIndex(version => new { version.TermId, version.SupersededAt }).IsUnique();
        builder.HasOne(version => version.Term)
            .WithMany()
            .HasForeignKey(version => version.TermId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
