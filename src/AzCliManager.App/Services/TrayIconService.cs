using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Services;

public sealed record TraySubscriptionOption(
    string SubscriptionId,
    string DisplayName,
    bool IsActive,
    bool IsFavorite,
    string? TagLabel);

public sealed record TrayProfileOption(
    string ProfileId,
    string Name,
    bool IsActive);

public sealed class TrayIconService : IDisposable
{
    private TrayIcon? _trayIcon;
    private bool _disposed;

    public event Action? OpenWindowRequested;
    public event Action? RefreshRequested;
    public event Action? ExitRequested;
    public event Action<string>? SwitchProfileRequested;
    public event Action<string>? SwitchSubscriptionRequested;

    public void Initialize()
    {
        if (_trayIcon is not null || Application.Current is null)
            return;

        using var stream = AssetLoader.Open(new Uri("avares://AzCliDesktopManager/Assets/app-icon.ico"));
        var icon = new WindowIcon(stream);

        _trayIcon = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "Az CLI Manager",
            IsVisible = true,
            Menu = BuildMenu(null, null, null, [], [])
        };

        _trayIcon.Clicked += (_, _) => OpenWindowRequested?.Invoke();

        var icons = new TrayIcons { _trayIcon };
        TrayIcon.SetIcons(Application.Current, icons);
    }

    public void UpdateMenu(
        ManagedProfile? activeProfile,
        AzureAccount? activeAccount,
        string? activeTag,
        IReadOnlyList<TrayProfileOption> profiles,
        IReadOnlyList<TraySubscriptionOption> subscriptions)
    {
        if (_trayIcon is null || _disposed)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (_trayIcon is null || _disposed)
                return;

            var profileName = activeProfile?.Name ?? "Padrão";
            var subText = activeAccount is not null
                ? string.IsNullOrWhiteSpace(activeTag)
                    ? activeAccount.Name
                    : $"[{activeTag}] {activeAccount.Name}"
                : "Desconectado";

            var tooltip = $"Az CLI Manager • {profileName}: {subText}";
            if (tooltip.Length > 120)
                tooltip = tooltip[..117] + "...";

            _trayIcon.ToolTipText = tooltip;
            _trayIcon.Menu = BuildMenu(activeProfile, activeAccount, activeTag, profiles, subscriptions);
        });
    }

    private NativeMenu BuildMenu(
        ManagedProfile? activeProfile,
        AzureAccount? activeAccount,
        string? activeTag,
        IReadOnlyList<TrayProfileOption> profiles,
        IReadOnlyList<TraySubscriptionOption> subscriptions)
    {
        var menu = new NativeMenu();

        var statusLine = activeAccount is not null
            ? (string.IsNullOrWhiteSpace(activeTag)
                ? $"Subscription: {activeAccount.Name}"
                : $"Subscription: [{activeTag}] {activeAccount.Name}")
            : "Status: Nenhuma conta conectada";

        menu.Items.Add(new NativeMenuItem(statusLine) { IsEnabled = false });

        var profileLine = $"Perfil: {activeProfile?.Name ?? "Padrão"} • {activeAccount?.EnvironmentName ?? activeProfile?.CachedCloudName ?? "AzureCloud"}";
        menu.Items.Add(new NativeMenuItem(profileLine) { IsEnabled = false });
        menu.Items.Add(new NativeMenuItemSeparator());

        // Profiles submenu
        var profilesSubmenu = new NativeMenu();
        if (profiles.Count == 0)
        {
            profilesSubmenu.Items.Add(new NativeMenuItem("Nenhum perfil") { IsEnabled = false });
        }
        else
        {
            foreach (var p in profiles)
            {
                var item = new NativeMenuItem(p.Name)
                {
                    ToggleType = MenuItemToggleType.CheckBox,
                    IsChecked = p.IsActive
                };
                var profileId = p.ProfileId;
                item.Click += (_, _) => SwitchProfileRequested?.Invoke(profileId);
                profilesSubmenu.Items.Add(item);
            }
        }
        menu.Items.Add(new NativeMenuItem("Trocar Perfil") { Menu = profilesSubmenu });

        // Subscriptions submenu (favorites first + up to 12 total)
        var subsSubmenu = new NativeMenu();
        var orderedSubs = subscriptions
            .OrderByDescending(s => s.IsActive)
            .ThenByDescending(s => s.IsFavorite)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToList();

        if (orderedSubs.Count == 0)
        {
            subsSubmenu.Items.Add(new NativeMenuItem("Nenhuma subscription disponível") { IsEnabled = false });
        }
        else
        {
            foreach (var sub in orderedSubs)
            {
                var star = sub.IsFavorite ? "★ " : string.Empty;
                var tag = string.IsNullOrWhiteSpace(sub.TagLabel) ? string.Empty : $" [{sub.TagLabel}]";
                var item = new NativeMenuItem($"{star}{sub.DisplayName}{tag}")
                {
                    ToggleType = MenuItemToggleType.CheckBox,
                    IsChecked = sub.IsActive
                };
                var subId = sub.SubscriptionId;
                item.Click += (_, _) => SwitchSubscriptionRequested?.Invoke(subId);
                subsSubmenu.Items.Add(item);
            }
        }
        menu.Items.Add(new NativeMenuItem("Subscriptions Rápidas") { Menu = subsSubmenu });

        menu.Items.Add(new NativeMenuItemSeparator());

        var refreshItem = new NativeMenuItem("Atualizar contexto");
        refreshItem.Click += (_, _) => RefreshRequested?.Invoke();
        menu.Items.Add(refreshItem);

        var openItem = new NativeMenuItem("Abrir Az CLI Manager");
        openItem.Click += (_, _) => OpenWindowRequested?.Invoke();
        menu.Items.Add(openItem);

        menu.Items.Add(new NativeMenuItemSeparator());

        var exitItem = new NativeMenuItem("Sair completamente");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();
        menu.Items.Add(exitItem);

        return menu;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }
}
