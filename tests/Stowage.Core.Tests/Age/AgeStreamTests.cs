using System.Text;
using Stowage.Core.Age;
using static Stowage.Core.Tests.Age.AgeTestHelper;

namespace Stowage.Core.Tests.Age;

public class AgeStreamTests
{
    private const int Chunk = 64 * 1024;
    private const int EncryptedChunk = Chunk + 16;

    public static TheoryData<int> BoundaryLengths => [0, 1, Chunk - 1, Chunk, Chunk + 1, 2 * Chunk, 3 * Chunk, 3 * Chunk + 1];

    public static TheoryData<int, bool, bool> BoundaryLengthsAndImplementations()
    {
        var data = new TheoryData<int, bool, bool>();
        foreach (int length in (int[])[0, 1, Chunk - 1, Chunk, Chunk + 1, 2 * Chunk, 3 * Chunk])
        {
            data.Add(length, false, false);
            data.Add(length, true, false);
            data.Add(length, false, true);
            data.Add(length, true, true);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(BoundaryLengthsAndImplementations))]
    public void RoundTripsWithEitherCipherImplementation(int length, bool encryptWithBouncyCastle, bool decryptWithBouncyCastle)
    {
        byte[] plaintext = RandomBytes(length);

        byte[] file = Encrypt(plaintext, implementation: Implementation(encryptWithBouncyCastle));

        Assert.Equal(plaintext, Decrypt(file, implementation: Implementation(decryptWithBouncyCastle)));
    }

    [Theory]
    [MemberData(nameof(BoundaryLengths))]
    public void PayloadHasExactlyTheExpectedNumberOfChunks(int length)
    {
        byte[] file = Encrypt(RandomBytes(length));

        int chunks = Math.Max(1, (length + Chunk - 1) / Chunk);
        Assert.Equal(16 + length + (chunks * 16), file.Length - PayloadOffset(file));
    }

    [Fact]
    public void ResultDoesNotDependOnSizeOfWritesAndReads()
    {
        byte[] plaintext = RandomBytes((2 * Chunk) + 777);
        using var output = new MemoryStream();
        using (var stream = new AgeEncryptStream(output, Password, FastWorkFactor, leaveOpen: true))
        {
            for (int position = 0; position < plaintext.Length; position += 1000)
            {
                stream.Write(plaintext, position, Math.Min(1000, plaintext.Length - position));
            }

            stream.Complete();
        }

        output.Position = 0;
        using var decrypted = new MemoryStream();
        using (var stream = new AgeDecryptStream(new TestStream(output) { MaxReadSize = 1 }, Password))
        {
            stream.CopyTo(decrypted, bufferSize: 333);
        }

        Assert.Equal(plaintext, decrypted.ToArray());
    }

    [Fact]
    public void EachFileUsesFreshRandomValues()
    {
        byte[] plaintext = RandomBytes(100);

        Assert.NotEqual(Encrypt(plaintext), Encrypt(plaintext));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(Chunk)]
    [InlineData((2 * Chunk) + 5)]
    public void DisposeWithoutCompleteLeavesInvalidFile(int length)
    {
        using var output = new MemoryStream();
        using (var stream = new AgeEncryptStream(output, Password, FastWorkFactor, leaveOpen: true))
        {
            stream.Write(RandomBytes(length));
        }

        var exception = Assert.Throws<AgeException>(() => Decrypt(output.ToArray()));
        Assert.Equal(AgeError.PayloadTruncated, exception.Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CanBeDisposedBeforeFirstChunk(bool bouncyCastle)
    {
        byte[] file = Encrypt(RandomBytes(10));

        new AgeEncryptStream(new MemoryStream(), Password, FastWorkFactor, Implementation(bouncyCastle)).Dispose();
        new AgeDecryptStream(new MemoryStream(file), Password, Implementation(bouncyCastle)).Dispose();
    }

    [Fact]
    public void CannotWriteAfterComplete()
    {
        using var stream = new AgeEncryptStream(new MemoryStream(), Password, FastWorkFactor);
        stream.Complete();

        Assert.Throws<InvalidOperationException>(() => stream.Write([1]));
        Assert.Throws<InvalidOperationException>(stream.Complete);
    }

    [Fact]
    public void CannotCompleteAfterFailedWrite()
    {
        var output = new TestStream(new MemoryStream())
        {
            BeforeWrite = (_, data) =>
            {
                if (data.Length > 1000)
                {
                    throw new IOException("Simulated failure.");
                }
            },
        };
        using var stream = new AgeEncryptStream(output, Password, FastWorkFactor);

        Assert.Throws<IOException>(() => stream.Write(RandomBytes(2 * Chunk)));
        Assert.Throws<InvalidOperationException>(stream.Complete);
    }

    [Fact]
    public void WrongPassphraseIsRejected()
    {
        byte[] file = Encrypt(RandomBytes(10));

        var exception = Assert.Throws<AgeException>(() => Decrypt(file, Password + "x"));
        Assert.Equal(AgeError.WrongPassphraseOrDamagedHeader, exception.Error);
    }

    [Fact]
    public void AcceptsPassphraseInAnyUnicodeForm()
    {
        const string text = "příliš žluťoučký kůň";
        byte[] plaintext = RandomBytes(10);

        byte[] file = Encrypt(plaintext, text.Normalize(NormalizationForm.FormD));

        Assert.Equal(plaintext, Decrypt(file, text.Normalize(NormalizationForm.FormC)));
        Assert.Equal(plaintext, Decrypt(file, text.Normalize(NormalizationForm.FormD)));
    }

    [Fact]
    public void OpensFileOfAnotherToolThatDoesNotNormalizePassphrase()
    {
        string decomposed = "heslo se žlutým koněm".Normalize(NormalizationForm.FormD);
        byte[] fileKey = RandomBytes(16);
        AgeStanza stanza = ScryptRecipient.Wrap(fileKey, Encoding.UTF8.GetBytes(decomposed), FastWorkFactor, ChaChaPolyImplementation.Automatic);

        byte[] unwrapped = ScryptRecipient.Unwrap([stanza], Passphrase.ForDecryption(decomposed), ChaChaPolyImplementation.Automatic);

        Assert.Equal(fileKey, unwrapped);
    }

    [Fact]
    public void RejectsWorkFactorAboveLimitWithoutComputingIt()
    {
        string file = Encoding.Latin1.GetString(Encrypt(RandomBytes(10)));
        int position = file.IndexOf($" {FastWorkFactor}\n", StringComparison.Ordinal);
        byte[] forged = Encoding.Latin1.GetBytes(file[..position] + " 21" + file[(position + 2)..]);

        var exception = Assert.Throws<AgeException>(() => Decrypt(forged));
        Assert.Equal(AgeError.WorkFactorTooHigh, exception.Error);
    }

    [Fact]
    public void EveryDamagedByteIsDetected()
    {
        byte[] file = Encrypt(RandomBytes(200));

        for (int position = 0; position < file.Length; position++)
        {
            byte[] damaged = [.. file];
            damaged[position] ^= 0x01;

            Assert.Throws<AgeException>(() => Decrypt(damaged));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void DamageInEachChunkIsDetected(int chunk)
    {
        byte[] file = Encrypt(RandomBytes((2 * Chunk) + 100));
        file[PayloadOffset(file) + 16 + (chunk * EncryptedChunk) + 50] ^= 0x80;

        var exception = Assert.Throws<AgeException>(() => Decrypt(file));
        Assert.Equal(AgeError.PayloadCorrupted, exception.Error);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(Chunk)]
    public void EveryTruncationOfSmallFileIsDetected(int length)
    {
        byte[] file = Encrypt(RandomBytes(length));
        int step = length > 1000 ? 997 : 1;

        for (int size = 0; size < file.Length; size += step)
        {
            Assert.Throws<AgeException>(() => Decrypt(file[..size]));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TruncationAtChunkBoundaryIsDetected(int remainingChunks)
    {
        byte[] file = Encrypt(RandomBytes(3 * Chunk));
        byte[] truncated = file[..(PayloadOffset(file) + 16 + (remainingChunks * EncryptedChunk))];

        var exception = Assert.Throws<AgeException>(() => Decrypt(truncated));
        Assert.Equal(AgeError.PayloadTruncated, exception.Error);
    }

    [Fact]
    public void SwappedChunksAreDetected()
    {
        byte[] file = Encrypt(RandomBytes(3 * Chunk));
        int first = PayloadOffset(file) + 16;
        byte[] chunk = file[first..(first + EncryptedChunk)];
        file.AsSpan(first + EncryptedChunk, EncryptedChunk).CopyTo(file.AsSpan(first));
        chunk.CopyTo(file.AsSpan(first + EncryptedChunk));

        var exception = Assert.Throws<AgeException>(() => Decrypt(file));
        Assert.Equal(AgeError.PayloadCorrupted, exception.Error);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 1)]
    [InlineData(100, 2 * Chunk)]
    [InlineData(Chunk, 1)]
    [InlineData(Chunk, 100)]
    [InlineData(2 * Chunk, 2 * Chunk)]
    public void ExtraDataAreDetected(int length, int extra)
    {
        byte[] file = Encrypt(RandomBytes(length));

        Assert.Throws<AgeException>(() => Decrypt([.. file, .. RandomBytes(extra)]));
    }

    [Fact]
    public void FailureIsReportedAgainOnNextRead()
    {
        byte[] file = Encrypt(RandomBytes(100));
        file[^1] ^= 1;
        using var stream = new AgeDecryptStream(new MemoryStream(file), Password);

        Assert.Throws<AgeException>(() => stream.ReadByte());
        Assert.Throws<AgeException>(() => stream.ReadByte());
    }

    private static ChaChaPolyImplementation Implementation(bool bouncyCastle) =>
        bouncyCastle ? ChaChaPolyImplementation.BouncyCastle : ChaChaPolyImplementation.OperatingSystem;
}
