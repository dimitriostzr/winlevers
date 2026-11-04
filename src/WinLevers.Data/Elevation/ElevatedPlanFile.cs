using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Settings;
using WinLevers.Data.Json;

namespace WinLevers.Data.Elevation;

/// <summary>The files the app and its administrator helper pass between them.</summary>
/// <remarks>
/// The app writes the ops it wants made into a plan file and puts the file's
/// SHA-256 on the helper's command line. The helper hashes the bytes it read
/// and refuses a mismatch, so a plan changed after the user approved it,
/// between the preview and the UAC prompt, is never applied. The helper
/// answers in an outcomes file, one JSON line per op, flushed as each op lands,
/// so a helper that stops part way still leaves an account of what it did.
/// </remarks>
public static class ElevatedPlanFile
{
    /// <summary>The command-line switch that turns the app into the helper.</summary>
    public const string Flag = "--elevated-apply";

    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Where the helper's per-op answers go.</summary>
    public static string OutcomesPath(string planPath) => planPath + ".outcomes.jsonl";

    /// <summary>Where the helper says why it refused the whole plan.</summary>
    public static string ErrorPath(string planPath) => planPath + ".error.txt";

    /// <summary>Writes a plan and returns its path and hash.</summary>
    public static (string Path, string Sha256) Write(IReadOnlyList<WriteOp> ops, string directory)
    {
        Directory.CreateDirectory(directory);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(ops.Select(OpDto.From).ToList(), Options);
        var path = Path.Combine(directory, $"plan-{Guid.NewGuid():n}.json");

        File.WriteAllBytes(path, bytes);

        return (path, Hash(bytes));
    }

    /// <summary>Reads a plan, refusing one whose bytes do not match the approved hash.</summary>
    /// <exception cref="InvalidDataException">The file was changed, or is not a plan.</exception>
    public static IReadOnlyList<WriteOp> Read(string path, string expectedSha256)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream, expectedSha256);
    }

    /// <summary>Reads a plan from an open file, refusing one whose bytes do not match the approved hash.</summary>
    /// <exception cref="InvalidDataException">The file was changed, or is not a plan.</exception>
    public static IReadOnlyList<WriteOp> Read(Stream stream, string expectedSha256)
    {
        // Read once and parse what was hashed. Hashing the file and then
        // reading it again would leave a window to swap it in between.
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        var bytes = copy.ToArray();

        if (!string.Equals(Hash(bytes), expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The planned changes were modified after they were approved. Nothing was written.");
        }

        try
        {
            var dtos = JsonSerializer.Deserialize<List<OpDto>>(bytes, Options)
                       ?? throw new InvalidDataException("The planned changes are empty.");

            return [.. dtos.Select(dto => dto.ToOp())];
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The planned changes could not be read.", exception);
        }
    }

    /// <summary>Opens the outcomes file for the helper, refusing one that already exists.</summary>
    /// <remarks>
    /// CreateNew, because the helper runs as an administrator in a folder the
    /// user can write to. Appending to a file someone placed there first, or a
    /// link to somewhere else, would let an unelevated process choose where an
    /// elevated one writes.
    /// </remarks>
    public static StreamWriter CreateOutcomes(string planPath) =>
        new(new FileStream(OutcomesPath(planPath), FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));

    /// <summary>Appends one op's outcome and flushes it to disk.</summary>
    public static void Append(StreamWriter writer, OpOutcome outcome)
    {
        writer.WriteLine(JsonSerializer.Serialize(OutcomeDto.From(outcome), Options));
        writer.Flush();
        ((FileStream)writer.BaseStream).Flush(flushToDisk: true);
    }

    /// <summary>The outcomes the helper recorded, in op order; empty if it recorded none.</summary>
    /// <remarks>A last line cut off by the helper stopping mid-write is ignored, not guessed at.</remarks>
    public static IReadOnlyList<OpOutcome> ReadOutcomes(string planPath)
    {
        var path = OutcomesPath(planPath);

        if (!File.Exists(path))
        {
            return [];
        }

        var outcomes = new List<OpOutcome>();

        foreach (var line in File.ReadAllLines(path))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                if (JsonSerializer.Deserialize<OutcomeDto>(line, Options) is { } dto)
                {
                    outcomes.Add(dto.ToOutcome());
                }
            }
            catch (JsonException)
            {
                break;
            }
        }

        return outcomes;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private sealed record OpDto(
        string LeverId,
        string AppKey,
        string AppDisplayName,
        LeverScope Scope,
        string Target,
        SettingStore Store,
        string Path,
        string Name,
        ValueDto? Old,
        ValueDto? New,
        bool? RequireUnchanged = null)
    {
        // Left out of the file when off, so a plan of lever ops reads exactly
        // as it did before the flag existed.
        public static OpDto From(WriteOp op) => new(
            op.LeverId, op.AppKey.Value, op.AppDisplayName, op.Scope, op.Target,
            op.Address.Store, op.Address.Path, op.Address.Name,
            ValueDto.From(op.OldValue), ValueDto.From(op.NewValue),
            op.RequireUnchanged ? true : null);

        public WriteOp ToOp() => new(
            LeverId, new AppKey(AppKey), AppDisplayName, Scope, Target,
            new SettingAddress(Store, Path, Name),
            Old?.ToValue(), New?.ToValue())
        {
            RequireUnchanged = RequireUnchanged == true,
        };
    }

    private sealed record OutcomeDto(ChangeStatus Status, ValueDto? Replaced, string? Reason)
    {
        public static OutcomeDto From(OpOutcome outcome) =>
            new(outcome.Status, ValueDto.From(outcome.ReplacedValue), outcome.FailureReason);

        public OpOutcome ToOutcome() => new(Status, Replaced?.ToValue(), Reason);
    }
}
