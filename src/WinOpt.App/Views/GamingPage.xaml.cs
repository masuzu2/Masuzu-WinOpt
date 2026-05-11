using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class GamingPage : Page
{
    public GamingPage(GamingViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
