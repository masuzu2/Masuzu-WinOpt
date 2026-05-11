using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class BackupsPage : Page
{
    public BackupsPage(BackupsViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
