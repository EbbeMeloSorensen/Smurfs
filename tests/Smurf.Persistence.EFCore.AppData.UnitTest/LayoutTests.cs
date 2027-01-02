using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Checks the managed layout boundary independent of source path spelling.
/// </summary>
public class LayoutTests
{
    /// <summary>
    /// Only known camera diagnostics are informational.
    /// </summary>
    [Theory]
    [InlineData("Apple Makernote", "0017", "information")]
    [InlineData("Apple Makernote", "0025", "information")]
    [InlineData("Apple Makernote", "0018", "warning")]
    [InlineData("Unknown", "0017", "warning")]
    public void PhotoDiagnostics(string section, string tag, string expected)
    {
        Assert.Equal(expected, MetadataFinding.Classify(section, "Invalid TIFF tag format code 16 for tag 0x" + tag).Severity);
    }

    /// <summary>
    /// Allows only the current layout.
    /// </summary>
    [Fact]
    public void PhotoLayoutRejectsLegacyPaths()
    {
        Assert.True(ManagedPhotoPath.IsValid("Photos/UnknownYear/Family/a.jpg"));
        Assert.False(ManagedPhotoPath.IsValid("Originals/1952/a.jpg"));
    }
}
