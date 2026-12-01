using System.Collections.ObjectModel;
using AzCliManager.App.Services;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed partial class ProfilesViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly IProfileSwapService _profileSwap;
    private readonly IDialogService _dialogs;

    public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];

    [ObservableProperty] private string _azureConfigDir = string.Empty;

    public ProfilesViewModel(MainWindowViewModel main, IProfileSwapService profileSwap, IDialogService dialogs)
    {
        _main = main;
        _profileSwap = profileSwap;
        _dialogs = dialogs;
    }

    public void UpdateItems(IEnumerable<ProfileItemViewModel> items, string azureConfigDir)
    {
        AzureConfigDir = azureConfigDir;
        Profiles.Clear();
        foreach (var item in items)
            Profiles.Add(item);
    }

    [RelayCommand]
    private async Task CreateProfileAsync()
    {
        var result = await _dialogs.ShowProfileDialogAsync();
        if (result is null)
            return;

        try
        {
            await _main.RunBusyAsync($"Criando perfil \"{result.Name}\"...", async ct =>
            {
                await _profileSwap.CreateProfileAsync(
                    result.Name,
                    result.Description,
                    result.ColorHex,
                    result.CloneCurrentLive,
                    result.ActivateImmediately,
                    ct);
            });

            _main.ShowBanner(
                result.ActivateImmediately
                    ? $"Perfil \"{result.Name}\" criado e ativado em ~/.azure!"
                    : $"Perfil \"{result.Name}\" criado com sucesso!",
                BannerSeverity.Success);

            await _main.RefreshAllAsync(forceAzureRefresh: false);
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Erro ao criar perfil: {ex.Message}", BannerSeverity.Error);
        }
    }

    [RelayCommand]
    private Task ActivateProfileAsync(ProfileItemViewModel item)
        => _main.SwitchProfileAsync(item.Id);

    [RelayCommand]
    private async Task EditProfileAsync(ProfileItemViewModel item)
    {
        var result = await _dialogs.ShowProfileDialogAsync(item.Profile);
        if (result is null)
            return;

        try
        {
            await _profileSwap.UpdateProfileMetadataAsync(item.Id, result.Name, result.Description, result.ColorHex);
            await _main.ReloadStateAndReapplyAsync();
            _main.ShowBanner($"Perfil \"{result.Name}\" atualizado.", BannerSeverity.Success);
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Erro ao editar perfil: {ex.Message}", BannerSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task DeleteProfileAsync(ProfileItemViewModel item)
    {
        if (item.IsActive)
        {
            _main.ShowBanner("Troque para outro perfil antes de excluir o perfil ativo.", BannerSeverity.Warning);
            return;
        }

        var confirmed = await _dialogs.ConfirmAsync(
            "Excluir Perfil",
            $"Excluir o perfil \"{item.Name}\" e sua cópia isolada de credenciais? Esta ação não afeta o perfil atualmente ativo.",
            confirmLabel: "Excluir Perfil",
            isDanger: true);

        if (!confirmed)
            return;

        try
        {
            await _profileSwap.DeleteProfileAsync(item.Id);
            await _main.ReloadStateAndReapplyAsync();
            _main.ShowBanner($"Perfil \"{item.Name}\" excluído.", BannerSeverity.Success);
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Erro ao excluir perfil: {ex.Message}", BannerSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task SyncCurrentSnapshotAsync()
    {
        try
        {
            await _main.RunBusyAsync("Salvando snapshot de ~/.azure no perfil ativo...", async ct =>
            {
                await _profileSwap.SyncActiveProfileFromLiveAsync(ct);
            });
            _main.ShowBanner("Snapshot do perfil ativo atualizado com sucesso.", BannerSeverity.Success);
        }
        catch (Exception ex)
        {
            _main.ShowBanner($"Falha ao sincronizar snapshot: {ex.Message}", BannerSeverity.Error);
        }
    }
}
