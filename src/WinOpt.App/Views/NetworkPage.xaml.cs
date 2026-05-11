using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class NetworkPage : Page
{
    public NetworkPage(NetworkViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
