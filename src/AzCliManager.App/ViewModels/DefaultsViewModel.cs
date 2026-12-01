using System.Collections.ObjectModel;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed partial class DefaultsViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly IAzCliService _cliService;

    public ObservableCollection<CliDefaultItem> Defaults { get; } = [];
    public ObservableCollection<string> AvailableResourceGroups { get; } = [];
    public ObservableCollection<string> AvailableLocations { get; } = [];

    [ObservableProperty] private string _defaultGroup = string.Empty;
    [ObservableProperty] private string _defaultLocation = string.Empty;
    [ObservableProperty] private string _customKey = string.Empty;
    [ObservableProperty] private string _customValue = string.Empty;
    [ObservableProperty] private bool _hasNoDefaults = true;
    [ObservableProperty] private string _groupsLoadedHint = string.Empty;
    [ObservableProperty] private string _locationsLoadedHint = string.Empty;

    public DefaultsViewModel(MainWindowViewModel main, IAzCliService cliService)
    {
        _main = main;
        _cliService = cliService;
    }

    public void UpdateItems(IReadOnlyList<CliDefaultItem> items)
    {
        Defaults.Clear();
        foreach (var d in items.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            Defaults.Add(d);

        HasNoDefaults = Defaults.Count == 0;
        DefaultGroup = items.FirstOrDefault(x => x.Name.Equals("group", StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
        DefaultLocation = items.FirstOrDefault(x => x.Name.Equals("location", StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
    }

    [RelayCommand]
    private async Task LoadResourceGroupsAsync()
    {
        await _main.RunBusyAsync("Carregando Resource Groups da subscription ativa...", async ct =>
        {
            var outcome = await _cliService.ListResourceGroupsAsync(ct);
            if (!outcome.IsSuccess || outcome.Value is null)
            {
                _main.ShowBanner($"Erro ao carregar Resource Groups: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            AvailableResourceGroups.Clear();
            foreach (var rg in outcome.Value)
                AvailableResourceGroups.Add(rg.Name);

            GroupsLoadedHint = $"{AvailableResourceGroups.Count} Resource Groups carregados.";
            _main.ShowBanner($"{AvailableResourceGroups.Count} Resource Groups carregados da subscription ativa.", BannerSeverity.Success);
        }, cancellable: true);
    }

    [RelayCommand]
    private async Task LoadLocationsAsync()
    {
        await _main.RunBusyAsync("Carregando regiões Azure disponíveis...", async ct =>
        {
            var outcome = await _cliService.ListLocationsAsync(ct);
            if (!outcome.IsSuccess || outcome.Value is null)
            {
                _main.ShowBanner($"Erro ao carregar regiões: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            AvailableLocations.Clear();
            foreach (var loc in outcome.Value)
                AvailableLocations.Add(loc.Name);

            LocationsLoadedHint = $"{AvailableLocations.Count} regiões carregadas.";
            _main.ShowBanner($"{AvailableLocations.Count} regiões Azure carregadas.", BannerSeverity.Success);
        }, cancellable: true);
    }

    [RelayCommand]
    private async Task SavePrimaryDefaultsAsync()
    {
        var payload = new Dictionary<string, string>
        {
            ["group"] = DefaultGroup?.Trim() ?? string.Empty,
            ["location"] = DefaultLocation?.Trim() ?? string.Empty
        };

        await ApplyDefaultsAsync(payload, "Defaults de Resource Group e Location atualizados!");
    }

    [RelayCommand]
    private Task ClearGroupAsync()
    {
        DefaultGroup = string.Empty;
        return ApplyDefaultsAsync(new Dictionary<string, string> { ["group"] = string.Empty }, "Resource Group padrão removido.");
    }

    [RelayCommand]
    private Task ClearLocationAsync()
    {
        DefaultLocation = string.Empty;
        return ApplyDefaultsAsync(new Dictionary<string, string> { ["location"] = string.Empty }, "Location padrão removida.");
    }

    [RelayCommand]
    private async Task AddCustomDefaultAsync()
    {
        var key = CustomKey?.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            _main.ShowBanner("Informe a chave do default (ex: acr, vm, web, vnet).", BannerSeverity.Warning);
            return;
        }

        await ApplyDefaultsAsync(
            new Dictionary<string, string> { [key] = CustomValue?.Trim() ?? string.Empty },
            $"Default '{key}' atualizado.");

        CustomKey = string.Empty;
        CustomValue = string.Empty;
    }

    [RelayCommand]
    private Task RemoveDefaultAsync(CliDefaultItem item)
        => ApplyDefaultsAsync(
            new Dictionary<string, string> { [item.Name] = string.Empty },
            $"Default '{item.Name}' removido.");

    private async Task ApplyDefaultsAsync(IDictionary<string, string> defaults, string successMessage)
    {
        await _main.RunBusyAsync("Aplicando defaults no Azure CLI...", async ct =>
        {
            var outcome = await _cliService.SetDefaultsAsync(defaults, ct);
            if (!outcome.IsSuccess)
            {
                _main.ShowBanner($"Falha ao atualizar defaults: {outcome.ErrorMessage}", BannerSeverity.Error);
                return;
            }

            await _main.SyncActiveProfileSnapshotAsync(ct);
            _main.ShowBanner(successMessage, BannerSeverity.Success);
        });

        await _main.RefreshAllAsync(forceAzureRefresh: false);
    }
}
