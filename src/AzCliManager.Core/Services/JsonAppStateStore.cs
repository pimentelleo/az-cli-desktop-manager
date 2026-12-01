using System.Text.Json;
using System.Text.Json.Serialization;
using AzCliManager.Core.Models;

namespace AzCliManager.Core.Services;

public interface IAppStateStore
{
    string DataDirectory { get; }
    Task<PersistedAppState> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(PersistedAppState state, CancellationToken ct = default);
    Task<PersistedAppState> UpdateAsync(Action<PersistedAppState> mutate, CancellationToken ct = default);
}

public sealed class JsonAppStateStore : IAppStateStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _stateFilePath;
    private PersistedAppState? _cached;

    public string DataDirectory { get; }

    public JsonAppStateStore(string? dataDirectory = null)
    {
        DataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AzCliDesktopManager")
            : dataDirectory;

        _stateFilePath = Path.Combine(DataDirectory, "state.json");
    }

    public async Task<PersistedAppState> LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_cached is not null)
                return _cached;

            _cached = await ReadFromDiskUnsafeAsync(ct).ConfigureAwait(false);
            return _cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(PersistedAppState state, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _cached = state;
            await WriteToDiskUnsafeAsync(state, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PersistedAppState> UpdateAsync(Action<PersistedAppState> mutate, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var current = _cached ?? await ReadFromDiskUnsafeAsync(ct).ConfigureAwait(false);
            mutate(current);
            _cached = current;
            await WriteToDiskUnsafeAsync(current, ct).ConfigureAwait(false);
            return current;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<PersistedAppState> ReadFromDiskUnsafeAsync(CancellationToken ct)
    {
        if (!File.Exists(_stateFilePath))
            return new PersistedAppState();

        try
        {
            var json = await File.ReadAllTextAsync(_stateFilePath, ct).ConfigureAwait(false);
            var state = JsonSerializer.Deserialize<PersistedAppState>(json, SerializerOptions);
            return Normalize(state ?? new PersistedAppState());
        }
        catch
        {
            // Preserve unreadable file for user inspection instead of overwriting silently
            var backupPath = _stateFilePath + $".corrupt-{DateTime.Now:yyyyMMddHHmmss}.bak";
            try { File.Copy(_stateFilePath, backupPath, overwrite: true); } catch { }
            return new PersistedAppState();
        }
    }

    private async Task WriteToDiskUnsafeAsync(PersistedAppState state, CancellationToken ct)
    {
        Directory.CreateDirectory(DataDirectory);
        var json = JsonSerializer.Serialize(state, SerializerOptions);
        var tempPath = _stateFilePath + ".tmp";
        await File.WriteAllTextAsync(tempPath, json, ct).ConfigureAwait(false);
        File.Move(tempPath, _stateFilePath, overwrite: true);
    }

    private static PersistedAppState Normalize(PersistedAppState state)
    {
        state.Settings ??= new AppSettings();
        state.Profiles ??= [];
        state.ServicePrincipals ??= [];
        state.SubscriptionMetadata = new Dictionary<string, EntityMetadata>(
            state.SubscriptionMetadata ?? new Dictionary<string, EntityMetadata>(),
            StringComparer.OrdinalIgnoreCase);
        state.TenantMetadata = new Dictionary<string, EntityMetadata>(
            state.TenantMetadata ?? new Dictionary<string, EntityMetadata>(),
            StringComparer.OrdinalIgnoreCase);
        return state;
    }
}
