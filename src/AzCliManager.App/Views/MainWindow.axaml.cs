using Avalonia.Controls;
using AzCliManager.App.ViewModels;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Views;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel? _viewModel;
    private readonly Func<bool>? _isExplicitExit;

    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainWindowViewModel viewModel, Func<bool> isExplicitExit) : this()
    {
        _viewModel = viewModel;
        _isExplicitExit = isExplicitExit;
        DataContext = viewModel;

        Closing += OnWindowClosing;
    }

    private void OnQuickProfileClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProfileItemViewModel item })
        {
            ProfileDropDown.Flyout?.Hide();
            item.TriggerActivate();
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_isExplicitExit?.Invoke() == true)
            return;

        if (_viewModel?.State.Settings.CloseBehavior == CloseWindowBehavior.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
        }
        else if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }
}
