using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Views.Dialogs;

public partial class ServicePrincipalDialog : Window
{
    private readonly DesktopInteractionService? _desktop;
    private readonly bool _isEditingExistingSecret;

    public ServicePrincipalDialog()
    {
        InitializeComponent();
        AuthTypeCombo.SelectedIndex = 0;
    }

    public ServicePrincipalDialog(SavedServicePrincipal? existing, DesktopInteractionService desktop) : this()
    {
        _desktop = desktop;
        if (existing is not null)
        {
            Title = "Editar Service Principal";
            HeaderText.Text = "Editar Service Principal";
            SaveButton.Content = "Salvar Alterações";
            NameBox.Text = existing.Name;
            AppIdBox.Text = existing.AppId;
            TenantIdBox.Text = existing.TenantId;
            AuthTypeCombo.SelectedIndex = existing.AuthType == ServicePrincipalAuthType.CertificatePath ? 1 : 0;
            CertPathBox.Text = existing.CertificatePath ?? string.Empty;
            AllowNoSubsCheck.IsChecked = existing.AllowNoSubscriptions;

            if (existing.AuthType == ServicePrincipalAuthType.ClientSecret &&
                !string.IsNullOrWhiteSpace(existing.EncryptedSecret))
            {
                _isEditingExistingSecret = true;
                SecretLabel.Text = "Client Secret (deixe em branco para manter o atual)";
                SecretBox.PlaceholderText = "•••••••• (mantém o secret criptografado atual)";
            }

            UpdateAuthPanels();
        }
    }

    private void OnAuthTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateAuthPanels();
    }

    private void UpdateAuthPanels()
    {
        if (SecretPanel is null || CertPanel is null)
            return;

        var isCert = AuthTypeCombo.SelectedIndex == 1;
        SecretPanel.IsVisible = !isCert;
        CertPanel.IsVisible = isCert;
    }

    private async void OnBrowseCertClick(object? sender, RoutedEventArgs e)
    {
        if (_desktop is null)
            return;

        var path = await _desktop.PickFileAsync(
            "Selecionar certificado do Service Principal",
            [new FilePickerFileType("Certificados") { Patterns = ["*.pem", "*.pfx", "*.cer", "*.*"] }]);

        if (!string.IsNullOrWhiteSpace(path))
            CertPathBox.Text = path;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim();
        var appId = AppIdBox.Text?.Trim();
        var tenantId = TenantIdBox.Text?.Trim();
        var authType = AuthTypeCombo.SelectedIndex == 1
            ? ServicePrincipalAuthType.CertificatePath
            : ServicePrincipalAuthType.ClientSecret;

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(tenantId))
        {
            ShowError("Preencha Nome, App ID e Tenant ID.");
            return;
        }

        string? secret = null;
        string? certPath = null;

        if (authType == ServicePrincipalAuthType.ClientSecret)
        {
            secret = SecretBox.Text;
            if (string.IsNullOrWhiteSpace(secret) && !_isEditingExistingSecret)
            {
                ShowError("Informe o Client Secret.");
                return;
            }
        }
        else
        {
            certPath = CertPathBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(certPath))
            {
                ShowError("Informe o caminho do certificado.");
                return;
            }
        }

        Close(new ServicePrincipalDialogResult(
            Name: name,
            AppId: appId,
            TenantId: tenantId,
            AuthType: authType,
            PlaintextSecret: string.IsNullOrWhiteSpace(secret) ? null : secret,
            CertificatePath: certPath,
            AllowNoSubscriptions: AllowNoSubsCheck.IsChecked == true));
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}
