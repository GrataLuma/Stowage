using System.Security.Cryptography;
using System.Text;

namespace Stowage.Core.Age;

/// <param name="Type">The first argument, for example "scrypt".</param>
/// <param name="Arguments">Arguments after the type.</param>
internal sealed record AgeStanza(string Type, IReadOnlyList<string> Arguments, byte[] Body);

/// <summary>The textual header of an age v1 file.</summary>
internal sealed class AgeHeader
{
    private const string VersionLine = "age-encryption.org/v1";
    private const string StanzaPrefix = "-> ";
    private const string EndMark = "---";
    private const int BodyColumns = 64;
    private const int MacSize = 32;

    // Real headers have hundreds of bytes. The limit keeps a hostile file from filling up memory.
    private const int MaxHeaderSize = 64 * 1024;

    private readonly byte[] _authenticatedBytes;
    private readonly byte[] _mac;

    private AgeHeader(IReadOnlyList<AgeStanza> stanzas, byte[] authenticatedBytes, byte[] mac)
    {
        Stanzas = stanzas;
        _authenticatedBytes = authenticatedBytes;
        _mac = mac;
    }

    public IReadOnlyList<AgeStanza> Stanzas { get; }

    /// <summary>Reads exactly the header, so the source is left at the first byte of the payload.</summary>
    public static AgeHeader Parse(Stream source)
    {
        var reader = new LineReader(source);
        if (reader.ReadLine() != VersionLine)
        {
            throw Invalid("The file is not an age v1 file.");
        }

        var stanzas = new List<AgeStanza>();
        string line = reader.ReadLine();
        while (line.StartsWith(StanzaPrefix, StringComparison.Ordinal))
        {
            string[] arguments = line[StanzaPrefix.Length..].Split(' ');
            if (arguments.Any(argument => argument.Length == 0))
            {
                throw Invalid("A recipient stanza has an empty argument.");
            }

            stanzas.Add(new AgeStanza(arguments[0], arguments[1..], ReadBody(reader)));
            line = reader.ReadLine();
        }

        if (stanzas.Count == 0)
        {
            throw Invalid("The header has no recipient stanza.");
        }

        if (!line.StartsWith(EndMark + " ", StringComparison.Ordinal)
            || !Base64Unpadded.TryDecode(line[(EndMark.Length + 1)..], out byte[] mac)
            || mac.Length != MacSize)
        {
            throw Invalid("The header does not end with a valid authentication code.");
        }

        // The code covers the bytes as they were read, up to and including the end mark.
        int trailer = line.Length - EndMark.Length + 1;
        return new AgeHeader(stanzas, reader.ConsumedBytes[..^trailer], mac);
    }

    public bool VerifyMac(ReadOnlySpan<byte> fileKey) =>
        CryptographicOperations.FixedTimeEquals(ComputeMac(fileKey, _authenticatedBytes), _mac);

    public static byte[] Serialize(AgeStanza stanza, ReadOnlySpan<byte> fileKey)
    {
        var text = new StringBuilder();
        text.Append(VersionLine).Append('\n');
        text.Append(StanzaPrefix).AppendJoin(' ', [stanza.Type, .. stanza.Arguments]).Append('\n');

        // The body must end with a line shorter than the full width, even if that line is empty.
        string body = Base64Unpadded.Encode(stanza.Body);
        int position = 0;
        while (body.Length - position >= BodyColumns)
        {
            text.Append(body, position, BodyColumns).Append('\n');
            position += BodyColumns;
        }

        text.Append(body, position, body.Length - position).Append('\n');
        text.Append(EndMark);

        byte[] mac = ComputeMac(fileKey, Encoding.ASCII.GetBytes(text.ToString()));
        text.Append(' ').Append(Base64Unpadded.Encode(mac)).Append('\n');
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] ComputeMac(ReadOnlySpan<byte> fileKey, ReadOnlySpan<byte> authenticatedBytes)
    {
        Span<byte> key = stackalloc byte[MacSize];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, fileKey, key, salt: [], info: "header"u8);
        byte[] mac = HMACSHA256.HashData(key, authenticatedBytes);
        CryptographicOperations.ZeroMemory(key);
        return mac;
    }

    private static byte[] ReadBody(LineReader reader)
    {
        var body = new List<byte>();
        while (true)
        {
            string line = reader.ReadLine();
            if (line.Length > BodyColumns || !Base64Unpadded.TryDecode(line, out byte[] part))
            {
                throw Invalid("A recipient stanza has a malformed body.");
            }

            body.AddRange(part);
            if (line.Length < BodyColumns)
            {
                return [.. body];
            }
        }
    }

    private static AgeException Invalid(string message) => new(AgeError.InvalidHeader, message);

    private sealed class LineReader(Stream source)
    {
        private readonly List<byte> _consumed = [];

        public byte[] ConsumedBytes => [.. _consumed];

        public string ReadLine()
        {
            var line = new StringBuilder();
            while (true)
            {
                int value = source.ReadByte();
                if (value < 0)
                {
                    throw Invalid("The file ends inside its header.");
                }

                _consumed.Add((byte)value);
                if (value == '\n')
                {
                    return line.ToString();
                }

                // Every valid header character is printable ASCII, so this also rejects CRLF line endings.
                if (value is < 0x20 or > 0x7E)
                {
                    throw Invalid("The header contains an invalid character.");
                }

                if (_consumed.Count >= MaxHeaderSize)
                {
                    throw Invalid("The header is too long.");
                }

                line.Append((char)value);
            }
        }
    }
}
