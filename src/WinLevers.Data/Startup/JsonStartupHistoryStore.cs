using System.Text.Json;
using System.Text.Json.Serialization;
using WinLevers.Core.Startup;

namespace WinLevers.Data.Startup;

/// <summary>Keeps the startup history as one JSON file.</summary>
/// <remarks>
/// A file of its own rather than the journal: it records what was seen, not
/// what WinLevers changed, and a damaged one costs only the "new" marks, so
/// it is read leniently and rewritten whole.
/// </remarks>
public sealed class JsonStartupHistoryStore : IStartupHistoryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    /// <summary>Creates a store over a file, which need not exist yet.</summary>
    public JsonStartupHistoryStore(string? path = null) => _path = path ?? DefaultPath;

    /// <summary>Where the history goes unless told otherwise.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "startup-history.json");

    /// <inheritdoc/>
    public StartupHistory Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return StartupHistory.Empty;
            }

            var dto = JsonSerializer.Deserialize<HistoryDto>(File.ReadAllBytes(_path), Options);

            return dto is null
                ? StartupHistory.Empty
                : new StartupHistory(dto.LastCheckUtc, dto.Items ?? new Dictionary<string, SeenItem>());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return StartupHistory.Empty;
        }
    }

    /// <inheritdoc/>
    public void Save(StartupHistory history)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

            // Written beside and moved over, so a crash mid-write leaves the
            // old history rather than half of a new one.
            var temporary = _path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(
                new HistoryDto(history.LastCheckUtc, new Dictionary<string, SeenItem>(history.Items)), Options));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing the history loses the "new" marks, nothing else.
        }
    }

    private sealed record HistoryDto(DateTimeOffset? LastCheckUtc, Dictionary<string, SeenItem>? Items);
}
