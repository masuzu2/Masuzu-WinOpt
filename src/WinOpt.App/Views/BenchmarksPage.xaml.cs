using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class BenchmarksPage : Page
{
    public BenchmarksPage(BenchmarksViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
