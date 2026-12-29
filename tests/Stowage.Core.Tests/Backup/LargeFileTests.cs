using Stowage.Core.Backup;

namespace Stowage.Core.Tests.Backup;

/// <summary>Writes about 9 GB to the temporary folder, so it runs only with STOWAGE_LARGE_TESTS=1.</summary>
public class LargeFileTests : BackupTestBase
{
    [LargeFact]
    public async Task FileOver4GiBSurvivesRoundTrip()
    {
        const long length = (4L * 1024 * 1024 * 1024) + 12345;
        string path = Path.Combine(Source, "large.bin");
        using (FileStream file = File.Create(path))
        {
            // The rest are zeros that the file system does not have to store before they are read.
            file.Write("start"u8);
            file.SetLength(length);
            file.Position = length - 3;
            file.Write("end"u8);
        }

        BackupResult backup = await Create();
        RestoreResult restored = await Restore();

        string restoredPath = Path.Combine(restored.RestoredPath, "Source", "large.bin");
        Assert.Equal(length, backup.ContentBytes);
        Assert.Equal(length, new FileInfo(restoredPath).Length);
        using FileStream expected = File.OpenRead(path);
        using FileStream actual = File.OpenRead(restoredPath);
        Assert.Equal(
            await System.Security.Cryptography.SHA256.HashDataAsync(expected),
            await System.Security.Cryptography.SHA256.HashDataAsync(actual));
    }
}

public sealed class LargeFactAttribute : FactAttribute
{
    public LargeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("STOWAGE_LARGE_TESTS") != "1")
        {
            Skip = "Set STOWAGE_LARGE_TESTS=1 to run it. Needs 13 GB of free space.";
        }
    }
}
