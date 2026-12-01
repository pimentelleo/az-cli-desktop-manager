using System.Collections.ObjectModel;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;
using AzCliManager.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzCliManager.App.ViewModels;

public sealed partial class CommandLogViewModel : ObservableObject
{
    private readonly IAzCliRunner _runner;
    private readonly DesktopInteractionService _desktop;
    private readonly List<CommandLogItemViewModel> _allEntries = [];

    public ObservableCollection<CommandLogItemViewModel> FilteredEntries { get; } = [];

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _onlyErrors;
    [ObservableProperty] private CommandLogItemViewModel? _selectedEntry;
    [ObservableProperty] private string _summaryText = "0 comandos registrados";
    [ObservableProperty] private bool _isEmpty = true;

    public int ErrorCount => _allEntries.Count(e => !e.IsSuccess && !e.WasCancelled);
    public event Action<int>? ErrorCountChanged;

    public CommandLogViewModel(IAzCliRunner runner, DesktopInteractionService desktop)
    {
        _runner = runner;
        _desktop = desktop;

        foreach (var existing in runner.GetCommandHistory())
            _allEntries.Add(new CommandLogItemViewModel(existing));

        ApplyFilter();
    }

    partial void OnSearchQueryChanged(string value) => ApplyFilter();
    partial void OnOnlyErrorsChanged(bool value) => ApplyFilter();

    public void AddEntry(CommandLogEntry entry)
    {
        var vm = new CommandLogItemViewModel(entry);
        _allEntries.Insert(0, vm);

        var max = Math.Max(10, _runner.MaxLogEntries);
        while (_allEntries.Count > max)
            _allEntries.RemoveAt(_allEntries.Count - 1);

        ApplyFilter();
        SelectedEntry ??= FilteredEntries.FirstOrDefault();
        ErrorCountChanged?.Invoke(ErrorCount);
    }

    private void ApplyFilter()
    {
        var query = SearchQuery?.Trim() ?? string.Empty;
        var filtered = _allEntries.Where(e =>
        {
            if (OnlyErrors && (e.IsSuccess || e.WasCancelled))
                return false;

            if (!string.IsNullOrEmpty(query))
            {
                return e.SanitizedCommand.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       e.Stdout.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       e.Stderr.Contains(query, StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }).ToList();

        FilteredEntries.Clear();
        foreach (var item in filtered)
            FilteredEntries.Add(item);

        IsEmpty = FilteredEntries.Count == 0;
        SummaryText = $"{FilteredEntries.Count} de {_allEntries.Count} comandos ({ErrorCount} com erro)";
    }

    [RelayCommand]
    private void ClearLogs()
    {
        _runner.ClearCommandHistory();
        _allEntries.Clear();
        SelectedEntry = null;
        ApplyFilter();
        ErrorCountChanged?.Invoke(0);
    }

    [RelayCommand]
    private async Task CopyCommandAsync()
    {
        if (SelectedEntry is null) return;
        await _desktop.CopyToClipboardAsync(SelectedEntry.SanitizedCommand);
    }

    [RelayCommand]
    private async Task CopyOutputAsync()
    {
        if (SelectedEntry is null) return;
        var text = $"Comando: {SelectedEntry.SanitizedCommand}\nStatus: {SelectedEntry.StatusLabel} ({SelectedEntry.DurationLabel})\n\n--- STDOUT ---\n{SelectedEntry.Stdout}\n\n--- STDERR ---\n{SelectedEntry.Stderr}";
        await _desktop.CopyToClipboardAsync(text);
    }
}
