using System.IO;
using System.Windows;
using Stowage.App.Infrastructure;

namespace Stowage.App.Tests;

public class WindowsShellTests
{
    [Fact]
    public void CopiedPasswordStaysOutOfClipboardHistoryAndCloud()
    {
        DataObject data = WindowsShell.CreatePasswordData("secret");

        Assert.Equal("secret", data.GetText());
        Assert.True(data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"));
        Assert.All(
            ["CanIncludeInClipboardHistory", "CanUploadToCloudClipboard"],
            format => Assert.Equal(new byte[4], Assert.IsType<MemoryStream>(data.GetData(format)).ToArray()));
    }
}
