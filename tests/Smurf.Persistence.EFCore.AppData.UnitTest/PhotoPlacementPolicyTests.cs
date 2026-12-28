using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Domain.Encyclopedia;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies placement, accepted knowledge and preservation of original evidence before enabling batch writes.
/// </summary>
public sealed class PhotoPlacementPolicyTests
{
    private static readonly PhotoMetadata Exact = new("read")
    {
        OriginalDateText = "1973:01:01 00:01:00",
        DateTaken = new DateTime(1973, 1, 1, 0, 1, 0),
        UtcOffset = "+02:00"
    };

    /// <summary>
    /// Matching years retain local precision. Conflicts accept year precision and retain the original value.
    /// </summary>
    [Fact]
    public void ResolveEmbeddedDates()
    {
        var same = new PhotoPlacementPolicy(1973, dateEvidence: "Album").Decide(Exact);
        Assert.Equal(Exact.DateTaken, same.Accepted.DateTaken);
        Assert.Equal(TimeSpan.FromHours(2), same.Accepted.UtcOffset);
        Assert.Equal("Album", same.Accepted.Evidence);
        Assert.False(same.EmbeddedYearConflict);
        var changed = new PhotoPlacementPolicy(1975, dateEvidence: "Album").Decide(Exact);
        Assert.True(changed.EmbeddedYearConflict);
        Assert.Equal("Originals/1975", changed.ExpectedFolder);
        Assert.Same(Exact, changed.Source);
        Assert.Null(changed.Accepted.DateTaken);
        Assert.Null(changed.Accepted.UtcOffset);
        Assert.Equal("Year", changed.Accepted.CaptureDate!.Precision);
        Assert.Contains("1975", changed.Accepted.Evidence);
        Assert.Contains(Exact.OriginalDateText!, changed.Accepted.Evidence);
        Assert.EndsWith("Album", changed.Accepted.Evidence);
        var partial = new PhotoMetadata("partial")
        {
            CaptureDate = EncyclopediaExport.CaptureDateRow.FromDate(UncertainDate.FromMonth(1975, 6)),
            OriginalDateText = "1975:06:00"
        };
        var match = new PhotoPlacementPolicy(1975, dateEvidence: "Diary").Decide(partial);
        Assert.Equal(partial.CaptureDate, match.Accepted.CaptureDate);
        Assert.Equal("EXIF DateTimeOriginal: 1975:06:00 Diary", match.Accepted.Evidence);
        var span = partial with
        {
            CaptureDate = EncyclopediaExport.CaptureDateRow.FromDate(
                UncertainDate.Between(new DateOnly(1975, 12, 31), new DateOnly(1976, 1, 2)))
        };
        Assert.Equal("Originals/UnknownYear", PhotoPlacementPolicy.Default.Decide(span).ExpectedFolder);
    }

    /// <summary>
    /// Digitization never establishes a capture date. An explanation is independent of the year.
    /// </summary>
    [Fact]
    public void PreserveEvidenceWithoutDate()
    {
        var scan = new PhotoMetadata("read") { DateDigitized = new DateTime(2020, 1, 1) };
        var unknown = new PhotoPlacementPolicy(subfolder: "Italy", dateEvidence: "From Anton's album").Decide(scan);
        Assert.Equal("Originals/UnknownYear/Italy", unknown.ExpectedFolder);
        Assert.Null(unknown.Accepted.Year);
        Assert.Equal("From Anton's album", unknown.Accepted.Evidence);
        var supplied = new PhotoPlacementPolicy(1).Decide(scan);
        Assert.Equal("Originals/0001", supplied.ExpectedFolder);
        Assert.Contains("0001", supplied.Accepted.Evidence);
        var invalid = scan with { OriginalDateText = "1973:02:31" };
        Assert.Equal("Originals/UnknownYear", PhotoPlacementPolicy.Default.Decide(invalid).ExpectedFolder);
        var corrected = new PhotoPlacementPolicy(1974, dateEvidence: "Family notes").Decide(invalid);
        Assert.True(corrected.InvalidEmbeddedDate);
        Assert.Contains("Invalid", corrected.Accepted.Evidence);
        Assert.Contains("1973:02:31", corrected.Accepted.Evidence);
        Assert.EndsWith("Family notes", corrected.Accepted.Evidence);
    }

    /// <summary>
    /// An existing registration retains accepted knowledge and actual placement even when a move is pending.
    /// </summary>
    [Fact]
    public void PreserveRegisteredPlacement()
    {
        var prior = new PhotoPlacementPolicy(1970, dateEvidence: "Original notes").Decide(new("read")).Accepted;
        var known = new RegisteredPhotoPlacement(prior, "Birthday", "Originals/1969/Party/Old.jpg");
        var policy = new PhotoPlacementPolicy(1975, "Italy", "Replacement");
        var decision = policy.Decide(Exact, known);
        Assert.Same(prior, decision.Accepted);
        Assert.True(decision.CatalogYearConflict);
        Assert.True(decision.CatalogFolderConflict);
        Assert.True(decision.EmbeddedYearConflict);
        Assert.Equal("Originals/1970/Birthday", decision.ExpectedFolder);
        Assert.Equal(known.RelativePath, Assert.Single(decision.Candidates("New.jpg", new string('a', 64))));
        Assert.Equal(new[]
        {
            "Originals/1975/Italy/New.jpg",
            "Originals/1975/Italy/New_aaaaaaaa.jpg",
            "Originals/1975/Italy/New_aaaaaaaaaaaa.jpg"
        }, policy.Decide(Exact).Candidates("New.jpg", new string('a', 64)).Take(3));
    }

    /// <summary>
    /// Validates both layouts and rejects ambiguous input and nested folders.
    /// </summary>
    [Fact]
    public void ValidatePlacementOptions()
    {
        Assert.Equal(1, PhotoPlacementPolicy.ParseYear("0001"));
        Assert.Equal(9999, PhotoPlacementPolicy.ParseYear("9999"));
        foreach (var year in new[] { "0000", "12", "10000", "-001", " 123", "19a3" })
        {
            Assert.Throws<ArgumentException>(() => PhotoPlacementPolicy.ParseYear(year));
        }

        foreach (var folder in new[] { "", ".", "..", " Birthday", "Party ", "Party.", "x/y", @"x\y", "CON.txt", "LPT1", "x:y", "a*" })
        {
            Assert.Throws<ArgumentException>(() => new PhotoPlacementPolicy(1973, folder));
            Assert.False(ManagedPhotoPath.IsValid($"Originals/1973/{folder}/file.jpg"));
        }

        ManagedPhotoPath.Validate("Originals/1973/file.jpg");
        ManagedPhotoPath.Validate(@"Originals\UnknownYear\Holiday in Italy\file.jpg");
        Assert.False(ManagedPhotoPath.IsValid("Originals/1973/one/two/file.jpg"));
    }
}
