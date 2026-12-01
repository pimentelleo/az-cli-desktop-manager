using System.Collections.ObjectModel;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed partial class CloudsViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly IAzCliService _cliService;
    private readonly IDialogService _dialogs;

    public ObservableCollection<CloudItemViewModel> Clouds { get; } = [];

    [ObservableProperty] private string _activeCloudName = "AzureCloud";

    public CloudsViewModel(MainWindowViewModel main, IAzCliService cliService, IDialogService dialogs)
    {
        _main = main;
        _cliService = cliService;
        _dialogs = dialogs;
    }

    public void UpdateItems(IReadOnlyList<AzureCloud> clouds)
    {
        Clouds.Clear();
        foreach (var cloud in clouds.OrderByDescending(c => c.IsActive).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            Clouds.Add(new CloudItemViewModel(cloud));

        ActiveCloudName = clouds.FirstOrDefault(c => c.IsActive)?.Name ?? "AzureCloud";
    }

    [RelayCommand]
    private async Task ActivateCloudAsync(CloudItemViewModel item)
    {
        if (item.IsActive)
            return;

        var confirmed = await _dialogs.ConfirmAsync(
            "Trocar Nuvem Azure",
            $"Alterar a nuvem ativa do Azure CLI para \"{item.Name}\"?\n\nAviso: ao alternar para outra nuvem soberana, você poderá precisar executar um novo login na nuvem selecionada.",
            confirmLabel: $"Ativar {item.Name}",
            isDanger: false);

        if (!confirmed)
            return;

        await _main.RunBusyAsync($"Alternando nuvem para {item.Name}...", async ct =>
        {
            var outcome = await _cliService.SetCloudAsync(item.Name, ct);
            if (!outcome.IsSuccess)
            {
                _main.ShowBanner($"Falha ao trocar nuvem: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            await _main.SyncActiveProfileSnapshotAsync(ct);
            _main.ShowBanner($"Nuvem ativa alterada para {item.Name}.", BannerSeverity.Success);
        });

        await _main.RefreshAllAsync(forceAzureRefresh: false);
    }
}
