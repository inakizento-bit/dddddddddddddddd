namespace LolOptimizer.Core.Cleaning;

/// <summary>Catálogo de qué se puede limpiar. Todo lo que no figure acá nunca se toca.</summary>
public static class CleanCatalog
{
    public static IReadOnlyList<CleanCategory> Build()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var temp = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);

        var list = new List<CleanCategory>
        {
            new("windows-temp", "Temporales de Windows",
                "Archivos temporales del sistema (sin modificar hace más de 1 día). Algunos requieren ejecutar como administrador.",
                true, new[] { new CleanTarget(Path.Combine(win, "Temp")) }),

            new("user-temp", "Temporales del usuario",
                "Archivos temporales de tu cuenta (sin modificar hace más de 1 día).",
                true, new[] { new CleanTarget(temp) }),

            new("recycle-bin", "Papelera de reciclaje",
                "Vacía la papelera. Revisala antes: esto es definitivo.",
                false, Array.Empty<CleanTarget>(), IsRecycleBin: true),

            new("error-reports", "Informes de errores y volcados",
                "Volcados de fallos e informes de errores de Windows.",
                true, new[]
                {
                    new CleanTarget(Path.Combine(local, "CrashDumps")),
                    new CleanTarget(Path.Combine(local, "Microsoft", "Windows", "WER")),
                    new CleanTarget(Path.Combine(common, "Microsoft", "Windows", "WER", "ReportArchive")),
                    new CleanTarget(Path.Combine(common, "Microsoft", "Windows", "WER", "ReportQueue")),
                }),

            new("browser-cache", "Caché de navegadores",
                "Caché de Chrome, Edge y Firefox. No toca contraseñas, cookies ni historial. Cerrá los navegadores antes.",
                true, BrowserTargets(local).ToList()),

            new("shader-cache", "Caché de shaders (DirectX / AMD)",
                "Se regenera sola; la primera partida después de limpiar puede tener algún tirón. Desactivada por defecto.",
                false, new[]
                {
                    new CleanTarget(Path.Combine(local, "D3DSCache")),
                    new CleanTarget(Path.Combine(local, "AMD", "DxCache")),
                    new CleanTarget(Path.Combine(local, "AMD", "DxcCache")),
                }),

            new("riot-logs", "Registros de Riot y League of Legends",
                "Solo archivos .log con más de 7 días. No toca configuración, replays, Vanguard ni archivos del juego.",
                true, RiotLogTargets(local).ToList()),
        };
        return list;
    }

    public static IEnumerable<string> AllRoots(IEnumerable<CleanCategory> cats)
        => cats.SelectMany(c => c.Targets).Select(t => t.Root);

    private static IEnumerable<CleanTarget> BrowserTargets(string local)
    {
        foreach (var userData in new[]
                 {
                     Path.Combine(local, "Google", "Chrome", "User Data"),
                     Path.Combine(local, "Microsoft", "Edge", "User Data"),
                 })
        {
            if (!Directory.Exists(userData)) continue;
            foreach (var profile in SafeDirs(userData)
                         .Where(d => { var n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal); }))
                foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" })
                    yield return new CleanTarget(Path.Combine(profile, sub), MinAgeDays: 0);
        }

        var ff = Path.Combine(local, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(ff))
            foreach (var p in SafeDirs(ff))
                yield return new CleanTarget(Path.Combine(p, "cache2"), MinAgeDays: 0);
    }

    private static IEnumerable<CleanTarget> RiotLogTargets(string local)
    {
        string[] logExt = { ".log" };
        yield return new CleanTarget(Path.Combine(local, "Riot Games", "Riot Client", "Logs"), 7, true, logExt);
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var logs = Path.Combine(drive.RootDirectory.FullName, "Riot Games", "League of Legends", "Logs");
            if (Directory.Exists(logs)) yield return new CleanTarget(logs, 7, true, logExt);
        }
    }

    private static IEnumerable<string> SafeDirs(string path)
    {
        try { return Directory.GetDirectories(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }
}
