using System.Text.Json;

namespace LolOptimizer.Core.Logging;

public sealed record OperationEntry(
    DateTime TimestampUtc, string Module, string Action, string Detail, bool Success, long Bytes);

public interface IOperationLog
{
    void Write(OperationEntry entry);
    /// <summary>Guarda el detalle (una línea por ítem) de una operación grande, p. ej. la lista de archivos borrados.</summary>
    void WriteDetail(string name, IEnumerable<string> lines);
    IReadOnlyList<OperationEntry> ReadRecent(int max);
}

/// <summary>Registro de operaciones en archivos JSON Lines dentro de %LOCALAPPDATA%\LolOptimizer\logs.</summary>
public sealed class FileOperationLog : IOperationLog
{
    private readonly string _dir;
    private readonly object _lock = new();

    public FileOperationLog(string? directory = null)
    {
        _dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LolOptimizer", "logs");
        Directory.CreateDirectory(_dir);
    }

    public void Write(OperationEntry entry)
    {
        var file = Path.Combine(_dir, $"operations-{entry.TimestampUtc:yyyyMM}.jsonl");
        var line = JsonSerializer.Serialize(entry);
        lock (_lock) File.AppendAllText(file, line + Environment.NewLine);
    }

    public void WriteDetail(string name, IEnumerable<string> lines)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c));
        var file = Path.Combine(_dir, $"detail-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{safe}.txt");
        lock (_lock) File.WriteAllLines(file, lines);
    }

    public IReadOnlyList<OperationEntry> ReadRecent(int max)
    {
        var result = new List<OperationEntry>();
        var files = Directory.GetFiles(_dir, "operations-*.jsonl").OrderByDescending(f => f);
        foreach (var f in files)
        {
            string[] lines;
            lock (_lock) lines = File.ReadAllLines(f);
            for (int i = lines.Length - 1; i >= 0 && result.Count < max; i--)
            {
                try
                {
                    var e = JsonSerializer.Deserialize<OperationEntry>(lines[i]);
                    if (e != null) result.Add(e);
                }
                catch (JsonException) { /* línea dañada: se ignora */ }
            }
            if (result.Count >= max) break;
        }
        return result;
    }
}
