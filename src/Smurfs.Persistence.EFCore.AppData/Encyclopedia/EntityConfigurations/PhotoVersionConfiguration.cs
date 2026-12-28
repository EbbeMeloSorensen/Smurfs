using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;

internal sealed class PhotoVersionConfiguration : IEntityTypeConfiguration<PhotoVersion>
{
    public void Configure(EntityTypeBuilder<PhotoVersion> builder)
    {
        builder.HasKey(version => version.ArchiveId);
        builder.Ignore(version => version.CaptureDate);
        builder.Ignore(version => version.TimeTaken);
        builder.Property<DatePrecision?>("_capturePrecision").HasConversion<string>().HasColumnName("CapturePrecision");
        builder.Property<DateOnly?>("_earliestCaptureDate").HasColumnName("EarliestCaptureDate");
        builder.Property<DateOnly?>("_latestCaptureDate").HasColumnName("LatestCaptureDate");
        builder.Property<int?>("_nominalYear").HasColumnName("NominalYear");
        builder.Property<int?>("_nominalMonth").HasColumnName("NominalMonth");
        builder.Property<int?>("_nominalDay").HasColumnName("NominalDay");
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
