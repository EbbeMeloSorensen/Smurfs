using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PhotoRegistrationReceiptConfiguration : IEntityTypeConfiguration<PhotoRegistrationReceipt>
{
    public void Configure(EntityTypeBuilder<PhotoRegistrationReceipt> builder)
    {
        builder.ToTable("PhotoRegistrationReceipts");
        builder.HasKey(row => row.OperationId);
        builder.Property(row => row.OperationId).ValueGeneratedNever();
        builder.Property(row => row.RequestHash).HasMaxLength(64);
        builder.HasOne<Photo>().WithMany().HasForeignKey(row => row.PhotoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PhotoAsset>().WithMany().HasForeignKey(row => row.PhotoAssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PhotoImportSource>().WithMany().HasForeignKey(row => row.PhotoImportSourceId).OnDelete(DeleteBehavior.Restrict);
    }
}
