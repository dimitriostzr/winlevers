using System.Text.Json;
using WinLevers.Core.Firewall;

namespace WinLevers.Data.Firewall;

/// <summary>Keeps the user's "keep it offline" programs in one small JSON file.</summary>
public sealed class JsonBlockedProgramStore : IBlockedProgramStore
{
    private readonly string _path;

    /// <summary>Creates a store over a file, which need not exist yet.</summary>
    public JsonBlockedProgramStore(string? path = null) => _path = path ?? DefaultPath;

    /// <summary>Where the list goes unless told otherwise.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "firewall-programs.json");

    /// <inheritdoc/>
    public IReadOnlyList<BlockedProgram> Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<List<BlockedProgram>>(File.ReadAllBytes(_path)) ?? []
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <inheritdoc/>
    public void Save(IReadOnlyList<BlockedProgram> programs)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(programs));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing it loses only the page's entries; the rules stay in the firewall.
        }
    }
}
