using Avalonia.Controls;
using AzCliManager.App.Views.Dialogs;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Services;

public sealed record ProfileDialogResult(
    string Name,
    string Description,
    string ColorHex,
    bool CloneCurrentLive,
    bool ActivateImmediately);

public sealed record ServicePrincipalDialogResult(
    string Name,
    string AppId,
    string TenantId,
    ServicePrincipalAuthType AuthType,
    string? PlaintextSecret,
    string? CertificatePath,
    bool AllowNoSubscriptions);

public interface IDeviceCodeSession : IDisposable
{
    void UpdateChallenge(DeviceCodeChallenge challenge);
    void UpdateStatus(string statusText);
    void Close();
}

public interface IDialogService
{
    Task<bool> ConfirmAsync(string title, string message, string confirmLabel = "Confirmar", bool isDanger = false);
    Task<EntityMetadata?> EditEntityMetadataAsync(string entityTitle, string entityId, EntityMetadata current);
    Task<ProfileDialogResult?> ShowProfileDialogAsync(ManagedProfile? existing = null);
    Task<ServicePrincipalDialogResult?> ShowServicePrincipalDialogAsync(SavedServicePrincipal? existing = null);
    IDeviceCodeSession OpenDeviceCodeDialog(Action onCancel);
}

public sealed class DialogService : IDialogService
{
    private readonly DesktopInteractionService _desktop;

    public DialogService(DesktopInteractionService desktop)
    {
        _desktop = desktop;
    }

    private Window? Owner => _desktop.GetMainWindow?.Invoke();

    public async Task<bool> ConfirmAsync(string title, string message, string confirmLabel = "Confirmar", bool isDanger = false)
    {
        var dialog = new ConfirmDialog(title, message, confirmLabel, isDanger);
        var owner = Owner;
        if (owner is not null && owner.IsVisible)
            return await dialog.ShowDialog<bool>(owner);

        dialog.Show();
        return false;
    }

    public async Task<EntityMetadata?> EditEntityMetadataAsync(string entityTitle, string entityId, EntityMetadata current)
    {
        var dialog = new EntityMetadataDialog(entityTitle, entityId, current);
        var owner = Owner;
        return owner is not null && owner.IsVisible
            ? await dialog.ShowDialog<EntityMetadata?>(owner)
            : null;
    }

    public async Task<ProfileDialogResult?> ShowProfileDialogAsync(ManagedProfile? existing = null)
    {
        var dialog = new ProfileDialog(existing);
        var owner = Owner;
        return owner is not null && owner.IsVisible
            ? await dialog.ShowDialog<ProfileDialogResult?>(owner)
            : null;
    }

    public async Task<ServicePrincipalDialogResult?> ShowServicePrincipalDialogAsync(SavedServicePrincipal? existing = null)
    {
        var dialog = new ServicePrincipalDialog(existing, _desktop);
        var owner = Owner;
        return owner is not null && owner.IsVisible
            ? await dialog.ShowDialog<ServicePrincipalDialogResult?>(owner)
            : null;
    }

    public IDeviceCodeSession OpenDeviceCodeDialog(Action onCancel)
    {
        var dialog = new DeviceCodeDialog(_desktop, onCancel);
        var owner = Owner;
        if (owner is not null && owner.IsVisible)
            dialog.Show(owner);
        else
            dialog.Show();

        return dialog;
    }
}
