using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class PowerPlansPage : Page
{
    public PowerPlansPage(PowerPlansViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
