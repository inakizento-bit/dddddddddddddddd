namespace LolOptimizer.Core.Cleaning;

public interface IPathGuard
{
    bool IsDeletable(string path, string root);
}

/// <summary>
/// Última barrera de seguridad antes de borrar. Un archivo solo es borrable si:
///  1) su raíz está en la lista blanca de raíces del catálogo,
///  2) está estrictamente dentro de esa raíz,
///  3) no está bajo carpetas personales/protegidas ni tiene un segmento protegido en su ruta relativa,
///  4) no tiene extensión protegida (replays, configuraciones),
///  5) ninguna carpeta intermedia es un enlace simbólico/junction.
/// </summary>
public sealed class PathGuard : IPathGuard
{
    private static readonly char Sep = Path.DirectorySeparatorChar;

    private static readonly string[] BlockedSegments =
    {
        "documents", "downloads", "desktop", "pictures", "videos", "music", "saved games", "onedrive",
        "replays", "config", "persistent", "vanguard", "system32", "winsxs"
    };

    private static readonly string[] BlockedExtensions = { ".rofl", ".ini", ".yaml", ".yml" };

    private readonly HashSet<string> _allowedRoots;
    private readonly List<string> _blockedRoots;

    public PathGuard(IEnumerable<string> allowedRoots, IEnumerable<string>? extraBlockedRoots = null)
    {
        _allowedRoots = new HashSet<string>(allowedRoots.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        _blockedRoots = DefaultBlockedRoots().Concat(extraBlockedRoots ?? Enumerable.Empty<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p)).Select(Normalize).ToList();
    }

    private static string Normalize(string p) => Path.GetFullPath(p).TrimEnd(Sep);

    private static IEnumerable<string> DefaultBlockedRoots()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (!string.IsNullOrEmpty(profile)) yield return Path.Combine(profile, "Downloads");
        yield return Environment.GetEnvironmentVariable("OneDrive") ?? "";
        yield return Environment.GetEnvironmentVariable("OneDriveConsumer") ?? "";
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrEmpty(win))
        {
            yield return Path.Combine(win, "System32");
            yield return Path.Combine(win, "WinSxS");
        }
    }

    public bool IsDeletable(string path, string root)
    {
        try
        {
            var r = Normalize(root);
            var full = Path.GetFullPath(path);

            if (!_allowedRoots.Contains(r)) return false;
            if (!full.StartsWith(r + Sep, StringComparison.OrdinalIgnoreCase)) return false;

            foreach (var b in _blockedRoots)
            {
                if (full.Equals(b, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(b + Sep, StringComparison.OrdinalIgnoreCase)) return false;
                // la raíz permitida no puede estar dentro de una carpeta protegida
                if (r.Equals(b, StringComparison.OrdinalIgnoreCase) ||
                    r.StartsWith(b + Sep, StringComparison.OrdinalIgnoreCase)) return false;
            }

            var rel = full.Substring(r.Length + 1);
            var segments = rel.Split(Sep);
            for (int i = 0; i < segments.Length - 1; i++) // carpetas intermedias
                if (BlockedSegments.Contains(segments[i], StringComparer.OrdinalIgnoreCase)) return false;

            var ext = Path.GetExtension(full);
            if (BlockedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) return false;

            // ninguna carpeta intermedia puede ser un enlace (junction/symlink)
            var dir = Path.GetDirectoryName(full);
            while (dir != null && dir.Length > r.Length)
            {
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return false;
                dir = Path.GetDirectoryName(dir);
            }
            return true;
        }
        catch
        {
            return false; // ante cualquier duda, no se borra
        }
    }
}
