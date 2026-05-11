using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui;
using Wpf.Ui.Controls;
using WinOpt.App.Behaviors;
using WinOpt.App.ViewModels;

namespace WinOpt.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow(MainWindowViewModel vm, IServiceProvider services)
    {
        InitializeComponent();
        DataContext = vm;

        // WPF-UI's NavigationView resolves pages via this service provider — that's how DI-built pages get injected.
        RootNavigation.SetPageService(new PageService(services));

        // Wire global mouse-wheel routing so every page + every nested list scrolls under the cursor
        // regardless of which inner control would normally absorb the wheel event.
        MouseWheelRouter.Attach(this);

        Loaded += async (_, _) => await vm.InitializeAsync();
    }
}

/// <summary>Adapts <c>IServiceProvider</c> to WPF-UI's <c>IPageService</c> contract.</summary>
internal sealed class PageService : IPageService
{
    private readonly IServiceProvider _services;
    public PageService(IServiceProvider services) => _services = services;

    public T? GetPage<T>() where T : class => _services.GetService<T>();

    public System.Windows.FrameworkElement? GetPage(Type pageType)
    {
        if (!typeof(System.Windows.FrameworkElement).IsAssignableFrom(pageType))
            throw new InvalidOperationException("Page type must derive from FrameworkElement.");
        return _services.GetService(pageType) as System.Windows.FrameworkElement;
    }
}
