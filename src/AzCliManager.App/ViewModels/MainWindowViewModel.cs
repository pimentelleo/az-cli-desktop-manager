using System.Collections.ObjectModel;
using Avalonia.Threading;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public enum NavSection
{
    Dashboard,
    Subscriptions,
    Tenants,
    Auth,
    Profiles,
    Defaults,
    Clouds,
    CommandLog,
    Settings
}

public enum BannerSeverity
{
    Info,
    Success,
    Warning,
    Error
}

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly IAzCliRunner _runner;
    private readonly IAzCliService _cliService;
    private readonly IAppStateStore _stateStore;
    private readonly IProfileSwapService _profileSwap;
    private readonly IAzureDirWatcher _watcher;
    private readonly ISecretProtector _secretProtector;
    private readonly IStartupService _startupService;
    private readonly ThemeService _themeService;
    private readonly DesktopInteractionService _desktop;
    private readonly IDialogService _dialogs;
    private readonly TrayIconService _trayService;

    private CancellationTokenSource? _activeOperationCts;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private bool _disposed;

    public PersistedAppState State { get; private set; } = new();
    public IReadOnlyList<AzureAccount> RawAccounts { get; private set; } = [];
    public IReadOnlyList<AzureTenant> RawTenants { get; private set; } = [];
    public IReadOnlyList<AzureCloud> RawClouds { get; private set; } = [];
    public IReadOnlyList<CliDefaultItem> RawDefaults { get; private set; } = [];

    public DashboardViewModel Dashboard { get; }
    public SubscriptionsViewModel Subscriptions { get; }
    public TenantsViewModel Tenants { get; }
    public AuthViewModel Auth { get; }
    public ProfilesViewModel Profiles { get; }
    public DefaultsViewModel Defaults { get; }
    public CloudsViewModel Clouds { get; }
    public CommandLogViewModel CommandLog { get; }
    public SettingsViewModel Settings { get; }

    public ObservableCollection<ProfileItemViewModel> QuickProfiles { get; } = [];

    [ObservableProperty] private NavSection _selectedSection = NavSection.Dashboard;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _busyMessage = string.Empty;
    [ObservableProperty] private bool _canCancelBusy;

    [ObservableProperty] private bool _hasBanner;
    [ObservableProperty] private string _bannerMessage = string.Empty;
    [ObservableProperty] private string _bannerColorHex = "#0078D4";

    [ObservableProperty] private bool _showProdWarningBanner;
    [ObservableProperty] private string _prodWarningText = string.Empty;
    [ObservableProperty] private string _prodWarningColorHex = "#DC2626";

    [ObservableProperty] private string _activeProfileName = "Padrão";
    [ObservableProperty] private string _activeProfileColorHex = "#0078D4";
    [ObservableProperty] private string _syncStatusText = "Iniciando...";
    [ObservableProperty] private string _themeButtonLabel = "Tema: Sistema";

    [ObservableProperty] private int _subscriptionsCount;
    [ObservableProperty] private int _tenantsCount;
    [ObservableProperty] private int _errorLogsCount;
    public bool HasErrorLogs => ErrorLogsCount > 0;

    partial void OnErrorLogsCountChanged(int value) => OnPropertyChanged(nameof(HasErrorLogs));

    [ObservableProperty] private AzureAccount? _activeAccount;
    [ObservableProperty] private AccessTokenInfo? _currentToken;
    [ObservableProperty] private string _activeCloudName = "AzureCloud";

    public bool IsDashboardSelected => SelectedSection == NavSection.Dashboard;
    public bool IsSubscriptionsSelected => SelectedSection == NavSection.Subscriptions;
    public bool IsTenantsSelected => SelectedSection == NavSection.Tenants;
    public bool IsAuthSelected => SelectedSection == NavSection.Auth;
    public bool IsProfilesSelected => SelectedSection == NavSection.Profiles;
    public bool IsDefaultsSelected => SelectedSection == NavSection.Defaults;
    public bool IsCloudsSelected => SelectedSection == NavSection.Clouds;
    public bool IsCommandLogSelected => SelectedSection == NavSection.CommandLog;
    public bool IsSettingsSelected => SelectedSection == NavSection.Settings;

    public MainWindowViewModel(
        IAzCliRunner runner,
        IAzCliService cliService,
        IAppStateStore stateStore,
        IProfileSwapService profileSwap,
        IAzureDirWatcher watcher,
        ISecretProtector secretProtector,
        IStartupService startupService,
        ThemeService themeService,
        DesktopInteractionService desktop,
        IDialogService dialogs,
        TrayIconService trayService)
    {
        _runner = runner;
        _cliService = cliService;
        _stateStore = stateStore;
        _profileSwap = profileSwap;
        _watcher = watcher;
        _secretProtector = secretProtector;
        _startupService = startupService;
        _themeService = themeService;
        _desktop = desktop;
        _dialogs = dialogs;
        _trayService = trayService;

        Dashboard = new DashboardViewModel(this, _desktop);
        Subscriptions = new SubscriptionsViewModel(this, _cliService, _stateStore, _dialogs, _desktop);
        Tenants = new TenantsViewModel(this, _stateStore, _dialogs, _desktop);
        Auth = new AuthViewModel(this, _cliService, _stateStore, _secretProtector, _dialogs, _desktop);
        Profiles = new ProfilesViewModel(this, _profileSwap, _dialogs);
        Defaults = new DefaultsViewModel(this, _cliService);
        Clouds = new CloudsViewModel(this, _cliService, _dialogs);
        CommandLog = new CommandLogViewModel(_runner, _desktop);
        CommandLog.ErrorCountChanged += count => ErrorLogsCount = count;
        Settings = new SettingsViewModel(this, _cliService, _stateStore, _startupService, _themeService, _runner, _watcher);

        _runner.CommandLogged += OnCommandLogged;
        _watcher.ExternalChangeDetected += OnExternalAzureDirChanged;

        _trayService.RefreshRequested += () => Dispatcher.UIThread.Post(() => _ = RefreshAllAsync(forceAzureRefresh: false));
        _trayService.SwitchProfileRequested += profileId => Dispatcher.UIThread.Post(() => _ = SwitchProfileAsync(profileId));
        _trayService.SwitchSubscriptionRequested += subId => Dispatcher.UIThread.Post(() => _ = SwitchSubscriptionAsync(subId));
    }

    partial void OnSelectedSectionChanged(NavSection value)
    {
        OnPropertyChanged(nameof(IsDashboardSelected));
        OnPropertyChanged(nameof(IsSubscriptionsSelected));
        OnPropertyChanged(nameof(IsTenantsSelected));
        OnPropertyChanged(nameof(IsAuthSelected));
        OnPropertyChanged(nameof(IsProfilesSelected));
        OnPropertyChanged(nameof(IsDefaultsSelected));
        OnPropertyChanged(nameof(IsCloudsSelected));
        OnPropertyChanged(nameof(IsCommandLogSelected));
        OnPropertyChanged(nameof(IsSettingsSelected));
    }

    public async Task InitializeAsync()
    {
        try
        {
            State = await _stateStore.LoadAsync();
            _runner.CustomAzPath = State.Settings.CustomAzCliPath;
            _runner.MaxLogEntries = State.Settings.MaxCommandLogEntries;
            ApplyThemePreference(State.Settings.Theme);

            await _profileSwap.EnsureInitializedAsync();
            State = await _stateStore.LoadAsync();

            ConfigureWatcher();
            Settings.LoadFromState(State.Settings);
            Auth.LoadServicePrincipals(State.ServicePrincipals);
            RebuildProfileCollections();

            await RefreshAllAsync(forceAzureRefresh: false);
            await Settings.RunDiagnosticsAsync();
        }
        catch (Exception ex)
        {
            ShowBanner($"Erro ao inicializar o aplicativo: {ex.Message}", BannerSeverity.Error);
        }
    }

    public void ConfigureWatcher()
    {
        if (State.Settings.EnableExternalSync)
        {
            _watcher.Start(State.Settings.ExternalSyncDebounceMs);
            SyncStatusText = "Sync automático ativo";
        }
        else
        {
            _watcher.Stop();
            SyncStatusText = "Sync automático desativado";
        }
    }

    public void ApplyThemePreference(AppThemePreference pref)
    {
        _themeService.ApplyTheme(pref);
        ThemeButtonLabel = $"Tema: {ThemeService.GetDisplayLabel(pref)}";
    }

    [RelayCommand]
    private void Navigate(NavSection section) => SelectedSection = section;

    [RelayCommand]
    private void DismissBanner() => HasBanner = false;

    [RelayCommand]
    private void CancelBusyOperation()
    {
        try
        {
            _activeOperationCts?.Cancel();
        }
        catch { }
    }

    [RelayCommand]
    private async Task CycleThemeAsync()
    {
        var next = _themeService.CycleTheme(State.Settings.Theme);
        State = await _stateStore.UpdateAsync(s => s.Settings.Theme = next);
        ApplyThemePreference(next);
        Settings.LoadFromState(State.Settings);
    }

    [RelayCommand]
    private Task RefreshNowAsync() => RefreshAllAsync(forceAzureRefresh: false);

    public void NavigateToSubscriptionsForTenant(string tenantId)
    {
        Subscriptions.SelectTenantFilter(tenantId);
        SelectedSection = NavSection.Subscriptions;
    }

    public void ShowBanner(string message, BannerSeverity severity = BannerSeverity.Info)
    {
        Dispatcher.UIThread.Post(() =>
        {
            BannerMessage = message;
            BannerColorHex = severity switch
            {
                BannerSeverity.Success => "#059669",
                BannerSeverity.Warning => "#D97706",
                BannerSeverity.Error => "#DC2626",
                _ => "#0078D4"
            };
            HasBanner = true;
        });
    }

    public async Task<T> RunBusyAsync<T>(string message, Func<CancellationToken, Task<T>> action, bool cancellable = false)
    {
        _activeOperationCts?.Dispose();
        _activeOperationCts = new CancellationTokenSource();
        var token = _activeOperationCts.Token;

        IsBusy = true;
        BusyMessage = message;
        CanCancelBusy = cancellable;

        try
        {
            return await action(token);
        }
        finally
        {
            IsBusy = false;
            BusyMessage = string.Empty;
            CanCancelBusy = false;
        }
    }

    public async Task RunBusyAsync(string message, Func<CancellationToken, Task> action, bool cancellable = false)
    {
        await RunBusyAsync(message, async ct =>
        {
            await action(ct);
            return true;
        }, cancellable);
    }

    public async Task RefreshAllAsync(bool forceAzureRefresh = false, bool fromExternalSync = false)
    {
        if (!await _refreshGate.WaitAsync(0))
            return;

        try
        {
            await RunBusyAsync(
                forceAzureRefresh
                    ? "Sincronizando subscriptions diretamente do Azure..."
                    : fromExternalSync
                        ? "Sincronizando alterações externas do ~/.azure..."
                        : "Atualizando contexto do Azure CLI...",
                async ct =>
                {
                    State = await _stateStore.LoadAsync(ct);

                    var accountsTask = _cliService.ListAccountsAsync(refresh: forceAzureRefresh, ct);
                    var cloudsTask = _cliService.ListCloudsAsync(ct);
                    var defaultsTask = _cliService.ListDefaultsAsync(ct);

                    await Task.WhenAll(accountsTask, cloudsTask, defaultsTask);

                    var accountsOutcome = accountsTask.Result;
                    var cloudsOutcome = cloudsTask.Result;
                    var defaultsOutcome = defaultsTask.Result;

                    RawAccounts = accountsOutcome.IsSuccess && accountsOutcome.Value is not null
                        ? accountsOutcome.Value
                        : [];

                    RawClouds = cloudsOutcome.IsSuccess && cloudsOutcome.Value is not null
                        ? cloudsOutcome.Value
                        : [];

                    RawDefaults = defaultsOutcome.IsSuccess && defaultsOutcome.Value is not null
                        ? defaultsOutcome.Value
                        : [];

                    ActiveAccount = RawAccounts.FirstOrDefault(a => a.IsDefault);
                    if (ActiveAccount is null)
                    {
                        var showOutcome = await _cliService.GetCurrentAccountAsync(ct);
                        if (showOutcome.IsSuccess)
                            ActiveAccount = showOutcome.Value;
                    }

                    ActiveCloudName = RawClouds.FirstOrDefault(c => c.IsActive)?.Name
                        ?? ActiveAccount?.EnvironmentName
                        ?? "AzureCloud";

                    var tenantsOutcome = await _cliService.ListTenantsAsync(RawAccounts, ct);
                    RawTenants = tenantsOutcome.IsSuccess && tenantsOutcome.Value is not null
                        ? tenantsOutcome.Value
                        : [];

                    // Fetch token status silently if logged in
                    if (ActiveAccount is not null)
                    {
                        var tokenOutcome = await _cliService.GetAccessTokenAsync(resource: null, tenantId: null, ct);
                        CurrentToken = tokenOutcome.IsSuccess ? tokenOutcome.Value : null;
                    }
                    else
                    {
                        CurrentToken = null;
                    }

                    await _profileSwap.UpdateActiveProfileSummaryAsync(ActiveAccount, ActiveCloudName, ct);
                    if (fromExternalSync)
                        await _profileSwap.SyncActiveProfileFromLiveAsync(ct);

                    State = await _stateStore.LoadAsync(ct);

                    ApplyLoadedStateToViews();

                    var nowStr = DateTime.Now.ToString("HH:mm:ss");
                    SyncStatusText = fromExternalSync
                        ? $"Sync externo às {nowStr}"
                        : $"Atualizado às {nowStr}";

                    if (!accountsOutcome.IsSuccess && !string.IsNullOrWhiteSpace(accountsOutcome.ErrorMessage))
                    {
                        ShowBanner(accountsOutcome.ErrorMessage, BannerSeverity.Warning);
                    }
                    else if (forceAzureRefresh)
                    {
                        ShowBanner($"Sincronização concluída ({RawAccounts.Count} subscriptions encontradas).", BannerSeverity.Success);
                    }
                },
                cancellable: true);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public void ApplyLoadedStateToViews()
    {
        SubscriptionsCount = RawAccounts.Count;
        TenantsCount = RawTenants.Count;

        RebuildProfileCollections();
        Subscriptions.UpdateItems(RawAccounts, State.SubscriptionMetadata, RawTenants);
        Tenants.UpdateItems(RawTenants, State.TenantMetadata);
        Clouds.UpdateItems(RawClouds);
        Defaults.UpdateItems(RawDefaults);
        Auth.LoadServicePrincipals(State.ServicePrincipals);
        Auth.UpdateCurrentToken(CurrentToken);

        EntityMetadata? activeSubMeta = null;
        if (ActiveAccount is not null)
            State.SubscriptionMetadata.TryGetValue(ActiveAccount.Id, out activeSubMeta);

        EntityMetadata? activeTenantMeta = null;
        if (ActiveAccount is not null)
            State.TenantMetadata.TryGetValue(ActiveAccount.TenantId, out activeTenantMeta);

        var activeProfile = State.Profiles.FirstOrDefault(p => p.Id == State.ActiveProfileId);

        // Production / warning highlight banner at top of window
        if (ActiveAccount is not null && activeSubMeta?.IsWarningHighlight == true)
        {
            var tag = string.IsNullOrWhiteSpace(activeSubMeta.TagLabel) ? "ALERTA" : activeSubMeta.TagLabel.ToUpperInvariant();
            var label = string.IsNullOrWhiteSpace(activeSubMeta.Alias) ? ActiveAccount.Name : $"{activeSubMeta.Alias} ({ActiveAccount.Name})";
            ProdWarningText = $"AMBIENTE {tag} ATIVO — {label}  [{ActiveAccount.Id}]";
            ProdWarningColorHex = string.IsNullOrWhiteSpace(activeSubMeta.TagColorHex) ? "#DC2626" : activeSubMeta.TagColorHex!;
            ShowProdWarningBanner = true;
        }
        else
        {
            ShowProdWarningBanner = false;
        }

        Dashboard.UpdateContext(
            ActiveAccount,
            activeSubMeta,
            activeTenantMeta,
            activeProfile,
            ActiveCloudName,
            CurrentToken,
            Subscriptions.AllItems,
            RawTenants.Count,
            State.Profiles.Count,
            RawDefaults);

        UpdateTrayMenu(activeProfile, activeSubMeta);
    }

    public async Task SwitchSubscriptionAsync(string subscriptionId)
    {
        await RunBusyAsync("Alterando subscription ativa...", async ct =>
        {
            var outcome = await _cliService.SetSubscriptionAsync(subscriptionId, ct);
            if (!outcome.IsSuccess)
            {
                ShowBanner($"Falha ao trocar subscription: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            await _profileSwap.SyncActiveProfileFromLiveAsync(ct);
            ShowBanner("Subscription ativa alterada com sucesso!", BannerSeverity.Success);
        });

        await RefreshAllAsync(forceAzureRefresh: false);
    }

    public async Task SwitchProfileAsync(string targetProfileId)
    {
        try
        {
            ManagedProfile? switched = null;
            await RunBusyAsync("Trocando perfil em ~/.azure...", async ct =>
            {
                switched = await _profileSwap.SwitchProfileAsync(targetProfileId, ct);
            });

            if (switched is not null)
                ShowBanner($"Perfil \"{switched.Name}\" ativado diretamente em ~/.azure (terminais sincronizados).", BannerSeverity.Success);

            await RefreshAllAsync(forceAzureRefresh: false);
        }
        catch (Exception ex)
        {
            ShowBanner(ex.Message, BannerSeverity.Error);
        }
    }

    public async Task LoginInteractiveAsync(string? tenantId = null, bool allowNoSubscriptions = false)
    {
        OperationOutcome outcome = OperationOutcome.Ok();
        await RunBusyAsync("Aguardando autenticação no navegador (az login)...", async ct =>
        {
            outcome = await _cliService.LoginInteractiveAsync(tenantId, allowNoSubscriptions, ct);
            if (outcome.IsSuccess)
                await _profileSwap.SyncActiveProfileFromLiveAsync(ct);
        }, cancellable: true);

        if (outcome.WasCancelled)
        {
            ShowBanner("Login cancelado pelo usuário.", BannerSeverity.Warning);
            return;
        }

        if (!outcome.IsSuccess)
        {
            ShowBanner($"Falha no login: {outcome.ErrorMessage}", BannerSeverity.Error);
            return;
        }

        ShowBanner("Autenticação concluída com sucesso!", BannerSeverity.Success);
        await RefreshAllAsync(forceAzureRefresh: false);
    }

    public async Task LoginWithDeviceCodeAsync(string? tenantId = null, bool allowNoSubscriptions = false)
    {
        using var cts = new CancellationTokenSource();
        using var dialog = _dialogs.OpenDeviceCodeDialog(() => cts.Cancel());

        OperationOutcome outcome;
        try
        {
            outcome = await _cliService.LoginWithDeviceCodeAsync(
                tenantId,
                allowNoSubscriptions,
                challenge => dialog.UpdateChallenge(challenge),
                cts.Token);

            if (outcome.IsSuccess)
                await _profileSwap.SyncActiveProfileFromLiveAsync(CancellationToken.None);
        }
        finally
        {
            dialog.Close();
        }

        if (outcome.WasCancelled)
        {
            ShowBanner("Autenticação por Device Code cancelada.", BannerSeverity.Warning);
            return;
        }

        if (!outcome.IsSuccess)
        {
            ShowBanner($"Falha na autenticação por Device Code: {outcome.ErrorMessage}", BannerSeverity.Error);
            return;
        }

        ShowBanner("Autenticação por Device Code concluída com sucesso!", BannerSeverity.Success);
        await RefreshAllAsync(forceAzureRefresh: false);
    }

    public async Task LogoutAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Confirmar Logout",
            "Deseja desconectar a conta atual do Azure CLI neste perfil? (executa az logout)",
            confirmLabel: "Sair da conta",
            isDanger: true);

        if (!confirmed)
            return;

        await RunBusyAsync("Executando az logout...", async ct =>
        {
            var outcome = await _cliService.LogoutAsync(ct: ct);
            if (!outcome.IsSuccess)
            {
                ShowBanner($"Erro no logout: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            await _profileSwap.SyncActiveProfileFromLiveAsync(ct);
            ShowBanner("Logout concluído com sucesso.", BannerSeverity.Success);
        });

        await RefreshAllAsync(forceAzureRefresh: false);
    }

    public async Task ClearAccountsAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Limpar Cache de Contas",
            "Esta ação executa 'az account clear', removendo todas as contas e subscriptions em cache do perfil ativo em ~/.azure. Continuar?",
            confirmLabel: "Limpar cache",
            isDanger: true);

        if (!confirmed)
            return;

        await RunBusyAsync("Limpando cache de contas (az account clear)...", async ct =>
        {
            var outcome = await _cliService.ClearAccountsAsync(ct);
            if (!outcome.IsSuccess)
            {
                ShowBanner($"Erro ao limpar cache: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            await _profileSwap.SyncActiveProfileFromLiveAsync(ct);
            ShowBanner("Cache de contas limpo com sucesso.", BannerSeverity.Success);
        });

        await RefreshAllAsync(forceAzureRefresh: false);
    }

    public async Task RefreshTokenOnlyAsync(string? resource = null, string? tenantId = null)
    {
        await RunBusyAsync("Obtendo token de acesso (az account get-access-token)...", async ct =>
        {
            var outcome = await _cliService.GetAccessTokenAsync(resource, tenantId, ct);
            if (!outcome.IsSuccess || outcome.Value is null)
            {
                ShowBanner($"Não foi possível obter o token: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            if (string.IsNullOrWhiteSpace(resource) || resource.Contains("management.azure.com", StringComparison.OrdinalIgnoreCase))
            {
                CurrentToken = outcome.Value;
                Dashboard.UpdateToken(outcome.Value);
            }

            Auth.UpdateCurrentToken(outcome.Value);
            ShowBanner("Token obtido com sucesso!", BannerSeverity.Success);
        });
    }

    public void RebuildProfileCollections()
    {
        var active = State.Profiles.FirstOrDefault(p => p.Id == State.ActiveProfileId);
        ActiveProfileName = active?.Name ?? "Padrão";
        ActiveProfileColorHex = string.IsNullOrWhiteSpace(active?.ColorHex) ? "#0078D4" : active!.ColorHex;

        QuickProfiles.Clear();
        foreach (var p in State.Profiles.OrderByDescending(x => x.Id == State.ActiveProfileId).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            QuickProfiles.Add(new ProfileItemViewModel(p, p.Id == State.ActiveProfileId, id => _ = SwitchProfileAsync(id)));
        }

        Profiles.UpdateItems(QuickProfiles, _profileSwap.AzureConfigDir);
    }

    public Task SyncActiveProfileSnapshotAsync(CancellationToken ct = default)
        => _profileSwap.SyncActiveProfileFromLiveAsync(ct);

    public async Task ReloadStateAndReapplyAsync()
    {
        State = await _stateStore.LoadAsync();
        ApplyLoadedStateToViews();
    }

    private void UpdateTrayMenu(ManagedProfile? activeProfile, EntityMetadata? activeSubMeta)
    {
        var profileOptions = State.Profiles
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new TrayProfileOption(p.Id, p.Name, p.Id == State.ActiveProfileId))
            .ToList();

        var subOptions = Subscriptions.AllItems
            .Where(s => s.IsEnabled || s.IsDefault)
            .Select(s => new TraySubscriptionOption(s.Id, s.DisplayTitle, s.IsDefault, s.IsFavorite, s.TagLabel))
            .ToList();

        _trayService.UpdateMenu(activeProfile, ActiveAccount, activeSubMeta?.TagLabel, profileOptions, subOptions);
    }

    private void OnCommandLogged(CommandLogEntry entry)
    {
        Dispatcher.UIThread.Post(() =>
        {
            CommandLog.AddEntry(entry);
            ErrorLogsCount = CommandLog.ErrorCount;
        });
    }

    private void OnExternalAzureDirChanged(object? sender, string fileName)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _ = RefreshAllAsync(forceAzureRefresh: false, fromExternalSync: true);
        });
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _runner.CommandLogged -= OnCommandLogged;
        _watcher.ExternalChangeDetected -= OnExternalAzureDirChanged;
        _activeOperationCts?.Cancel();
        _activeOperationCts?.Dispose();
    }
}
