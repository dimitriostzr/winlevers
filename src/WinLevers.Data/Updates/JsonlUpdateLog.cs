using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinLevers.Core.Updates;

namespace WinLevers.Data.Updates;

/// <summary>Keeps the update log as one JSON line per update, appended as each finishes.</summary>
/// <remarks>
/// Appended, never rewritten, so an entry once written survives whatever
/// happens to the next. A line cut off part way is skipped when read.
/// </remarks>
public sealed class JsonlUpdateLog : IUpdateLog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;

    /// <summary>Creates a log over a file, which need not exist yet.</summary>
    public JsonlUpdateLog(string? path = null) => _path = path ?? DefaultPath;

    /// <summary>Where the log goes unless told otherwise.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "update-log.jsonl");

    /// <inheritdoc/>
    public void Append(UpdateLogEntry entry)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.AppendAllText(_path, JsonSerializer.Serialize(entry, Options) + "\n", new UTF8Encoding(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Losing it loses only the record; the update itself happened or did not.
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<UpdateLogEntry> Read()
    {
        var entries = new List<UpdateLogEntry>();

        try
        {
            if (!File.Exists(_path))
            {
                return entries;
            }

            foreach (var line in File.ReadAllLines(_path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    if (JsonSerializer.Deserialize<UpdateLogEntry>(line, Options) is { } entry)
                    {
                        entries.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    // A line cut off by a crash mid-write; the rest still count.
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Whatever was read so far.
        }

        return entries;
    }
}
