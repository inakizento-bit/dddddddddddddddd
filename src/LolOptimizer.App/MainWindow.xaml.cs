using System.Windows;
using LolOptimizer.App.ViewModels;

namespace LolOptimizer.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }
}
