using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Stowage.Core.Age;

namespace Stowage.Core.Tests.Age;

/// <summary>Official age test vectors, see TestData/README.md.</summary>
public class AgeVectorTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "TestData", "age-cctv");

    public static TheoryData<string> VectorNames =>
        [.. Directory.EnumerateFiles(Folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    [Fact]
    public void AllVectorsArePresent()
    {
        // Guards against the theory below silently running with an incomplete set.
        Assert.Equal(78, VectorNames.Count);
    }

    [Theory]
    [MemberData(nameof(VectorNames))]
    public void BehavesAsExpected(string name)
    {
        foreach (var implementation in (ChaChaPolyImplementation[])[ChaChaPolyImplementation.OperatingSystem, ChaChaPolyImplementation.BouncyCastle])
        {
            Vector vector = Vector.Load(Path.Combine(Folder, name));
            using var plaintext = new MemoryStream();

            string outcome = Decrypt(vector, implementation, plaintext);

            Assert.Equal(vector.Expect, outcome);
            if (vector.PayloadHash is not null)
            {
                // Also checks what was released before a payload failure.
                Assert.Equal(vector.PayloadHash, Convert.ToHexStringLower(SHA256.HashData(plaintext.ToArray())));
            }
        }
    }

    private static string Decrypt(Vector vector, ChaChaPolyImplementation implementation, Stream plaintext)
    {
        AgeDecryptStream stream;
        try
        {
            var source = new MemoryStream(vector.File);
            stream = vector.Passphrase is not null
                ? new AgeDecryptStream(source, vector.Passphrase, implementation)
                : new AgeDecryptStream(source, _ => vector.FileKey, implementation);
        }
        catch (AgeException exception)
        {
            return exception.Error switch
            {
                AgeError.WrongPassphraseOrDamagedHeader or AgeError.NotPassphraseEncrypted => "no match",
                AgeError.HeaderAuthenticationFailed => "HMAC failure",
                _ => "header failure",
            };
        }

        using (stream)
        {
            try
            {
                stream.CopyTo(plaintext);
                return "success";
            }
            catch (AgeException)
            {
                return "payload failure";
            }
        }
    }

    private sealed record Vector(string Expect, string? PayloadHash, string? Passphrase, byte[] FileKey, byte[] File)
    {
        public static Vector Load(string path)
        {
            byte[] content = System.IO.File.ReadAllBytes(path);
            int separator = content.AsSpan().IndexOf("\n\n"u8);
            ILookup<string, string> fields = Encoding.UTF8.GetString(content, 0, separator)
                .Split('\n')
                .Select(line => line.Split(": ", 2))
                .ToLookup(parts => parts[0], parts => parts[1]);

            byte[] file = content[(separator + 2)..];
            if (fields["compressed"].Any())
            {
                using var zlib = new ZLibStream(new MemoryStream(file), CompressionMode.Decompress);
                using var decompressed = new MemoryStream();
                zlib.CopyTo(decompressed);
                file = decompressed.ToArray();
            }

            return new Vector(
                fields["expect"].Single(),
                fields["payload"].SingleOrDefault(),
                fields["passphrase"].FirstOrDefault(),
                Convert.FromHexString(fields["file key"].Single()),
                file);
        }
    }
}
