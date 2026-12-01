using System.Collections.ObjectModel;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed record TokenResourceOption(string Label, string ResourceUri)
{
    public override string ToString() => Label;
}

public sealed partial class AuthViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly IAzCliService _cliService;
    private readonly IAppStateStore _stateStore;
    private readonly ISecretProtector _secretProtector;
    private readonly IDialogService _dialogs;
    private readonly DesktopInteractionService _desktop;

    private AccessTokenInfo? _latestToken;

    public ObservableCollection<ServicePrincipalItemViewModel> ServicePrincipals { get; } = [];
    public IReadOnlyList<TokenResourceOption> TokenResources { get; } =
    [
        new("Azure Resource Manager (Padrão)", "https://management.azure.com/"),
        new("Microsoft Graph", "https://graph.microsoft.com/"),
        new("Azure Key Vault", "https://vault.azure.net/"),
        new("Azure Storage", "https://storage.azure.com/"),
        new("Customizado (usar campo abaixo)", string.Empty)
    ];

    [ObservableProperty] private string _loginTenantId = string.Empty;
    [ObservableProperty] private bool _allowNoSubscriptions;

    [ObservableProperty] private TokenResourceOption _selectedTokenResource;
    [ObservableProperty] private string _customTokenResource = string.Empty;
    [ObservableProperty] private string _tokenTenantOverride = string.Empty;
    [ObservableProperty] private bool _isCustomResourceSelected;

    [ObservableProperty] private bool _hasToken;
    [ObservableProperty] private bool _revealToken;
    [ObservableProperty] private string _tokenStatusLabel = "Nenhum token consultado";
    [ObservableProperty] private string _tokenStatusColorHex = "#64748B";
    [ObservableProperty] private string _tokenExpiresLabel = "—";
    [ObservableProperty] private string _tokenRemainingLabel = "—";
    [ObservableProperty] private string _tokenTenantLabel = "—";
    [ObservableProperty] private string _tokenSubscriptionLabel = "—";
    [ObservableProperty] private string _tokenResourceLabel = "—";
    [ObservableProperty] private string _tokenDisplayValue = string.Empty;
    [ObservableProperty] private bool _hasNoServicePrincipals = true;

    public AuthViewModel(
        MainWindowViewModel main,
        IAzCliService cliService,
        IAppStateStore stateStore,
        ISecretProtector secretProtector,
        IDialogService dialogs,
        DesktopInteractionService desktop)
    {
        _main = main;
        _cliService = cliService;
        _stateStore = stateStore;
        _secretProtector = secretProtector;
        _dialogs = dialogs;
        _desktop = desktop;
        _selectedTokenResource = TokenResources[0];
    }

    partial void OnSelectedTokenResourceChanged(TokenResourceOption value)
    {
        IsCustomResourceSelected = string.IsNullOrEmpty(value.ResourceUri);
    }

    partial void OnRevealTokenChanged(bool value)
    {
        UpdateTokenDisplayValue();
    }

    public void LoadServicePrincipals(IReadOnlyList<SavedServicePrincipal> items)
    {
        ServicePrincipals.Clear();
        foreach (var sp in items.OrderByDescending(s => s.LastUsedAt ?? DateTimeOffset.MinValue).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            ServicePrincipals.Add(new ServicePrincipalItemViewModel(sp));

        HasNoServicePrincipals = ServicePrincipals.Count == 0;
    }

    public void UpdateCurrentToken(AccessTokenInfo? token)
    {
        _latestToken = token;
        HasToken = token is not null && !string.IsNullOrWhiteSpace(token.AccessToken);

        if (token is null)
        {
            TokenStatusLabel = "Nenhum token consultado";
            TokenStatusColorHex = "#64748B";
            TokenExpiresLabel = "—";
            TokenRemainingLabel = "—";
            TokenTenantLabel = "—";
            TokenSubscriptionLabel = "—";
            TokenResourceLabel = "—";
            TokenDisplayValue = string.Empty;
            return;
        }

        var health = token.GetHealthState();
        (TokenStatusLabel, TokenStatusColorHex) = health switch
        {
            TokenHealthState.Valid => ("Válido", "#059669"),
            TokenHealthState.ExpiringSoon => ("Expirando em breve", "#D97706"),
            TokenHealthState.Expired => ("Expirado", "#DC2626"),
            _ => ("Desconhecido", "#64748B")
        };

        TokenExpiresLabel = token.ExpiresOn != default
            ? token.ExpiresOn.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss")
            : token.ExpiresOnRaw;

        var rem = token.Remaining;
        TokenRemainingLabel = rem <= TimeSpan.Zero
            ? "Expirado"
            : rem.TotalHours >= 1
                ? $"{(int)rem.TotalHours}h {rem.Minutes}m"
                : $"{Math.Max(1, (int)rem.TotalMinutes)}m";

        TokenTenantLabel = string.IsNullOrWhiteSpace(token.Tenant) ? "—" : token.Tenant;
        TokenSubscriptionLabel = string.IsNullOrWhiteSpace(token.Subscription) ? "—" : token.Subscription;
        TokenResourceLabel = token.Resource;
        UpdateTokenDisplayValue();
    }

    private void UpdateTokenDisplayValue()
    {
        if (_latestToken is null)
        {
            TokenDisplayValue = string.Empty;
            return;
        }

        TokenDisplayValue = RevealToken ? _latestToken.AccessToken : _latestToken.MaskedToken;
    }

    [RelayCommand]
    private Task LoginBrowserAsync()
        => _main.LoginInteractiveAsync(
            string.IsNullOrWhiteSpace(LoginTenantId) ? null : LoginTenantId.Trim(),
            AllowNoSubscriptions);

    [RelayCommand]
    private Task LoginDeviceCodeAsync()
        => _main.LoginWithDeviceCodeAsync(
            string.IsNullOrWhiteSpace(LoginTenantId) ? null : LoginTenantId.Trim(),
            AllowNoSubscriptions);

    [RelayCommand]
    private async Task AddServicePrincipalAsync()
    {
        var result = await _dialogs.ShowServicePrincipalDialogAsync();
        if (result is null)
            return;

        try
        {
            var entry = new SavedServicePrincipal
            {
                Name = result.Name,
                AppId = result.AppId,
                TenantId = result.TenantId,
                AuthType = result.AuthType,
                EncryptedSecret = result.AuthType == ServicePrincipalAuthType.ClientSecret && result.PlaintextSecret is not null
                    ? _secretProtector.Protect(result.PlaintextSecret)
                    : null,
                CertificatePath = result.AuthType == ServicePrincipalAuthType.CertificatePath
                    ? result.CertificatePath
                    : null,
                AllowNoSubscriptions = result.AllowNoSubscriptions,
                CreatedAt = DateTimeOffset.Now
            };

            await _stateStore.UpdateAsync(s => s.ServicePrincipals.Add(entry));
            await _main.ReloadStateAndReapplyAsync();
            _main.ShowBanner($"Service Principal \"{entry.Name}\" salvo com segurança.", BannerSeverity.Success);
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Falha ao salvar Service Principal: {ex.Message}", BannerSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task EditServicePrincipalAsync(ServicePrincipalItemViewModel item)
    {
        var result = await _dialogs.ShowServicePrincipalDialogAsync(item.Model);
        if (result is null)
            return;

        try
        {
            await _stateStore.UpdateAsync(s =>
            {
                var target = s.ServicePrincipals.FirstOrDefault(x => x.Id == item.Id);
                if (target is null)
                    return;

                target.Name = result.Name;
                target.AppId = result.AppId;
                target.TenantId = result.TenantId;
                target.AuthType = result.AuthType;
                target.AllowNoSubscriptions = result.AllowNoSubscriptions;

                if (result.AuthType == ServicePrincipalAuthType.ClientSecret)
                {
                    target.CertificatePath = null;
                    if (!string.IsNullOrEmpty(result.PlaintextSecret))
                        target.EncryptedSecret = _secretProtector.Protect(result.PlaintextSecret);
                }
                else
                {
                    target.EncryptedSecret = null;
                    target.CertificatePath = result.CertificatePath;
                }
            });

            await _main.ReloadStateAndReapplyAsync();
            _main.ShowBanner($"Service Principal \"{result.Name}\" atualizado.", BannerSeverity.Success);
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Falha ao atualizar Service Principal: {ex.Message}", BannerSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task DeleteServicePrincipalAsync(ServicePrincipalItemViewModel item)
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Excluir Service Principal",
            $"Remover \"{item.Name}\" ({item.AppId}) da lista salva localmente?",
            confirmLabel: "Excluir",
            isDanger: true);

        if (!confirmed)
            return;

        await _stateStore.UpdateAsync(s => s.ServicePrincipals.RemoveAll(x => x.Id == item.Id));
        await _main.ReloadStateAndReapplyAsync();
        _main.ShowBanner($"Service Principal \"{item.Name}\" removido.", BannerSeverity.Success);
    }

    [RelayCommand]
    private async Task ConnectServicePrincipalAsync(ServicePrincipalItemViewModel item)
    {
        string credential;
        try
        {
            if (item.Model.AuthType == ServicePrincipalAuthType.ClientSecret)
            {
                if (string.IsNullOrWhiteSpace(item.Model.EncryptedSecret))
                {
                    _main.ShowBanner("Client Secret ausente para este Service Principal. Edite-o para informar o segredo.", BannerSeverity.Error);
                    return;
                }

                credential = _secretProtector.Unprotect(item.Model.EncryptedSecret);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(item.Model.CertificatePath))
                {
                    _main.ShowBanner("Caminho do certificado não configurado.", BannerSeverity.Error);
                    return;
                }

                credential = item.Model.CertificatePath;
            }
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Não foi possível descriptografar o secret via DPAPI: {ex.Message}", BannerSeverity.Error);
            return;
        }

        OperationOutcome outcome = OperationOutcome.Ok();
        await _main.RunBusyAsync($"Autenticando Service Principal \"{item.Name}\"...", async ct =>
        {
            outcome = await _cliService.LoginWithServicePrincipalAsync(
                item.AppId,
                credential,
                item.TenantId,
                item.AllowNoSubscriptions,
                ct);

            if (outcome.IsSuccess)
                await _main.SyncActiveProfileSnapshotAsync(ct);
        }, cancellable: true);

        if (!outcome.IsSuccess)
        {
            _main.ShowBanner($"Falha no login via Service Principal: {outcome.ErrorMessage}", BannerSeverity.Error);
            return;
        }

        await _stateStore.UpdateAsync(s =>
        {
            var sp = s.ServicePrincipals.FirstOrDefault(x => x.Id == item.Id);
            if (sp is not null)
                sp.LastUsedAt = DateTimeOffset.Now;
        });

        _main.ShowBanner($"Conectado via Service Principal \"{item.Name}\"!", BannerSeverity.Success);
        await _main.RefreshAllAsync(forceAzureRefresh: false);
    }

    [RelayCommand]
    private Task FetchTokenAsync()
    {
        var resource = IsCustomResourceSelected
            ? CustomTokenResource.Trim()
            : SelectedTokenResource.ResourceUri;

        var tenant = string.IsNullOrWhiteSpace(TokenTenantOverride) ? null : TokenTenantOverride.Trim();
        return _main.RefreshTokenOnlyAsync(string.IsNullOrWhiteSpace(resource) ? null : resource, tenant);
    }

    [RelayCommand]
    private void ToggleRevealToken() => RevealToken = !RevealToken;

    [RelayCommand]
    private async Task CopyTokenAsync()
    {
        if (_latestToken is null || string.IsNullOrWhiteSpace(_latestToken.AccessToken))
            return;

        await _desktop.CopyToClipboardAsync(_latestToken.AccessToken);
        _main.ShowBanner("Access token copiado para a área de transferência.", BannerSeverity.Success);
    }

    [RelayCommand] private Task LogoutAsync() => _main.LogoutAsync();
    [RelayCommand] private Task ClearAccountsAsync() => _main.ClearAccountsAsync();
}
