using System.Windows.Controls;
using WinOpt.App.ViewModels;

namespace WinOpt.App.Views;

public partial class GeneratorPage : Page
{
    public GeneratorPage(GeneratorViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
