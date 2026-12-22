using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PhotoImportSourceConfiguration : IEntityTypeConfiguration<PhotoImportSource>
{
    public void Configure(EntityTypeBuilder<PhotoImportSource> builder)
    {
        builder.HasKey(source => source.Id);
        builder.HasOne(source => source.PhotoAsset)
            .WithMany()
            .HasForeignKey(source => source.PhotoAssetId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property<string>("NormalizedOriginalRelativePath").IsRequired();
        builder.HasIndex(nameof(PhotoImportSource.SourceId), "NormalizedOriginalRelativePath", nameof(PhotoImportSource.PhotoAssetId))
            .HasDatabaseName("IX_PhotoImportSources_Source_Path_Asset").IsUnique();
    }
}
