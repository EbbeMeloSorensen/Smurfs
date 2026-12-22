using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PhotoVersionConfiguration : IEntityTypeConfiguration<PhotoVersion>
{
    public void Configure(EntityTypeBuilder<PhotoVersion> builder)
    {
        builder.HasKey(version => version.ArchiveId);
        builder.HasIndex(version => new { version.PhotoId, version.SupersededAt }).IsUnique();
        builder.HasOne(version => version.Photo)
            .WithMany()
            .HasForeignKey(version => version.PhotoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(version => version.PhotoAsset)
            .WithMany()
            .HasForeignKey(version => version.PhotoAssetId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
