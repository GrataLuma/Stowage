using System.Formats.Tar;
using System.Text;
using Stowage.Core.Backup;

namespace Stowage.Core.Tests.Backup;

public class DamagedTarTests : BackupTestBase
{
    [Fact]
    public async Task RandomlyDamagedTarNeverEscapesOrCrashes()
    {
        // The encryption normally prevents this, but whoever knows the password can encrypt anything.
        using var tar = new MemoryStream();
        using (var writer = new TarWriter(tar, TarEntryFormat.Pax, leaveOpen: true))
        {
            writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "folder/"));
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "folder/file.bin") { DataStream = new MemoryStream(Bytes(700)) });
        }

        var random = new Random(12345);
        for (int round = 0; round < 300; round++)
        {
            byte[] damaged = tar.ToArray();
            for (int change = 0; change < 3; change++)
            {
                damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            }

            FixChecksums(damaged);
            WriteOutput(stream => stream.Write(damaged));
            try
            {
                RestoreResult restored = await Restore();
                Directory.Delete(restored.RestoredPath, recursive: true);
            }
            catch (BackupException)
            {
            }

            AssertNothingRestored();
        }
    }

    /// <summary>Makes damaged headers valid again, so that the damage gets past the first check.</summary>
    private static void FixChecksums(byte[] tar)
    {
        for (int offset = 0; offset + 512 <= tar.Length; offset += 512)
        {
            Span<byte> block = tar.AsSpan(offset, 512);
            if (!block.Slice(257, 5).SequenceEqual("ustar"u8))
            {
                continue;
            }

            block.Slice(148, 8).Fill((byte)' ');
            int sum = 0;
            foreach (byte value in block)
            {
                sum += value;
            }

            Encoding.ASCII.GetBytes(Convert.ToString(sum, 8).PadLeft(6, '0') + "\0 ").CopyTo(block.Slice(148, 8));
        }
    }
}
