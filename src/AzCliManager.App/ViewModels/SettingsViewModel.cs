using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly IAzCliService _cliService;
    private readonly IAppStateStore _stateStore;
    private readonly IStartupService _startupService;
    private readonly ThemeService _themeService;
    private readonly IAzCliRunner _runner;
    private readonly IAzureDirWatcher _watcher;

    private bool _loading;

    [ObservableProperty] private int _selectedThemeIndex;
    [ObservableProperty] private int _selectedCloseBehaviorIndex;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _isStartupSupported;
    [ObservableProperty] private bool _enableExternalSync = true;
    [ObservableProperty] private decimal? _debounceMs = 750;
    [ObservableProperty] private string _customAzCliPath = string.Empty;

    [ObservableProperty] private string _diagAvailability = "Verificando...";
    [ObservableProperty] private string _diagAvailabilityColorHex = "#64748B";
    [ObservableProperty] private string _diagCliVersion = "—";
    [ObservableProperty] private string _diagCliPath = "—";
    [ObservableProperty] private string _diagExecutionMode = "—";
    [ObservableProperty] private string _diagAzureDir = "—";
    [ObservableProperty] private string _diagWatcherStatus = "—";
    [ObservableProperty] private string _diagDataDir = "—";

    public SettingsViewModel(
        MainWindowViewModel main,
        IAzCliService cliService,
        IAppStateStore stateStore,
        IStartupService startupService,
        ThemeService themeService,
        IAzCliRunner runner,
        IAzureDirWatcher watcher)
    {
        _main = main;
        _cliService = cliService;
        _stateStore = stateStore;
        _startupService = startupService;
        _themeService = themeService;
        _runner = runner;
        _watcher = watcher;
        IsStartupSupported = startupService.IsSupported;
        DiagDataDir = stateStore.DataDirectory;
    }

    public void LoadFromState(AppSettings settings)
    {
        _loading = true;
        try
        {
            SelectedThemeIndex = settings.Theme switch
            {
                AppThemePreference.Light => 1,
                AppThemePreference.Dark => 2,
                _ => 0
            };

            SelectedCloseBehaviorIndex = settings.CloseBehavior == CloseWindowBehavior.ExitApplication ? 1 : 0;
            StartWithWindows = _startupService.IsSupported ? _startupService.IsEnabled() : settings.StartWithWindows;
            EnableExternalSync = settings.EnableExternalSync;
            DebounceMs = settings.ExternalSyncDebounceMs;
            CustomAzCliPath = settings.CustomAzCliPath ?? string.Empty;
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnSelectedThemeIndexChanged(int value)
    {
        if (_loading) return;
        _ = SaveSettingsAsync();
    }

    partial void OnSelectedCloseBehaviorIndexChanged(int value)
    {
        if (_loading) return;
        _ = SaveSettingsAsync();
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_loading) return;
        _ = SaveStartupSettingAsync(value);
    }

    partial void OnEnableExternalSyncChanged(bool value)
    {
        if (_loading) return;
        _ = SaveSettingsAsync();
    }

    private async Task SaveStartupSettingAsync(bool enabled)
    {
        try
        {
            _startupService.SetEnabled(enabled);
            await SaveSettingsAsync();
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Erro ao configurar inicialização com o Windows: {ex.Message}", BannerSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        var theme = SelectedThemeIndex switch
        {
            1 => AppThemePreference.Light,
            2 => AppThemePreference.Dark,
            _ => AppThemePreference.System
        };

        var closeBehavior = SelectedCloseBehaviorIndex == 1
            ? CloseWindowBehavior.ExitApplication
            : CloseWindowBehavior.MinimizeToTray;

        var customPath = string.IsNullOrWhiteSpace(CustomAzCliPath) ? null : CustomAzCliPath.Trim();
        var debounce = Math.Clamp((int)(DebounceMs ?? 750), 200, 10000);

        await _stateStore.UpdateAsync(s =>
        {
            s.Settings.Theme = theme;
            s.Settings.CloseBehavior = closeBehavior;
            s.Settings.StartWithWindows = StartWithWindows;
            s.Settings.EnableExternalSync = EnableExternalSync;
            s.Settings.ExternalSyncDebounceMs = debounce;
            s.Settings.CustomAzCliPath = customPath;
        });

        _runner.CustomAzPath = customPath;
        _main.ApplyThemePreference(theme);
        _main.ConfigureWatcher();
        await _main.ReloadStateAndReapplyAsync();
        _main.ShowBanner("Configurações salvas.", BannerSeverity.Success);
    }

    [RelayCommand]
    public async Task RunDiagnosticsAsync()
    {
        var diag = await _cliService.GetDiagnosticsAsync(_watcher.IsWatching);
        DiagAvailability = diag.IsAzAvailable
            ? "Azure CLI operacional"
            : $"Indisponível: {diag.ErrorMessage}";
        DiagAvailabilityColorHex = diag.IsAzAvailable ? "#059669" : "#DC2626";
        DiagCliVersion = diag.AzCliVersion ?? "—";
        DiagCliPath = diag.AzCliPath ?? "Não encontrado";
        DiagExecutionMode = diag.ExecutionMode ?? "—";
        DiagAzureDir = diag.AzureConfigDir + (diag.AzureConfigDirExists ? " (existe)" : " (será criado no login)");
        DiagWatcherStatus = diag.IsWatcherActive ? "Ativo (monitorando mudanças externas)" : "Inativo";
    }
}
