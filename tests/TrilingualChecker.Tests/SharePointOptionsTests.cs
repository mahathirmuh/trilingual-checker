using TrilingualChecker.Core.SharePoint;

namespace TrilingualChecker.Tests;

public sealed class SharePointOptionsTests
{
    [Fact]
    public void IsConfigured_True_WhenAllRequiredValuesExist()
    {
        var options = CreateValid();

        Assert.True(options.IsConfigured);
        Assert.Empty(options.GetMissingConfigurationKeys());
    }

    [Fact]
    public void GetMissingConfigurationKeys_ReturnsOnlyMissingValues()
    {
        var options = CreateValid();
        options.ClientSecret = "";
        options.DocumentFolderItemId = "";

        var missing = options.GetMissingConfigurationKeys();

        Assert.False(options.IsConfigured);
        Assert.Equal(["ClientSecret", "DocumentFolderItemId"], missing);
    }

    private static SharePointOptions CreateValid() => new()
    {
        TenantId = "tenant",
        ClientId = "client",
        ClientSecret = "secret",
        DriveId = "drive",
        MasterlistItemId = "masterlist",
        DocumentFolderItemId = "folder",
        MasterlistSheet = "Documents"
    };
}
