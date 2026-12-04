using System.Collections.ObjectModel;
using LolOptimizer.App.Infrastructure;
using LolOptimizer.Core;
using LolOptimizer.Core.Cleaning;
using LolOptimizer.Core.Logging;

namespace LolOptimizer.App.ViewModels;

public sealed record NavItem(string Key, string Title, bool Available);

public sealed record HistoryRow(string When, string Module, string Action, string Detail, string Size, string Result);

public sealed class HistoryViewModel : ObservableObject
{
    private readonly IOperationLog _log;
    public HistoryViewModel(IOperationLog log) { _log = log; Refresh(); }
    public ObservableCollection<HistoryRow> Rows { get; } = new();

    public void Refresh()
    {
        Rows.Clear();
        foreach (var e in _log.ReadRecent(200))
            Rows.Add(new HistoryRow(e.TimestampUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), e.Module, e.Action,
                e.Detail, e.Bytes > 0 ? ByteFormat.Humanize(e.Bytes) : "", e.Success ? "OK" : "Falló"));
    }
}

public sealed class HomeViewModel : ObservableObject
{
    public string DiskText { get; }
    public double DiskUsedPercent { get; }

    public HomeViewModel()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";
            var d = new DriveInfo(root);
            DiskUsedPercent = 100.0 * (d.TotalSize - d.AvailableFreeSpace) / d.TotalSize;
            DiskText = $"Disco {root}: {ByteFormat.Humanize(d.AvailableFreeSpace)} libres de {ByteFormat.Humanize(d.TotalSize)}";
        }
        catch { DiskText = "No se pudo leer el estado del disco."; }
    }
}

public sealed class MainViewModel : ObservableObject
{
    private NavItem _selected;

    public MainViewModel()
    {
        var log = new FileOperationLog();
        var catalog = CleanCatalog.Build();
        var guard = new PathGuard(CleanCatalog.AllRoots(catalog));
        var engine = new CleaningEngine(log, guard, new WindowsRecycleBin());

        Home = new HomeViewModel();
        Cleaning = new CleaningViewModel(engine, catalog);
        History = new HistoryViewModel(log);
        Cleaning.OperationCompleted += History.Refresh;

        NavItems = new[]
        {
            new NavItem("home", "Inicio", true),
            new NavItem("cleaning", "Limpieza inteligente", true),
            new NavItem("windows", "Optimización de Windows", false),
            new NavItem("lol", "League of Legends", false),
            new NavItem("gaming", "Modo Gaming", false),
            new NavItem("network", "Diagnóstico de red", false),
            new NavItem("monitor", "Monitoreo", false),
            new NavItem("history", "Historial", true),
            new NavItem("settings", "Configuración", false),
        };
        _selected = NavItems[0];
        GoCleaning = new RelayCommand(_ => Selected = NavItems[1]);
    }

    public HomeViewModel Home { get; }
    public CleaningViewModel Cleaning { get; }
    public HistoryViewModel History { get; }
    public NavItem[] NavItems { get; }
    public RelayCommand GoCleaning { get; }

    public NavItem Selected
    {
        get => _selected;
        set
        {
            if (value == null || !Set(ref _selected, value)) return;
            Raise(nameof(IsHome)); Raise(nameof(IsCleaning)); Raise(nameof(IsHistory));
        }
    }

    public bool IsHome => _selected.Key == "home";
    public bool IsCleaning => _selected.Key == "cleaning";
    public bool IsHistory => _selected.Key == "history";
}
