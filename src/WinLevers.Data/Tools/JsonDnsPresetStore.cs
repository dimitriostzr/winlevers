using System.Text.Json;
using WinLevers.Core.Tools;

namespace WinLevers.Data.Tools;

/// <summary>Keeps the user's own DNS configurations in one small JSON file.</summary>
public sealed class JsonDnsPresetStore : IDnsPresetStore
{
    private readonly string _path;

    /// <summary>Creates a store over a file, which need not exist yet.</summary>
    public JsonDnsPresetStore(string? path = null) => _path = path ?? DefaultPath;

    /// <summary>Where the configurations go unless told otherwise.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "dns-configurations.json");

    /// <inheritdoc/>
    public IReadOnlyList<DnsPreset> Load()
    {
        try
        {
            var saved = File.Exists(_path) ? JsonSerializer.Deserialize<List<Saved>>(File.ReadAllBytes(_path)) : null;
            return [.. (saved ?? []).Select(s => (s.Name, Servers: DnsServers.Decode(s.Servers))).Where(s => s.Servers is not null).Select(s => new DnsPreset(s.Name, "Your own configuration.", s.Servers!, IsCustom: true))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <inheritdoc/>
    public void Save(IReadOnlyList<DnsPreset> presets)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(presets.Select(p => new Saved(p.Name, p.Servers.Encode())).ToList()));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing it loses only the saved configurations.
        }
    }

    private sealed record Saved(string Name, string Servers);
}
