using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PlaceVersionConfiguration : IEntityTypeConfiguration<PlaceVersion>
{
    public void Configure(EntityTypeBuilder<PlaceVersion> builder)
    {
        builder.HasKey(version => version.ArchiveId);
        builder.HasIndex(version => new { version.PlaceId, version.SupersededAt }).IsUnique();
        builder.HasOne(version => version.Place)
            .WithMany()
            .HasForeignKey(version => version.PlaceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
