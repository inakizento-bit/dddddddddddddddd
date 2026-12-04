using System.Collections.ObjectModel;
using System.Windows;
using LolOptimizer.App.Infrastructure;
using LolOptimizer.Core;
using LolOptimizer.Core.Cleaning;

namespace LolOptimizer.App.ViewModels;

public sealed class CategoryItem : ObservableObject
{
    private bool _isSelected;
    private string _sizeText = "—";
    private string _countText = "";

    public CategoryItem(CleanCategory category) { Category = category; _isSelected = category.SelectedByDefault; }
    public CleanCategory Category { get; }
    public string Name => Category.Name;
    public string Description => Category.Description;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public string SizeText { get => _sizeText; set => Set(ref _sizeText, value); }
    public string CountText { get => _countText; set => Set(ref _countText, value); }
}

public sealed class CleaningViewModel : ObservableObject
{
    private readonly CleaningEngine _engine;
    private ScanReport? _scan;
    private string _status = "Presioná “Analizar” para ver cuánto espacio podés recuperar. No se borra nada en este paso.";
    private string _totalText = "—";
    private bool _isBusy, _dryRun;

    public event Action? OperationCompleted;

    public CleaningViewModel(CleaningEngine engine, IReadOnlyList<CleanCategory> catalog)
    {
        _engine = engine;
        foreach (var c in catalog)
        {
            var item = new CategoryItem(c);
            item.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CategoryItem.IsSelected)) UpdateTotal(); };
            Items.Add(item);
        }
        AnalyzeCommand = new AsyncCommand(AnalyzeAsync);
        CleanCommand = new AsyncCommand(CleanAsync, () => _scan != null && Items.Any(i => i.IsSelected));
    }

    public ObservableCollection<CategoryItem> Items { get; } = new();
    public AsyncCommand AnalyzeCommand { get; }
    public AsyncCommand CleanCommand { get; }

    public string Status { get => _status; private set => Set(ref _status, value); }
    public string TotalText { get => _totalText; private set => Set(ref _totalText, value); }
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }
    /// <summary>Modo simulación: calcula y registra qué se borraría, pero no borra nada.</summary>
    public bool DryRun { get => _dryRun; set => Set(ref _dryRun, value); }

    private async Task AnalyzeAsync()
    {
        IsBusy = true;
        try
        {
            var progress = new Progress<string>(s => Status = s);
            _scan = await _engine.ScanAsync(Items.Select(i => i.Category), progress);
            foreach (var cs in _scan.Categories)
            {
                var item = Items.First(i => i.Category.Id == cs.Category.Id);
                item.SizeText = ByteFormat.Humanize(cs.TotalBytes);
                item.CountText = cs.Category.IsRecycleBin ? $"{cs.ItemCount} elementos" : $"{cs.ItemCount} archivos";
            }
            UpdateTotal();
            Status = $"Análisis terminado. Podés recuperar hasta {TotalText} con la selección actual.";
        }
        finally { IsBusy = false; OperationCompleted?.Invoke(); }
    }

    private void UpdateTotal()
    {
        if (_scan == null) { TotalText = "—"; return; }
        var ids = Items.Where(i => i.IsSelected).Select(i => i.Category.Id).ToHashSet();
        TotalText = ByteFormat.Humanize(_scan.Categories.Where(c => ids.Contains(c.Category.Id)).Sum(c => c.TotalBytes));
    }

    private async Task CleanAsync()
    {
        if (_scan == null) return;
        var ids = Items.Where(i => i.IsSelected).Select(i => i.Category.Id).ToList();
        var chosen = _scan.Categories.Where(c => ids.Contains(c.Category.Id)).ToList();
        long bytes = chosen.Sum(c => c.TotalBytes);
        long count = chosen.Sum(c => c.ItemCount);

        var verb = DryRun ? "SIMULAR la eliminación de" : "ELIMINAR";
        var msg = $"Vas a {verb} {count} elementos ({ByteFormat.Humanize(bytes)}) de:\n\n" +
                  string.Join("\n", chosen.Select(c => "• " + c.Category.Name)) +
                  (DryRun ? "\n\nNo se borrará nada." : "\n\nEsta acción no se puede deshacer. ¿Continuar?");
        if (MessageBox.Show(msg, "Confirmar limpieza", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        IsBusy = true;
        try
        {
            var progress = new Progress<string>(s => Status = s);
            var report = await _engine.CleanAsync(_scan, ids, DryRun, progress);
            Status = report.DryRun
                ? $"Simulación: se habrían liberado {ByteFormat.Humanize(report.BytesFreed)} ({report.FilesDeleted} elementos). No se borró nada."
                : $"Listo: se liberaron {ByteFormat.Humanize(report.BytesFreed)} ({report.FilesDeleted} elementos). {report.FilesSkipped} omitidos (en uso o sin permisos).";
            if (!report.DryRun)
            {
                _scan = null; TotalText = "—";
                foreach (var i in Items) { i.SizeText = "—"; i.CountText = ""; }
            }
        }
        finally { IsBusy = false; OperationCompleted?.Invoke(); }
    }
}
