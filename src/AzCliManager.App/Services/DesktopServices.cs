using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Services;

public sealed class ThemeService
{
    public void ApplyTheme(AppThemePreference preference)
    {
        if (Application.Current is null)
            return;

        Application.Current.RequestedThemeVariant = preference switch
        {
            AppThemePreference.Light => ThemeVariant.Light,
            AppThemePreference.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public AppThemePreference CycleTheme(AppThemePreference current) => current switch
    {
        AppThemePreference.System => AppThemePreference.Dark,
        AppThemePreference.Dark => AppThemePreference.Light,
        _ => AppThemePreference.System
    };

    public static string GetDisplayLabel(AppThemePreference pref) => pref switch
    {
        AppThemePreference.Light => "Claro",
        AppThemePreference.Dark => "Escuro",
        _ => "Sistema"
    };
}

public sealed class DesktopInteractionService
{
    public Func<Window?>? GetMainWindow { get; set; }

    public async Task CopyToClipboardAsync(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var window = GetMainWindow?.Invoke();
        var clipboard = window is not null ? TopLevel.GetTopLevel(window)?.Clipboard : null;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            // Best-effort browser open
        }
    }

    public async Task<string?> PickFileAsync(string title, IReadOnlyList<FilePickerFileType>? fileTypes = null)
    {
        var window = GetMainWindow?.Invoke();
        var storage = window is not null ? TopLevel.GetTopLevel(window)?.StorageProvider : null;
        if (storage is null)
            return null;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = fileTypes
        });

        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
