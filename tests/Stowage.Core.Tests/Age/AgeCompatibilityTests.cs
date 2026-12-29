using System.Diagnostics;
using Stowage.Core.Age;
using static Stowage.Core.Tests.Age.AgeTestHelper;

namespace Stowage.Core.Tests.Age;

/// <summary>Exchanges files with the official age tool in both directions, with the real work factor.</summary>
public sealed class AgeCompatibilityTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stowage-tests-").FullName;

    public static TheoryData<int, string, bool> Cases => new()
    {
        { 0, Password, false },
        { 65536, Password, false },
        { 65537, "příliš žluťoučký kůň 🐎", false },
        { 1_000_000, Password, false },
        { 1_000_000, Password, true },
    };

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [OfficialAgeTheory]
    [MemberData(nameof(Cases))]
    public void OfficialAgeOpensOurFile(int length, string password, bool bouncyCastle)
    {
        byte[] plaintext = RandomBytes(length);
        string file = Path.Combine(_folder, "ours.age");
        using (var stream = new AgeEncryptStream(File.Create(file), password, ScryptRecipient.DefaultWorkFactor, Implementation(bouncyCastle)))
        {
            stream.Write(plaintext);
            stream.Complete();
        }

        string output = Path.Combine(_folder, "decrypted");
        RunAge(password, "-d", "-j", "batchpass", "-o", output, file);

        Assert.Equal(plaintext, File.ReadAllBytes(output));
    }

    [OfficialAgeTheory]
    [MemberData(nameof(Cases))]
    public void WeOpenFileOfOfficialAge(int length, string password, bool bouncyCastle)
    {
        byte[] plaintext = RandomBytes(length);
        string input = Path.Combine(_folder, "input");
        File.WriteAllBytes(input, plaintext);
        string file = Path.Combine(_folder, "theirs.age");
        RunAge(password, "-e", "-j", "batchpass", "-o", file, input);

        Assert.Equal(plaintext, Decrypt(File.ReadAllBytes(file), password, Implementation(bouncyCastle)));
    }

    private static ChaChaPolyImplementation Implementation(bool bouncyCastle) =>
        bouncyCastle ? ChaChaPolyImplementation.BouncyCastle : ChaChaPolyImplementation.Automatic;

    private static void RunAge(string password, params string[] arguments)
    {
        string age = OfficialAgeTheoryAttribute.AgePath!;
        var startInfo = new ProcessStartInfo(age, arguments) { RedirectStandardError = true };
        startInfo.Environment["AGE_PASSPHRASE"] = password;
        startInfo.Environment["PATH"] =
            Path.GetDirectoryName(age) + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        using Process process = Process.Start(startInfo)!;
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, error);
    }
}

/// <summary>Skips the test when the official tool is not in tools/age.</summary>
public sealed class OfficialAgeTheoryAttribute : TheoryAttribute
{
    public OfficialAgeTheoryAttribute()
    {
        if (AgePath is null)
        {
            Skip = "Put age and age-plugin-batchpass from https://github.com/FiloSottile/age/releases into tools/age.";
        }
    }

    internal static string? AgePath { get; } = FindAge();

    private static string? FindAge()
    {
        string name = OperatingSystem.IsWindows() ? "age.exe" : "age";
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string candidate = Path.Combine(folder.FullName, "tools", "age", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
