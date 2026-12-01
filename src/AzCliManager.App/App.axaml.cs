using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using AzCliManager.App.Services;
using AzCliManager.App.ViewModels;
using AzCliManager.App.Views;
using AzCliManager.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AzCliManager.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private MainWindow? _mainWindow;
    private bool _isExplicitExit;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _services = BuildServiceProvider();

            var interaction = _services.GetRequiredService<DesktopInteractionService>();
            var tray = _services.GetRequiredService<TrayIconService>();
            var mainVm = _services.GetRequiredService<MainWindowViewModel>();

            _mainWindow = new MainWindow(mainVm, () => _isExplicitExit);
            interaction.GetMainWindow = () => _mainWindow;

            tray.Initialize();
            tray.OpenWindowRequested += ShowMainWindow;
            tray.ExitRequested += () => ExitApplication(desktop);

            desktop.MainWindow = _mainWindow;
            desktop.Exit += (_, _) =>
            {
                tray.Dispose();
                mainVm.Dispose();
                _services?.Dispose();
            };

            if (!Program.StartMinimized)
                _mainWindow.Show();

            _ = mainVm.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null)
            return;

        if (!_mainWindow.IsVisible)
            _mainWindow.Show();

        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;

        _mainWindow.Activate();
    }

    private void ExitApplication(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _isExplicitExit = true;
        desktop.Shutdown();
    }

    private static ServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();

        services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
        services.AddSingleton<IAppStateStore>(_ => new JsonAppStateStore(Program.DataDirOverride));
        services.AddSingleton<IStartupService, WindowsStartupService>();
        services.AddSingleton<IAzureDirWatcher>(_ => new AzureDirWatcher());
        services.AddSingleton<IAzCliRunner, AzCliRunner>();
        services.AddSingleton<IAzCliService, AzCliService>();
        services.AddSingleton<IProfileSwapService, ProfileSwapService>();

        services.AddSingleton<ThemeService>();
        services.AddSingleton<DesktopInteractionService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<MainWindowViewModel>();

        return services.BuildServiceProvider();
    }
}
