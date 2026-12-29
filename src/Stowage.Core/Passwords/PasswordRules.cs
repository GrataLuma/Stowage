using System.Security.Cryptography;

namespace Stowage.Core.Passwords;

/// <summary>Requirements for passwords of new backups, and a generator of strong ones.</summary>
public static class PasswordRules
{
    public const int MinimumLength = 12;

    /// <summary>Seven words out of 2048 give 77 bits, which cannot be guessed even offline.</summary>
    public const int GeneratedWordCount = 7;

    private static readonly Lazy<string[]> Words = new(LoadWords);

    public static bool IsLongEnough(string password) => password.Length >= MinimumLength;

    /// <summary>Random English words, easy to write down and to type. The first four letters of each are unique.</summary>
    public static string Generate() => string.Join(
        '-',
        Enumerable.Range(0, GeneratedWordCount).Select(_ => Words.Value[RandomNumberGenerator.GetInt32(Words.Value.Length)]));

    internal static string[] LoadWords()
    {
        using Stream stream = typeof(PasswordRules).Assembly.GetManifestResourceStream("Stowage.Core.Passwords.bip39-english.txt")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
