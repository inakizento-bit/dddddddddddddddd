namespace LolOptimizer.Core.Cleaning;

/// <param name="Root">Carpeta raíz permitida. Solo se borra contenido estrictamente dentro de ella.</param>
/// <param name="MinAgeDays">Solo archivos sin modificar hace al menos estos días.</param>
/// <param name="Extensions">Si no es null, solo estas extensiones (ej. ".log").</param>
public sealed record CleanTarget(string Root, int MinAgeDays = 1, bool Recursive = true, string[]? Extensions = null);

public sealed record CleanCategory(
    string Id, string Name, string Description, bool SelectedByDefault,
    IReadOnlyList<CleanTarget> Targets, bool IsRecycleBin = false);

public sealed record FileEntry(string Path, long Size, string Root);

public sealed class CategoryScan
{
    public required CleanCategory Category { get; init; }
    public List<FileEntry> Files { get; } = new();
    public long RecycleBinItems { get; set; }
    public long TotalBytes { get; set; }
    public long ItemCount => Category.IsRecycleBin ? RecycleBinItems : Files.Count;
}

public sealed class ScanReport
{
    public List<CategoryScan> Categories { get; } = new();
    public long TotalBytes => Categories.Sum(c => c.TotalBytes);
}

public sealed record CleanReport(long BytesFreed, int FilesDeleted, int FilesSkipped, bool DryRun);
