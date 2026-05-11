using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class HardwarePage : Page
{
    public HardwarePage(HardwareViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
