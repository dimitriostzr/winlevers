using System.Text.Json;
using WinLevers.Core.Updates;

namespace WinLevers.Data.Updates;

/// <summary>Keeps the held updates in one small JSON file.</summary>
public sealed class JsonUpdateHoldStore : IUpdateHoldStore
{
    private readonly string _path;

    /// <summary>Creates a store over a file, which need not exist yet.</summary>
    public JsonUpdateHoldStore(string? path = null) => _path = path ?? DefaultPath;

    /// <summary>Where the holds go unless told otherwise.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "held-updates.json");

    /// <inheritdoc/>
    public IReadOnlySet<string> Load()
    {
        try
        {
            var keys = File.Exists(_path) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllBytes(_path)) : null;
            return new HashSet<string>(keys ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <inheritdoc/>
    public void Save(IReadOnlyCollection<string> keys)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(keys.Order(StringComparer.OrdinalIgnoreCase).ToList()));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing it loses only the holds.
        }
    }
}
