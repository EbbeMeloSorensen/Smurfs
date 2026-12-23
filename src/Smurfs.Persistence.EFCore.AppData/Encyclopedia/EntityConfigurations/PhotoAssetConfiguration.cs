using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PhotoAssetConfiguration : IEntityTypeConfiguration<PhotoAsset>
{
    public void Configure(EntityTypeBuilder<PhotoAsset> builder)
    {
        builder.HasKey(asset => asset.Id);
        builder.Property(asset => asset.FileHash).HasMaxLength(64)
            .HasConversion(hash => NormalizeHash(hash), hash => hash);
        builder.HasIndex(asset => asset.FileHash).IsUnique();
        builder.ToTable(table => table.HasCheckConstraint("CK_PhotoAssets_FileSize", "\"FileSize\" >= 0"));

        builder.Property<string>("NormalizedRelativePath").IsRequired();
        builder.HasIndex("NormalizedRelativePath").IsUnique();
    }

    internal static string NormalizeHash(string hash)
    {
        if (hash is null || hash.Length != 64 || !hash.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("Expected a hexadecimal SHA-256 digest.", nameof(hash));
        }

        return hash.ToLowerInvariant();
    }
}
