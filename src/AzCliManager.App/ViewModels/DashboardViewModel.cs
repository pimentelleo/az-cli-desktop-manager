using System.Collections.ObjectModel;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly DesktopInteractionService _desktop;
    private AccessTokenInfo? _token;

    public ObservableCollection<SubscriptionItemViewModel> FavoriteSubscriptions { get; } = [];

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _userName = "Não conectado";
    [ObservableProperty] private string _userType = "Desconectado";
    [ObservableProperty] private string _subscriptionTitle = "Nenhuma subscription ativa";
    [ObservableProperty] private string _subscriptionSubtitle = string.Empty;
    [ObservableProperty] private string _subscriptionId = string.Empty;
    [ObservableProperty] private bool _hasSubscriptionTag;
    [ObservableProperty] private string _subscriptionTagLabel = string.Empty;
    [ObservableProperty] private string _subscriptionTagColorHex = "#0078D4";

    [ObservableProperty] private string _tenantTitle = "—";
    [ObservableProperty] private string _tenantId = string.Empty;
    [ObservableProperty] private string _cloudName = "AzureCloud";
    [ObservableProperty] private string _profileName = "Padrão";
    [ObservableProperty] private string _profileColorHex = "#0078D4";

    [ObservableProperty] private string _tokenStatusLabel = "Não verificado";
    [ObservableProperty] private string _tokenStatusColorHex = "#64748B";
    [ObservableProperty] private string _tokenExpiresLabel = "—";
    [ObservableProperty] private string _tokenRemainingLabel = "—";
    [ObservableProperty] private bool _hasToken;

    [ObservableProperty] private int _totalSubscriptions;
    [ObservableProperty] private int _favoriteCount;
    [ObservableProperty] private int _totalTenants;
    [ObservableProperty] private int _totalProfiles;
    [ObservableProperty] private string _defaultGroupLabel = "(não definido)";
    [ObservableProperty] private string _defaultLocationLabel = "(não definido)";
    [ObservableProperty] private bool _hasFavorites;

    public DashboardViewModel(MainWindowViewModel main, DesktopInteractionService desktop)
    {
        _main = main;
        _desktop = desktop;
    }

    public void UpdateContext(
        AzureAccount? activeAccount,
        EntityMetadata? subMeta,
        EntityMetadata? tenantMeta,
        ManagedProfile? activeProfile,
        string activeCloud,
        AccessTokenInfo? token,
        IReadOnlyList<SubscriptionItemViewModel> allSubscriptions,
        int tenantCount,
        int profileCount,
        IReadOnlyList<CliDefaultItem> defaults)
    {
        IsAuthenticated = activeAccount is not null;
        CloudName = activeCloud;
        ProfileName = activeProfile?.Name ?? "Padrão";
        ProfileColorHex = string.IsNullOrWhiteSpace(activeProfile?.ColorHex) ? "#0078D4" : activeProfile!.ColorHex;

        if (activeAccount is not null)
        {
            UserName = string.IsNullOrWhiteSpace(activeAccount.UserName) ? "Conta autenticada" : activeAccount.UserName;
            UserType = activeAccount.UserTypeDisplay;
            SubscriptionTitle = !string.IsNullOrWhiteSpace(subMeta?.Alias) ? subMeta.Alias! : activeAccount.Name;
            SubscriptionSubtitle = !string.IsNullOrWhiteSpace(subMeta?.Alias) ? activeAccount.Name : activeAccount.State;
            SubscriptionId = activeAccount.Id;
            HasSubscriptionTag = !string.IsNullOrWhiteSpace(subMeta?.TagLabel);
            SubscriptionTagLabel = subMeta?.TagLabel ?? string.Empty;
            SubscriptionTagColorHex = string.IsNullOrWhiteSpace(subMeta?.TagColorHex) ? "#0078D4" : subMeta!.TagColorHex!;
            TenantTitle = !string.IsNullOrWhiteSpace(tenantMeta?.Alias) ? tenantMeta.Alias! : activeAccount.TenantLabel;
            TenantId = activeAccount.TenantId;
        }
        else
        {
            UserName = "Nenhuma conta autenticada";
            UserType = "Desconectado";
            SubscriptionTitle = "Conecte-se ao Azure CLI";
            SubscriptionSubtitle = "Use Login via Navegador, Device Code ou Service Principal";
            SubscriptionId = string.Empty;
            HasSubscriptionTag = false;
            SubscriptionTagLabel = string.Empty;
            TenantTitle = "—";
            TenantId = string.Empty;
        }

        TotalSubscriptions = allSubscriptions.Count;
        TotalTenants = tenantCount;
        TotalProfiles = profileCount;

        var favs = allSubscriptions.Where(s => s.IsFavorite).OrderByDescending(s => s.IsDefault).ThenBy(s => s.DisplayTitle).ToList();
        FavoriteCount = favs.Count;
        HasFavorites = favs.Count > 0;
        FavoriteSubscriptions.Clear();
        foreach (var f in favs)
            FavoriteSubscriptions.Add(f);

        var grp = defaults.FirstOrDefault(d => d.Name.Equals("group", StringComparison.OrdinalIgnoreCase))?.Value;
        var loc = defaults.FirstOrDefault(d => d.Name.Equals("location", StringComparison.OrdinalIgnoreCase))?.Value;
        DefaultGroupLabel = string.IsNullOrWhiteSpace(grp) ? "(não definido)" : grp;
        DefaultLocationLabel = string.IsNullOrWhiteSpace(loc) ? "(não definido)" : loc;

        UpdateToken(token);
    }

    public void UpdateToken(AccessTokenInfo? token)
    {
        _token = token;
        HasToken = token is not null && !string.IsNullOrWhiteSpace(token.AccessToken);

        if (token is null)
        {
            TokenStatusLabel = IsAuthenticated ? "Não carregado" : "Sem sessão";
            TokenStatusColorHex = "#64748B";
            TokenExpiresLabel = "—";
            TokenRemainingLabel = "—";
            return;
        }

        var health = token.GetHealthState();
        (TokenStatusLabel, TokenStatusColorHex) = health switch
        {
            TokenHealthState.Valid => ("Token Válido", "#059669"),
            TokenHealthState.ExpiringSoon => ("Expirando em breve", "#D97706"),
            TokenHealthState.Expired => ("Token Expirado", "#DC2626"),
            _ => ("Desconhecido", "#64748B")
        };

        TokenExpiresLabel = token.ExpiresOn != default
            ? token.ExpiresOn.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss")
            : token.ExpiresOnRaw;

        var rem = token.Remaining;
        TokenRemainingLabel = rem <= TimeSpan.Zero
            ? "Expirado"
            : rem.TotalHours >= 1
                ? $"{(int)rem.TotalHours}h {rem.Minutes}m restantes"
                : $"{Math.Max(1, (int)rem.TotalMinutes)}m restantes";
    }

    [RelayCommand] private Task LoginBrowserAsync() => _main.LoginInteractiveAsync();
    [RelayCommand] private Task LoginDeviceCodeAsync() => _main.LoginWithDeviceCodeAsync();
    [RelayCommand] private Task RefreshAllAsync() => _main.RefreshAllAsync(forceAzureRefresh: false);
    [RelayCommand] private Task RefreshTokenAsync() => _main.RefreshTokenOnlyAsync();
    [RelayCommand] private Task LogoutAsync() => _main.LogoutAsync();
    [RelayCommand] private Task ClearCacheAsync() => _main.ClearAccountsAsync();

    [RelayCommand]
    private Task SwitchFavoriteAsync(SubscriptionItemViewModel item) => _main.SwitchSubscriptionAsync(item.Id);

    [RelayCommand]
    private async Task CopySubscriptionIdAsync()
    {
        if (string.IsNullOrWhiteSpace(SubscriptionId)) return;
        await _desktop.CopyToClipboardAsync(SubscriptionId);
        _main.ShowBanner("Subscription ID copiado para a área de transferência.", BannerSeverity.Success);
    }

    [RelayCommand]
    private async Task CopyTenantIdAsync()
    {
        if (string.IsNullOrWhiteSpace(TenantId)) return;
        await _desktop.CopyToClipboardAsync(TenantId);
        _main.ShowBanner("Tenant ID copiado para a área de transferência.", BannerSeverity.Success);
    }

    [RelayCommand]
    private async Task CopyAccessTokenAsync()
    {
        if (_token is null || string.IsNullOrWhiteSpace(_token.AccessToken)) return;
        await _desktop.CopyToClipboardAsync(_token.AccessToken);
        _main.ShowBanner("Access token copiado para a área de transferência.", BannerSeverity.Success);
    }

    [RelayCommand] private void GoToSubscriptions() => _main.SelectedSection = NavSection.Subscriptions;
    [RelayCommand] private void GoToProfiles() => _main.SelectedSection = NavSection.Profiles;
    [RelayCommand] private void GoToDefaults() => _main.SelectedSection = NavSection.Defaults;
    [RelayCommand] private void GoToAuth() => _main.SelectedSection = NavSection.Auth;
}
