using System.IO;
using System.Text.Json;

namespace Stowage.App.Infrastructure;

/// <summary>What the application remembers. Never anything about passwords or backups.</summary>
public sealed class AppSettings
{
    private readonly string _path;
    private Content _content;

    private sealed record Content(string? Language = null);

    public AppSettings(string path)
    {
        _path = path;
        _content = Load(path);
    }

    public static AppSettings ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Stowage", "settings.json"));

    /// <summary>Culture name of the selected language, or null for the language of Windows.</summary>
    public string? Language
    {
        get => _content.Language;
        set => Save(_content with { Language = value });
    }

    private static Content Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<Content>(File.ReadAllText(path)) ?? new Content();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // Going back to the defaults does no harm.
            return new Content();
        }
    }

    private void Save(Content content)
    {
        _content = content;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(content));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The settings stay valid until the application is closed.
        }
    }
}
