using System.Collections.ObjectModel;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed partial class TenantsViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly IAppStateStore _stateStore;
    private readonly IDialogService _dialogs;
    private readonly DesktopInteractionService _desktop;

    private List<TenantItemViewModel> _allItems = [];
    public ObservableCollection<TenantItemViewModel> FilteredItems { get; } = [];

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _onlyFavorites;
    [ObservableProperty] private bool _allowNoSubscriptionsOnLogin = true;
    [ObservableProperty] private string _summaryText = "0 tenants";
    [ObservableProperty] private bool _isEmpty;

    public TenantsViewModel(
        MainWindowViewModel main,
        IAppStateStore stateStore,
        IDialogService dialogs,
        DesktopInteractionService desktop)
    {
        _main = main;
        _stateStore = stateStore;
        _dialogs = dialogs;
        _desktop = desktop;
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilters();
    partial void OnOnlyFavoritesChanged(bool value) => ApplyFilters();

    public void UpdateItems(IReadOnlyList<AzureTenant> tenants, Dictionary<string, EntityMetadata> metadataMap)
    {
        _allItems = tenants
            .Select(t =>
            {
                metadataMap.TryGetValue(t.TenantId, out var meta);
                return new TenantItemViewModel(t, meta ?? new EntityMetadata());
            })
            .OrderByDescending(t => t.IsActive)
            .ThenByDescending(t => t.IsFavorite)
            .ThenByDescending(t => t.SubscriptionCount)
            .ThenBy(t => t.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ApplyFilters();
    }

    private void ApplyFilters()
    {
        var query = SearchQuery?.Trim() ?? string.Empty;
        var filtered = _allItems.Where(item =>
        {
            if (OnlyFavorites && !item.IsFavorite)
                return false;

            if (!string.IsNullOrEmpty(query))
            {
                return item.EffectiveName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       item.TenantId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       (item.DefaultDomain?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                       (item.Alias?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                       (item.TagLabel?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);
            }

            return true;
        }).ToList();

        FilteredItems.Clear();
        foreach (var item in filtered)
            FilteredItems.Add(item);

        IsEmpty = FilteredItems.Count == 0;
        SummaryText = $"Exibindo {FilteredItems.Count} de {_allItems.Count} tenants";
    }

    [RelayCommand]
    private void ViewSubscriptions(TenantItemViewModel item)
        => _main.NavigateToSubscriptionsForTenant(item.TenantId);

    [RelayCommand]
    private Task LoginBrowserToTenantAsync(TenantItemViewModel item)
        => _main.LoginInteractiveAsync(item.TenantId, AllowNoSubscriptionsOnLogin);

    [RelayCommand]
    private Task LoginDeviceCodeToTenantAsync(TenantItemViewModel item)
        => _main.LoginWithDeviceCodeAsync(item.TenantId, AllowNoSubscriptionsOnLogin);

    [RelayCommand]
    private async Task ToggleFavoriteAsync(TenantItemViewModel item)
    {
        await _stateStore.UpdateAsync(state =>
        {
            if (!state.TenantMetadata.TryGetValue(item.TenantId, out var meta))
            {
                meta = new EntityMetadata();
                state.TenantMetadata[item.TenantId] = meta;
            }

            meta.IsFavorite = !meta.IsFavorite;
            if (meta.IsEmpty)
                state.TenantMetadata.Remove(item.TenantId);
        });

        await _main.ReloadStateAndReapplyAsync();
    }

    [RelayCommand]
    private async Task EditMetadataAsync(TenantItemViewModel item)
    {
        var updated = await _dialogs.EditEntityMetadataAsync(item.EffectiveName, item.TenantId, item.Metadata);
        if (updated is null)
            return;

        await _stateStore.UpdateAsync(state =>
        {
            if (updated.IsEmpty)
                state.TenantMetadata.Remove(item.TenantId);
            else
                state.TenantMetadata[item.TenantId] = updated;
        });

        await _main.ReloadStateAndReapplyAsync();
        _main.ShowBanner("Personalização do tenant salva.", BannerSeverity.Success);
    }

    [RelayCommand]
    private async Task CopyTenantIdAsync(TenantItemViewModel item)
    {
        await _desktop.CopyToClipboardAsync(item.TenantId);
        _main.ShowBanner($"Tenant ID copiado: {item.TenantId}", BannerSeverity.Success);
    }
}
