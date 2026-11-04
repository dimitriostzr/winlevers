using System.Text.Json;
using WinLevers.Core.Programs;

namespace WinLevers.Data.Programs;

/// <summary>Keeps the default apps as last seen in one small JSON file.</summary>
public sealed class JsonDefaultAppsSeenStore(string? path = null) : IDefaultAppsSeenStore
{
    private readonly string _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinLevers", "default-apps-seen.json");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string>? Load()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(_path)) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public void Save(IReadOnlyDictionary<string, string> seen)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(_path, JsonSerializer.SerializeToUtf8Bytes(seen));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing it loses only the comparison.
        }
    }
}
