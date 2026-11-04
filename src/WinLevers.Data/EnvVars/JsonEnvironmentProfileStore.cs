using System.Text.Json;
using WinLevers.Core.EnvVars;

namespace WinLevers.Data.EnvVars;

/// <summary>Keeps environment profiles and the last-seen environment in two small JSON files.</summary>
public sealed class JsonEnvironmentProfileStore : IEnvironmentProfileStore
{
    private readonly string _profiles;
    private readonly string _seen;

    /// <summary>Creates a store over a folder, which need not exist yet.</summary>
    public JsonEnvironmentProfileStore(string? folder = null)
    {
        folder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinLevers");
        _profiles = Path.Combine(folder, "environment-profiles.json");
        _seen = Path.Combine(folder, "environment-seen.json");
    }

    /// <inheritdoc/>
    public IReadOnlyList<EnvironmentProfile> LoadProfiles() => Read<List<EnvironmentProfile>>(_profiles) ?? [];

    /// <inheritdoc/>
    public void SaveProfiles(IReadOnlyList<EnvironmentProfile> profiles) => Write(_profiles, profiles);

    /// <inheritdoc/>
    public EnvironmentSeen? LoadSeen() => Read<EnvironmentSeen>(_seen);

    /// <inheritdoc/>
    public void SaveSeen(EnvironmentSeen seen) => Write(_seen, seen);

    private static T? Read<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path)) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void Write<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing it loses only the profiles or the comparison.
        }
    }
}
