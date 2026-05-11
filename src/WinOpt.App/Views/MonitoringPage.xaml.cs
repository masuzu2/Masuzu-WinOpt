using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class MonitoringPage : Page
{
    public MonitoringPage(MonitoringViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Unloaded += (_, _) => vm.Dispose();
    }
}
