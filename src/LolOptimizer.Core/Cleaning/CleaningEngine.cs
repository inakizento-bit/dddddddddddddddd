using LolOptimizer.Core.Logging;

namespace LolOptimizer.Core.Cleaning;

public sealed class CleaningEngine
{
    private readonly IOperationLog _log;
    private readonly IPathGuard _guard;
    private readonly IRecycleBin _recycleBin;

    public CleaningEngine(IOperationLog log, IPathGuard guard, IRecycleBin recycleBin)
    {
        _log = log; _guard = guard; _recycleBin = recycleBin;
    }

    /// <summary>Analiza sin borrar nada. Calcula cuánto espacio se puede recuperar por categoría.</summary>
    public Task<ScanReport> ScanAsync(IEnumerable<CleanCategory> categories,
        IProgress<string>? progress = null, CancellationToken ct = default)
        => Task.Run(() =>
        {
            var report = new ScanReport();
            foreach (var cat in categories)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"Analizando: {cat.Name}");
                var scan = new CategoryScan { Category = cat };

                if (cat.IsRecycleBin)
                {
                    var (bytes, items) = _recycleBin.Query();
                    scan.TotalBytes = bytes; scan.RecycleBinItems = items;
                }
                else
                {
                    foreach (var target in cat.Targets) ScanTarget(scan, target, ct);
                    scan.TotalBytes = scan.Files.Sum(f => f.Size);
                }
                report.Categories.Add(scan);
            }
            _log.Write(new OperationEntry(DateTime.UtcNow, "Limpieza", "Análisis",
                $"{report.Categories.Count} categorías analizadas", true, report.TotalBytes));
            return report;
        }, ct);

    private void ScanTarget(CategoryScan scan, CleanTarget target, CancellationToken ct)
    {
        try
        {
            if (!Directory.Exists(target.Root)) return;
            var opts = new EnumerationOptions
            {
                RecurseSubdirectories = target.Recursive,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint, // no seguir enlaces
            };
            var cutoff = DateTime.UtcNow.AddDays(-target.MinAgeDays);
            foreach (var file in new DirectoryInfo(target.Root).EnumerateFiles("*", opts))
            {
                ct.ThrowIfCancellationRequested();
                if (target.Extensions != null &&
                    !target.Extensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase)) continue;
                if (file.LastWriteTimeUtc > cutoff) continue;
                if (!_guard.IsDeletable(file.FullName, target.Root)) continue;
                scan.Files.Add(new FileEntry(file.FullName, file.Length, target.Root));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Write(new OperationEntry(DateTime.UtcNow, "Limpieza", "Análisis",
                $"No se pudo leer {target.Root}: {ex.Message}", false, 0));
        }
    }

    /// <summary>Borra solo lo analizado en las categorías indicadas. Con dryRun=true no borra nada.</summary>
    public Task<CleanReport> CleanAsync(ScanReport scan, IReadOnlyCollection<string> categoryIds, bool dryRun,
        IProgress<string>? progress = null, CancellationToken ct = default)
        => Task.Run(() =>
        {
            long freed = 0; int deleted = 0, skipped = 0;
            foreach (var cs in scan.Categories.Where(c => categoryIds.Contains(c.Category.Id)))
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"{(dryRun ? "Simulando" : "Limpiando")}: {cs.Category.Name}");

                if (cs.Category.IsRecycleBin)
                {
                    bool ok = dryRun || _recycleBin.Empty();
                    if (ok) { freed += cs.TotalBytes; deleted += (int)cs.RecycleBinItems; } else skipped++;
                    _log.Write(new OperationEntry(DateTime.UtcNow, "Limpieza",
                        dryRun ? "Simulación" : "Vaciar papelera", cs.Category.Name, ok, ok ? cs.TotalBytes : 0));
                    continue;
                }

                long catFreed = 0; int catDeleted = 0, catSkipped = 0;
                var detail = new List<string>();
                foreach (var f in cs.Files)
                {
                    ct.ThrowIfCancellationRequested();
                    // Se vuelve a validar justo antes de borrar.
                    if (!_guard.IsDeletable(f.Path, f.Root)) { catSkipped++; continue; }
                    if (dryRun) { catFreed += f.Size; catDeleted++; continue; }
                    try
                    {
                        var attrs = File.GetAttributes(f.Path);
                        if ((attrs & FileAttributes.ReparsePoint) != 0) { catSkipped++; continue; }
                        if ((attrs & FileAttributes.ReadOnly) != 0)
                            File.SetAttributes(f.Path, attrs & ~FileAttributes.ReadOnly);
                        File.Delete(f.Path);
                        catFreed += f.Size; catDeleted++;
                        detail.Add(f.Path);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        catSkipped++; // archivo en uso o sin permisos: se omite
                    }
                }

                if (!dryRun && catDeleted > 0)
                {
                    foreach (var t in cs.Category.Targets) RemoveEmptyDirs(t);
                    _log.WriteDetail(cs.Category.Id, detail);
                }

                _log.Write(new OperationEntry(DateTime.UtcNow, "Limpieza",
                    dryRun ? "Simulación" : "Limpieza",
                    $"{cs.Category.Name}: {catDeleted} archivos, {catSkipped} omitidos", true, catFreed));
                freed += catFreed; deleted += catDeleted; skipped += catSkipped;
            }
            return new CleanReport(freed, deleted, skipped, dryRun);
        }, ct);

    /// <summary>Borra subcarpetas vacías dentro de la raíz (nunca la raíz misma).</summary>
    private void RemoveEmptyDirs(CleanTarget target)
    {
        try
        {
            if (!Directory.Exists(target.Root)) return;
            var opts = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            foreach (var dir in Directory.EnumerateDirectories(target.Root, "*", opts)
                         .OrderByDescending(d => d.Length))
            {
                try
                {
                    if (!_guard.IsDeletable(Path.Combine(dir, "x"), target.Root)) continue;
                    if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
