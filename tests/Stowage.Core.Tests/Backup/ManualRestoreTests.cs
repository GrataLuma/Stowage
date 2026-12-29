using System.Diagnostics;
using Stowage.Core.Backup;
using Stowage.Core.Tests.Age;

namespace Stowage.Core.Tests.Backup;

/// <summary>The documented way to restore a backup without this application, and the same in reverse.</summary>
public class ManualRestoreTests : BackupTestBase
{
    private static readonly string WindowsTar = Path.Combine(Environment.SystemDirectory, "tar.exe");

    [OfficialAgeTheory]
    [InlineData("Dokumenty/smlouva.txt")]
    [InlineData("Příliš žluťoučký/kůň.txt")]
    public async Task AgeAndWindowsTarRestoreOurBackup(string path)
    {
        WriteSource(path, Bytes(100_000));
        Directory.CreateDirectory(Path.Combine(Source, "empty"));
        await Create();

        string tar = Path.Combine(OutputFolder, "backup.tar");
        Run(OfficialAgeTheoryAttribute.AgePath!, "-d", "-j", "batchpass", "-o", tar, Output);
        Run(WindowsTar, "-xf", tar, "-C", Target);

        Assert.Equal(File.ReadAllBytes(Path.Combine(Source, path)), File.ReadAllBytes(Path.Combine(Target, "Source", path)));
        Assert.True(Directory.Exists(Path.Combine(Target, "Source", "empty")));
    }

    [OfficialAgeTheory]
    [InlineData("pax")]
    [InlineData("ustar")]
    public async Task WeRestoreArchiveOfAgeAndWindowsTar(string format)
    {
        WriteSource("folder/file.txt", Bytes(100_000));
        string tar = Path.Combine(OutputFolder, "backup.tar");
        Run(WindowsTar, "--format", format, "-cf", tar, "-C", Root, "Source");
        Run(OfficialAgeTheoryAttribute.AgePath!, "-e", "-j", "batchpass", "-o", Output, tar);

        RestoreResult restored = await Restore();

        Assert.Equal(
            File.ReadAllBytes(Path.Combine(Source, "folder", "file.txt")),
            File.ReadAllBytes(Path.Combine(restored.RestoredPath, "Source", "folder", "file.txt")));
    }

    private static void Run(string program, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(program, arguments) { RedirectStandardError = true };
        startInfo.Environment["AGE_PASSPHRASE"] = Password;
        startInfo.Environment["PATH"] =
            Path.GetDirectoryName(OfficialAgeTheoryAttribute.AgePath) + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        using Process process = Process.Start(startInfo)!;
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, error);
    }
}
