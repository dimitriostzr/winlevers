using System.Text.Json;
using WinLevers.Core.Devices;

namespace WinLevers.Data.Devices;

/// <summary>Keeps each area's last check time in one small JSON file.</summary>
public sealed class JsonLastCheckStore : ILastCheckStore
{
    private readonly string _path;

    /// <summary>Creates a store over a file, which need not exist yet.</summary>
    public JsonLastCheckStore(string? path = null) => _path = path ?? DefaultPath;

    /// <summary>Where the times go unless told otherwise.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "last-checks.json");

    /// <inheritdoc/>
    public DateTimeOffset? Get(string area) => Load().TryGetValue(area, out var at) ? at : null;

    /// <inheritdoc/>
    public void Set(string area, DateTimeOffset at)
    {
        var all = Load();
        all[area] = at;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(all));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing it loses only the "new" marks.
        }
    }

    private Dictionary<string, DateTimeOffset> Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(File.ReadAllBytes(_path)) ?? []
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
