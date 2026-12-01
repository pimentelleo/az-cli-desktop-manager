using System.Collections.ObjectModel;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed record FilterOption(string Key, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class SubscriptionsViewModel : ObservableObject
{
    private readonly MainWindowViewModel _main;
    private readonly IAzCliService _cliService;
    private readonly IAppStateStore _stateStore;
    private readonly IDialogService _dialogs;
    private readonly DesktopInteractionService _desktop;

    public List<SubscriptionItemViewModel> AllItems { get; private set; } = [];
    public ObservableCollection<SubscriptionItemViewModel> FilteredItems { get; } = [];
    public ObservableCollection<FilterOption> TenantFilterOptions { get; } = [];
    public ObservableCollection<FilterOption> TagFilterOptions { get; } = [];

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _onlyFavorites;
    [ObservableProperty] private bool _onlyEnabled = true;
    [ObservableProperty] private FilterOption? _selectedTenantFilter;
    [ObservableProperty] private FilterOption? _selectedTagFilter;
    [ObservableProperty] private string _summaryText = "0 subscriptions";
    [ObservableProperty] private bool _isEmpty;

    public SubscriptionsViewModel(
        MainWindowViewModel main,
        IAzCliService cliService,
        IAppStateStore stateStore,
        IDialogService dialogs,
        DesktopInteractionService desktop)
    {
        _main = main;
        _cliService = cliService;
        _stateStore = stateStore;
        _dialogs = dialogs;
        _desktop = desktop;
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilters();
    partial void OnOnlyFavoritesChanged(bool value) => ApplyFilters();
    partial void OnOnlyEnabledChanged(bool value) => ApplyFilters();
    partial void OnSelectedTenantFilterChanged(FilterOption? value) => ApplyFilters();
    partial void OnSelectedTagFilterChanged(FilterOption? value) => ApplyFilters();

    public void UpdateItems(
        IReadOnlyList<AzureAccount> accounts,
        Dictionary<string, EntityMetadata> metadataMap,
        IReadOnlyList<AzureTenant> tenants)
    {
        AllItems = accounts
            .Select(acc =>
            {
                metadataMap.TryGetValue(acc.Id, out var meta);
                return new SubscriptionItemViewModel(acc, meta ?? new EntityMetadata());
            })
            .OrderByDescending(i => i.IsDefault)
            .ThenByDescending(i => i.IsFavorite)
            .ThenBy(i => i.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var prevTenantKey = SelectedTenantFilter?.Key ?? string.Empty;
        TenantFilterOptions.Clear();
        TenantFilterOptions.Add(new FilterOption(string.Empty, "Todos os tenants"));
        var tenantLookup = tenants.ToDictionary(t => t.TenantId, t => t.EffectiveName, StringComparer.OrdinalIgnoreCase);

        foreach (var tid in accounts.Select(a => a.TenantId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var label = tenantLookup.TryGetValue(tid, out var name) ? name : tid;
            TenantFilterOptions.Add(new FilterOption(tid, label));
        }

        SelectedTenantFilter = TenantFilterOptions.FirstOrDefault(o => o.Key.Equals(prevTenantKey, StringComparison.OrdinalIgnoreCase))
            ?? TenantFilterOptions[0];

        var prevTagKey = SelectedTagFilter?.Key ?? string.Empty;
        TagFilterOptions.Clear();
        TagFilterOptions.Add(new FilterOption(string.Empty, "Todas as tags"));
        foreach (var tag in AllItems.Select(i => i.TagLabel).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t))
        {
            TagFilterOptions.Add(new FilterOption(tag!, tag!));
        }

        SelectedTagFilter = TagFilterOptions.FirstOrDefault(o => o.Key.Equals(prevTagKey, StringComparison.OrdinalIgnoreCase))
            ?? TagFilterOptions[0];

        ApplyFilters();
    }

    public void SelectTenantFilter(string tenantId)
    {
        var match = TenantFilterOptions.FirstOrDefault(o => o.Key.Equals(tenantId, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
            SelectedTenantFilter = match;
    }

    private void ApplyFilters()
    {
        var query = SearchQuery?.Trim() ?? string.Empty;
        var tenantKey = SelectedTenantFilter?.Key ?? string.Empty;
        var tagKey = SelectedTagFilter?.Key ?? string.Empty;

        var filtered = AllItems.Where(item =>
        {
            if (OnlyFavorites && !item.IsFavorite)
                return false;
            if (OnlyEnabled && !item.IsEnabled && !item.IsDefault)
                return false;
            if (!string.IsNullOrEmpty(tenantKey) && !item.TenantId.Equals(tenantKey, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrEmpty(tagKey) && !string.Equals(item.TagLabel, tagKey, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!string.IsNullOrEmpty(query))
            {
                return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       item.TenantId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       item.TenantLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       (item.Alias?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                       (item.TagLabel?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);
            }

            return true;
        }).ToList();

        FilteredItems.Clear();
        foreach (var item in filtered)
            FilteredItems.Add(item);

        IsEmpty = FilteredItems.Count == 0;
        SummaryText = $"Exibindo {FilteredItems.Count} de {AllItems.Count} subscriptions";
    }

    [RelayCommand]
    private void ClearFilters()
    {
        SearchQuery = string.Empty;
        OnlyFavorites = false;
        OnlyEnabled = false;
        if (TenantFilterOptions.Count > 0) SelectedTenantFilter = TenantFilterOptions[0];
        if (TagFilterOptions.Count > 0) SelectedTagFilter = TagFilterOptions[0];
    }

    [RelayCommand]
    private Task RefreshFromCacheAsync() => _main.RefreshAllAsync(forceAzureRefresh: false);

    [RelayCommand]
    private Task RefreshFromAzureAsync() => _main.RefreshAllAsync(forceAzureRefresh: true);

    [RelayCommand]
    private Task ActivateSubscriptionAsync(SubscriptionItemViewModel item)
        => _main.SwitchSubscriptionAsync(item.Id);

    [RelayCommand]
    private async Task ToggleFavoriteAsync(SubscriptionItemViewModel item)
    {
        await _stateStore.UpdateAsync(state =>
        {
            if (!state.SubscriptionMetadata.TryGetValue(item.Id, out var meta))
            {
                meta = new EntityMetadata();
                state.SubscriptionMetadata[item.Id] = meta;
            }

            meta.IsFavorite = !meta.IsFavorite;
            if (meta.IsEmpty)
                state.SubscriptionMetadata.Remove(item.Id);
        });

        await _main.ReloadStateAndReapplyAsync();
    }

    [RelayCommand]
    private async Task EditMetadataAsync(SubscriptionItemViewModel item)
    {
        var updated = await _dialogs.EditEntityMetadataAsync(item.Name, item.Id, item.Metadata);
        if (updated is null)
            return;

        await _stateStore.UpdateAsync(state =>
        {
            if (updated.IsEmpty)
                state.SubscriptionMetadata.Remove(item.Id);
            else
                state.SubscriptionMetadata[item.Id] = updated;
        });

        await _main.ReloadStateAndReapplyAsync();
        _main.ShowBanner("Personalização da subscription salva.", BannerSeverity.Success);
    }

    [RelayCommand]
    private async Task CopyIdAsync(SubscriptionItemViewModel item)
    {
        await _desktop.CopyToClipboardAsync(item.Id);
        _main.ShowBanner($"Subscription ID copiado: {item.Id}", BannerSeverity.Success);
    }
}
