using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Checks the managed layout boundary independent of source path spelling.
/// </summary>
public class LayoutTests
{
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
