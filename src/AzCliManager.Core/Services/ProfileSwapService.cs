using AzCliManager.Core.Models;

namespace AzCliManager.Core.Services;

public interface IProfileSwapService
{
    string AzureConfigDir { get; }
    string ProfilesRootDir { get; }

    Task<ManagedProfile> EnsureInitializedAsync(CancellationToken ct = default);
    Task SyncActiveProfileFromLiveAsync(CancellationToken ct = default);
    Task UpdateActiveProfileSummaryAsync(AzureAccount? activeAccount, string? activeCloud, CancellationToken ct = default);
    Task<ManagedProfile> CreateProfileAsync(
        string name,
        string description,
        string colorHex,
        bool cloneCurrentLive,
        bool activateImmediately,
        CancellationToken ct = default);
    Task<ManagedProfile> SwitchProfileAsync(string targetProfileId, CancellationToken ct = default);
    Task UpdateProfileMetadataAsync(string profileId, string name, string description, string colorHex, CancellationToken ct = default);
    Task DeleteProfileAsync(string profileId, CancellationToken ct = default);
    string GetProfileDirectory(string profileId);
}

public sealed class ProfileSwapService : IProfileSwapService
{
    /// <summary>
    /// Only session/auth/config files are swapped between profiles.
    /// Shared directories like cliextensions/, logs/, telemetry/, and lockfiles are always preserved in ~/.azure.
    /// </summary>
    public static readonly string[] ManagedFileNames =
    [
        "azureProfile.json",
        "msal_token_cache.bin",
        "msal_token_cache.json",
        "msal_http_cache.bin",
        "service_principal_entries.bin",
        "service_principal_entries.json",
        "config",
        "clouds.config",
        "az.sess",
        "accessTokens.json"
    ];

    private readonly IAppStateStore _stateStore;
    private readonly IAzureDirWatcher? _watcher;
    private readonly SemaphoreSlim _swapGate = new(1, 1);

    public string AzureConfigDir { get; }
    public string ProfilesRootDir { get; }
    private string LastSwapBackupDir { get; }

    public ProfileSwapService(
        IAppStateStore stateStore,
        IAzureDirWatcher? watcher = null,
        string? azureConfigDirOverride = null)
    {
        _stateStore = stateStore;
        _watcher = watcher;
        AzureConfigDir = !string.IsNullOrWhiteSpace(azureConfigDirOverride)
            ? azureConfigDirOverride
            : watcher?.AzureConfigDir ?? AzureDirWatcher.ResolveAzureConfigDir();

        ProfilesRootDir = Path.Combine(stateStore.DataDirectory, "profiles");
        LastSwapBackupDir = Path.Combine(stateStore.DataDirectory, "backups", "last-swap");
    }

    public string GetProfileDirectory(string profileId) => Path.Combine(ProfilesRootDir, profileId);

    public async Task<ManagedProfile> EnsureInitializedAsync(CancellationToken ct = default)
    {
        await _swapGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(ProfilesRootDir);
            var state = await _stateStore.LoadAsync(ct).ConfigureAwait(false);

            if (state.Profiles.Count == 0)
            {
                var defaultProfile = new ManagedProfile
                {
                    Name = "Padrão",
                    Description = "Perfil inicial capturado automaticamente de ~/.azure",
                    ColorHex = "#0078D4",
                    CreatedAt = DateTimeOffset.Now,
                    LastUsedAt = DateTimeOffset.Now
                };

                await SnapshotDirectoryToProfileUnsafeAsync(AzureConfigDir, GetProfileDirectory(defaultProfile.Id), ct)
                    .ConfigureAwait(false);

                await _stateStore.UpdateAsync(s =>
                {
                    s.Profiles.Add(defaultProfile);
                    s.ActiveProfileId = defaultProfile.Id;
                }, ct).ConfigureAwait(false);

                return defaultProfile;
            }

            var active = state.Profiles.FirstOrDefault(p => p.Id == state.ActiveProfileId) ?? state.Profiles[0];
            if (state.ActiveProfileId != active.Id)
            {
                await _stateStore.UpdateAsync(s => s.ActiveProfileId = active.Id, ct).ConfigureAwait(false);
            }

            Directory.CreateDirectory(GetProfileDirectory(active.Id));
            return active;
        }
        finally
        {
            _swapGate.Release();
        }
    }

    public async Task SyncActiveProfileFromLiveAsync(CancellationToken ct = default)
    {
        await _swapGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = await _stateStore.LoadAsync(ct).ConfigureAwait(false);
            var active = state.Profiles.FirstOrDefault(p => p.Id == state.ActiveProfileId);
            if (active is null)
                return;

            await SnapshotDirectoryToProfileUnsafeAsync(AzureConfigDir, GetProfileDirectory(active.Id), ct)
                .ConfigureAwait(false);
        }
        finally
        {
            _swapGate.Release();
        }
    }

    public async Task UpdateActiveProfileSummaryAsync(AzureAccount? activeAccount, string? activeCloud, CancellationToken ct = default)
    {
        await _stateStore.UpdateAsync(s =>
        {
            var active = s.Profiles.FirstOrDefault(p => p.Id == s.ActiveProfileId);
            if (active is null)
                return;

            active.LastUsedAt = DateTimeOffset.Now;
            active.CachedUserName = activeAccount?.UserName;
            active.CachedUserType = activeAccount?.UserType;
            active.CachedSubscriptionName = activeAccount?.Name;
            active.CachedSubscriptionId = activeAccount?.Id;
            active.CachedTenantId = activeAccount?.TenantId;
            active.CachedCloudName = activeCloud ?? activeAccount?.EnvironmentName;
        }, ct).ConfigureAwait(false);
    }

    public async Task<ManagedProfile> CreateProfileAsync(
        string name,
        string description,
        string colorHex,
        bool cloneCurrentLive,
        bool activateImmediately,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("O nome do perfil é obrigatório.", nameof(name));

        ManagedProfile created;

        await _swapGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = await _stateStore.LoadAsync(ct).ConfigureAwait(false);
            if (state.Profiles.Any(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Já existe um perfil chamado \"{name.Trim()}\".");

            created = new ManagedProfile
            {
                Name = name.Trim(),
                Description = description?.Trim() ?? string.Empty,
                ColorHex = string.IsNullOrWhiteSpace(colorHex) ? "#0078D4" : colorHex.Trim(),
                CreatedAt = DateTimeOffset.Now,
                LastUsedAt = DateTimeOffset.Now
            };

            var profileDir = GetProfileDirectory(created.Id);
            Directory.CreateDirectory(profileDir);

            if (cloneCurrentLive)
            {
                await SnapshotDirectoryToProfileUnsafeAsync(AzureConfigDir, profileDir, ct).ConfigureAwait(false);
                var currentActive = state.Profiles.FirstOrDefault(p => p.Id == state.ActiveProfileId);
                if (currentActive is not null)
                {
                    created.CachedUserName = currentActive.CachedUserName;
                    created.CachedUserType = currentActive.CachedUserType;
                    created.CachedSubscriptionName = currentActive.CachedSubscriptionName;
                    created.CachedSubscriptionId = currentActive.CachedSubscriptionId;
                    created.CachedTenantId = currentActive.CachedTenantId;
                    created.CachedCloudName = currentActive.CachedCloudName;
                }
            }

            await _stateStore.UpdateAsync(s => s.Profiles.Add(created), ct).ConfigureAwait(false);
        }
        finally
        {
            _swapGate.Release();
        }

        if (activateImmediately)
            return await SwitchProfileAsync(created.Id, ct).ConfigureAwait(false);

        return created;
    }

    public async Task<ManagedProfile> SwitchProfileAsync(string targetProfileId, CancellationToken ct = default)
    {
        await _swapGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = await _stateStore.LoadAsync(ct).ConfigureAwait(false);
            var target = state.Profiles.FirstOrDefault(p => p.Id == targetProfileId)
                ?? throw new InvalidOperationException("Perfil de destino não encontrado.");

            if (string.Equals(state.ActiveProfileId, target.Id, StringComparison.Ordinal))
            {
                await SnapshotDirectoryToProfileUnsafeAsync(AzureConfigDir, GetProfileDirectory(target.Id), ct)
                    .ConfigureAwait(false);
                return target;
            }

            using var _ = _watcher?.BeginInternalOperation();

            Directory.CreateDirectory(AzureConfigDir);
            await WaitForMsalLockToClearAsync(ct).ConfigureAwait(false);

            // 1. Save live ~/.azure changes back into the outgoing active profile
            var outgoing = state.Profiles.FirstOrDefault(p => p.Id == state.ActiveProfileId);
            if (outgoing is not null)
            {
                await SnapshotDirectoryToProfileUnsafeAsync(AzureConfigDir, GetProfileDirectory(outgoing.Id), ct)
                    .ConfigureAwait(false);
            }

            // 2. Create pre-swap rollback backup of live ~/.azure
            await SnapshotDirectoryToProfileUnsafeAsync(AzureConfigDir, LastSwapBackupDir, ct)
                .ConfigureAwait(false);

            // 3. Apply target profile managed files to ~/.azure with automatic rollback on failure
            var targetDir = GetProfileDirectory(target.Id);
            Directory.CreateDirectory(targetDir);

            try
            {
                await ApplyProfileToLiveUnsafeAsync(targetDir, AzureConfigDir, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                try
                {
                    await ApplyProfileToLiveUnsafeAsync(LastSwapBackupDir, AzureConfigDir, CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch
                {
                    // Best-effort rollback
                }

                throw new IOException(
                    $"Falha ao trocar para o perfil \"{target.Name}\". A sessão anterior em ~/.azure foi restaurada automaticamente. Detalhe: {ex.Message}",
                    ex);
            }

            // 4. Persist active profile selection
            await _stateStore.UpdateAsync(s =>
            {
                s.ActiveProfileId = target.Id;
                var p = s.Profiles.FirstOrDefault(x => x.Id == target.Id);
                if (p is not null)
                    p.LastUsedAt = DateTimeOffset.Now;
            }, ct).ConfigureAwait(false);

            return target;
        }
        finally
        {
            _swapGate.Release();
        }
    }

    public async Task UpdateProfileMetadataAsync(
        string profileId,
        string name,
        string description,
        string colorHex,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("O nome do perfil é obrigatório.", nameof(name));

        await _stateStore.UpdateAsync(s =>
        {
            if (s.Profiles.Any(p => p.Id != profileId &&
                                    string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"Já existe outro perfil chamado \"{name.Trim()}\".");
            }

            var target = s.Profiles.FirstOrDefault(p => p.Id == profileId)
                ?? throw new InvalidOperationException("Perfil não encontrado.");

            target.Name = name.Trim();
            target.Description = description?.Trim() ?? string.Empty;
            target.ColorHex = string.IsNullOrWhiteSpace(colorHex) ? "#0078D4" : colorHex.Trim();
        }, ct).ConfigureAwait(false);
    }

    public async Task DeleteProfileAsync(string profileId, CancellationToken ct = default)
    {
        await _swapGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = await _stateStore.LoadAsync(ct).ConfigureAwait(false);
            if (state.Profiles.Count <= 1)
                throw new InvalidOperationException("Não é possível excluir o único perfil existente.");

            if (string.Equals(state.ActiveProfileId, profileId, StringComparison.Ordinal))
                throw new InvalidOperationException("Troque para outro perfil antes de excluir o perfil ativo.");

            var existing = state.Profiles.FirstOrDefault(p => p.Id == profileId)
                ?? throw new InvalidOperationException("Perfil não encontrado.");

            await _stateStore.UpdateAsync(s =>
            {
                s.Profiles.RemoveAll(p => p.Id == existing.Id);
            }, ct).ConfigureAwait(false);

            var dir = GetProfileDirectory(existing.Id);
            if (Directory.Exists(dir))
            {
                try { Directory.Delete(dir, recursive: true); }
                catch { /* Non-fatal cleanup */ }
            }
        }
        finally
        {
            _swapGate.Release();
        }
    }

    private async Task WaitForMsalLockToClearAsync(CancellationToken ct)
    {
        var lockFile = Path.Combine(AzureConfigDir, "msal_token_cache.bin.lockfile");
        for (var i = 0; i < 20 && File.Exists(lockFile); i++)
        {
            await Task.Delay(150, ct).ConfigureAwait(false);
        }
    }

    private static async Task SnapshotDirectoryToProfileUnsafeAsync(string sourceDir, string destinationDir, CancellationToken ct)
    {
        var parentDir = Path.GetDirectoryName(destinationDir) ?? destinationDir;
        Directory.CreateDirectory(parentDir);

        var stagingDir = destinationDir + $".staging-{Guid.NewGuid():N}";
        Directory.CreateDirectory(stagingDir);

        try
        {
            if (Directory.Exists(sourceDir))
            {
                foreach (var fileName in ManagedFileNames)
                {
                    ct.ThrowIfCancellationRequested();
                    var srcPath = Path.Combine(sourceDir, fileName);
                    if (!File.Exists(srcPath))
                        continue;

                    var dstPath = Path.Combine(stagingDir, fileName);
                    await CopyFileWithRetryAsync(srcPath, dstPath, ct).ConfigureAwait(false);
                }
            }

            Directory.CreateDirectory(destinationDir);

            // Sync staged files into destination and remove managed files absent from source
            foreach (var fileName in ManagedFileNames)
            {
                ct.ThrowIfCancellationRequested();
                var stagedFile = Path.Combine(stagingDir, fileName);
                var finalFile = Path.Combine(destinationDir, fileName);

                if (File.Exists(stagedFile))
                {
                    await MoveOrCopyOverwriteWithRetryAsync(stagedFile, finalFile, ct).ConfigureAwait(false);
                }
                else if (File.Exists(finalFile))
                {
                    await DeleteFileWithRetryAsync(finalFile, ct).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            if (Directory.Exists(stagingDir))
            {
                try { Directory.Delete(stagingDir, recursive: true); }
                catch { }
            }
        }
    }

    private static async Task ApplyProfileToLiveUnsafeAsync(string profileDir, string liveDir, CancellationToken ct)
    {
        Directory.CreateDirectory(liveDir);

        foreach (var fileName in ManagedFileNames)
        {
            ct.ThrowIfCancellationRequested();
            var profileFile = Path.Combine(profileDir, fileName);
            var liveFile = Path.Combine(liveDir, fileName);

            if (File.Exists(profileFile))
            {
                await CopyFileWithRetryAsync(profileFile, liveFile, ct).ConfigureAwait(false);
            }
            else if (File.Exists(liveFile))
            {
                await DeleteFileWithRetryAsync(liveFile, ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task CopyFileWithRetryAsync(string sourcePath, string destinationPath, CancellationToken ct)
    {
        int[] delaysMs = [100, 250, 500, 1000];
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await src.CopyToAsync(dst, ct).ConfigureAwait(false);
                return;
            }
            catch (IOException) when (attempt < delaysMs.Length)
            {
                await Task.Delay(delaysMs[attempt], ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task MoveOrCopyOverwriteWithRetryAsync(string sourcePath, string destinationPath, CancellationToken ct)
    {
        int[] delaysMs = [100, 250, 500, 1000];
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(sourcePath, destinationPath, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < delaysMs.Length)
            {
                await Task.Delay(delaysMs[attempt], ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task DeleteFileWithRetryAsync(string path, CancellationToken ct)
    {
        int[] delaysMs = [100, 250, 500, 1000];
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                return;
            }
            catch (IOException) when (attempt < delaysMs.Length)
            {
                await Task.Delay(delaysMs[attempt], ct).ConfigureAwait(false);
            }
        }
    }
}
