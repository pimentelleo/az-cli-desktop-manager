namespace AzCliManager.Core.Services;

public interface IAzureDirWatcher : IDisposable
{
    string AzureConfigDir { get; }
    bool IsWatching { get; }
    event EventHandler<string>? ExternalChangeDetected;

    void Start(int debounceMs = 750);
    void Stop();
    IDisposable BeginInternalOperation();
}

public sealed class AzureDirWatcher : IAzureDirWatcher
{
    private static readonly HashSet<string> WatchedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "azureProfile.json",
        "config",
        "clouds.config",
        "msal_token_cache.bin",
        "msal_token_cache.json",
        "service_principal_entries.bin",
        "service_principal_entries.json",
        "az.sess",
        "accessTokens.json"
    };

    private readonly object _sync = new();
    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;
    private int _debounceMs = 750;
    private int _internalOperationCount;
    private DateTimeOffset _suppressUntilUtc = DateTimeOffset.MinValue;
    private string _lastChangedFile = string.Empty;
    private bool _disposed;

    public string AzureConfigDir { get; }
    public bool IsWatching { get; private set; }

    public event EventHandler<string>? ExternalChangeDetected;

    public AzureDirWatcher(string? azureConfigDir = null)
    {
        AzureConfigDir = ResolveAzureConfigDir(azureConfigDir);
    }

    public static string ResolveAzureConfigDir(string? overrideDir = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideDir))
            return overrideDir;

        var envDir = Environment.GetEnvironmentVariable("AZURE_CONFIG_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            return envDir;

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".azure");
    }

    public void Start(int debounceMs = 750)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_sync)
        {
            StopUnsafe();
            _debounceMs = Math.Clamp(debounceMs, 200, 10000);

            if (!Directory.Exists(AzureConfigDir))
            {
                try { Directory.CreateDirectory(AzureConfigDir); }
                catch { return; }
            }

            _watcher = new FileSystemWatcher(AzureConfigDir)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime
            };

            _watcher.Changed += OnFileSystemEvent;
            _watcher.Created += OnFileSystemEvent;
            _watcher.Deleted += OnFileSystemEvent;
            _watcher.Renamed += OnRenamedEvent;
            _watcher.EnableRaisingEvents = true;

            _debounceTimer = new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
            IsWatching = true;
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            StopUnsafe();
        }
    }

    public IDisposable BeginInternalOperation()
    {
        Interlocked.Increment(ref _internalOperationCount);
        return new SuppressionScope(this);
    }

    private void EndInternalOperation()
    {
        lock (_sync)
        {
            _suppressUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(700);
        }

        Interlocked.Decrement(ref _internalOperationCount);
    }

    private void OnFileSystemEvent(object sender, FileSystemEventArgs e)
    {
        HandleChange(e.Name);
    }

    private void OnRenamedEvent(object sender, RenamedEventArgs e)
    {
        HandleChange(e.Name ?? e.OldName);
    }

    private void HandleChange(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return;

        if (!WatchedFileNames.Contains(fileName))
            return;

        if (Volatile.Read(ref _internalOperationCount) > 0)
            return;

        lock (_sync)
        {
            if (DateTimeOffset.UtcNow <= _suppressUntilUtc)
                return;

            _lastChangedFile = fileName;
            _debounceTimer?.Change(_debounceMs, Timeout.Infinite);
        }
    }

    private void OnDebounceElapsed(object? state)
    {
        if (Volatile.Read(ref _internalOperationCount) > 0)
            return;

        string changedFile;
        lock (_sync)
        {
            if (DateTimeOffset.UtcNow <= _suppressUntilUtc)
                return;

            changedFile = _lastChangedFile;
        }

        ExternalChangeDetected?.Invoke(this, changedFile);
    }

    private void StopUnsafe()
    {
        IsWatching = false;

        if (_debounceTimer is not null)
        {
            _debounceTimer.Dispose();
            _debounceTimer = null;
        }

        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Changed -= OnFileSystemEvent;
            _watcher.Created -= OnFileSystemEvent;
            _watcher.Deleted -= OnFileSystemEvent;
            _watcher.Renamed -= OnRenamedEvent;
            _watcher.Dispose();
            _watcher = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Stop();
    }

    private sealed class SuppressionScope(AzureDirWatcher owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.EndInternalOperation();
        }
    }
}
