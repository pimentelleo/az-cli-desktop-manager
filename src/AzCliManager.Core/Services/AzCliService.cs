using System.Text;
using AzCliManager.Core.Models;
using AzCliManager.Core.Parsing;

namespace AzCliManager.Core.Services;

public sealed record OperationOutcome(bool IsSuccess, string? ErrorMessage = null, bool WasCancelled = false)
{
    public static OperationOutcome Ok() => new(true);
    public static OperationOutcome Fail(string error, bool cancelled = false) => new(false, error, cancelled);
}

public sealed record OperationOutcome<T>(bool IsSuccess, T? Value = default, string? ErrorMessage = null, bool WasCancelled = false)
{
    public static OperationOutcome<T> Ok(T value) => new(true, value);
    public static OperationOutcome<T> Fail(string error, bool cancelled = false) => new(false, default, error, cancelled);
}

public interface IAzCliService
{
    Task<OperationOutcome<AzureAccount?>> GetCurrentAccountAsync(CancellationToken ct = default);
    Task<OperationOutcome<IReadOnlyList<AzureAccount>>> ListAccountsAsync(bool refresh = false, CancellationToken ct = default);
    Task<OperationOutcome> SetSubscriptionAsync(string subscriptionId, CancellationToken ct = default);
    Task<OperationOutcome<IReadOnlyList<AzureTenant>>> ListTenantsAsync(IReadOnlyList<AzureAccount>? knownAccounts = null, CancellationToken ct = default);
    Task<OperationOutcome> LoginInteractiveAsync(string? tenantId = null, bool allowNoSubscriptions = false, CancellationToken ct = default);
    Task<OperationOutcome> LoginWithDeviceCodeAsync(
        string? tenantId,
        bool allowNoSubscriptions,
        Action<DeviceCodeChallenge> onChallenge,
        CancellationToken ct = default);
    Task<OperationOutcome> LoginWithServicePrincipalAsync(
        string appId,
        string credential,
        string tenantId,
        bool allowNoSubscriptions = false,
        CancellationToken ct = default);
    Task<OperationOutcome> LogoutAsync(string? username = null, CancellationToken ct = default);
    Task<OperationOutcome> ClearAccountsAsync(CancellationToken ct = default);
    Task<OperationOutcome<AccessTokenInfo>> GetAccessTokenAsync(
        string? resource = null,
        string? tenantId = null,
        CancellationToken ct = default);
    Task<OperationOutcome<IReadOnlyList<AzureCloud>>> ListCloudsAsync(CancellationToken ct = default);
    Task<OperationOutcome> SetCloudAsync(string cloudName, CancellationToken ct = default);
    Task<OperationOutcome<IReadOnlyList<CliDefaultItem>>> ListDefaultsAsync(CancellationToken ct = default);
    Task<OperationOutcome> SetDefaultsAsync(IDictionary<string, string> defaults, CancellationToken ct = default);
    Task<OperationOutcome<IReadOnlyList<AzureResourceGroup>>> ListResourceGroupsAsync(CancellationToken ct = default);
    Task<OperationOutcome<IReadOnlyList<AzureLocation>>> ListLocationsAsync(CancellationToken ct = default);
    Task<AzEnvironmentDiagnostics> GetDiagnosticsAsync(bool isWatcherActive, CancellationToken ct = default);
}

public sealed class AzCliService : IAzCliService
{
    private readonly IAzCliRunner _runner;
    private readonly IAzureDirWatcher? _watcher;

    public AzCliService(IAzCliRunner runner, IAzureDirWatcher? watcher = null)
    {
        _runner = runner;
        _watcher = watcher;
    }

    public async Task<OperationOutcome<AzureAccount?>> GetCurrentAccountAsync(CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(["account", "show", "--output", "json"], timeout: TimeSpan.FromSeconds(30), cancellationToken: ct)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            if (IsNotLoggedInMessage(result.Stderr))
                return OperationOutcome<AzureAccount?>.Ok(null);

            return OperationOutcome<AzureAccount?>.Fail(result.GetBestErrorMessage(), result.WasCancelled);
        }

        try
        {
            return OperationOutcome<AzureAccount?>.Ok(AzJsonParsers.ParseAccount(result.Stdout));
        }
        catch (Exception ex)
        {
            return OperationOutcome<AzureAccount?>.Fail($"Falha ao interpretar conta ativa: {ex.Message}");
        }
    }

    public async Task<OperationOutcome<IReadOnlyList<AzureAccount>>> ListAccountsAsync(bool refresh = false, CancellationToken ct = default)
    {
        var args = new List<string> { "account", "list", "--all", "--output", "json" };
        if (refresh)
            args.Insert(3, "--refresh");

        using var _ = refresh ? _watcher?.BeginInternalOperation() : null;

        var result = await _runner.RunAsync(args, timeout: TimeSpan.FromSeconds(refresh ? 90 : 30), cancellationToken: ct)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            if (IsNotLoggedInMessage(result.Stderr))
                return OperationOutcome<IReadOnlyList<AzureAccount>>.Ok([]);

            return OperationOutcome<IReadOnlyList<AzureAccount>>.Fail(result.GetBestErrorMessage(), result.WasCancelled);
        }

        try
        {
            return OperationOutcome<IReadOnlyList<AzureAccount>>.Ok(AzJsonParsers.ParseAccounts(result.Stdout));
        }
        catch (Exception ex)
        {
            return OperationOutcome<IReadOnlyList<AzureAccount>>.Fail($"Falha ao interpretar lista de subscriptions: {ex.Message}");
        }
    }

    public async Task<OperationOutcome> SetSubscriptionAsync(string subscriptionId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(subscriptionId))
            return OperationOutcome.Fail("ID da subscription não informado.");

        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(
                ["account", "set", "--subscription", subscriptionId.Trim()],
                timeout: TimeSpan.FromSeconds(30),
                cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome<IReadOnlyList<AzureTenant>>> ListTenantsAsync(
        IReadOnlyList<AzureAccount>? knownAccounts = null,
        CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(
                ["account", "tenant", "list", "--output", "json"],
                timeout: TimeSpan.FromSeconds(45),
                cancellationToken: ct)
            .ConfigureAwait(false);

        var accounts = knownAccounts ?? [];
        var activeTenantId = accounts.FirstOrDefault(a => a.IsDefault)?.TenantId;

        IReadOnlyList<AzureTenant> rawTenants = [];
        if (result.IsSuccess)
        {
            try
            {
                rawTenants = AzJsonParsers.ParseTenants(result.Stdout);
            }
            catch
            {
                rawTenants = [];
            }
        }
        else if (!IsNotLoggedInMessage(result.Stderr) && accounts.Count == 0)
        {
            return OperationOutcome<IReadOnlyList<AzureTenant>>.Fail(result.GetBestErrorMessage(), result.WasCancelled);
        }

        var merged = MergeTenantsWithAccounts(rawTenants, accounts, activeTenantId);
        return OperationOutcome<IReadOnlyList<AzureTenant>>.Ok(merged);
    }

    public async Task<OperationOutcome> LoginInteractiveAsync(
        string? tenantId = null,
        bool allowNoSubscriptions = false,
        CancellationToken ct = default)
    {
        var args = new List<string> { "login", "--output", "json" };
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            args.Add("--tenant");
            args.Add(tenantId.Trim());
        }

        if (allowNoSubscriptions)
            args.Add("--allow-no-subscriptions");

        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(args, timeout: TimeSpan.FromMinutes(5), cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome> LoginWithDeviceCodeAsync(
        string? tenantId,
        bool allowNoSubscriptions,
        Action<DeviceCodeChallenge> onChallenge,
        CancellationToken ct = default)
    {
        var args = new List<string> { "login", "--use-device-code", "--output", "json" };
        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            args.Add("--tenant");
            args.Add(tenantId.Trim());
        }

        if (allowNoSubscriptions)
            args.Add("--allow-no-subscriptions");

        var buffer = new StringBuilder();
        var challengeDelivered = 0;

        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(
                args,
                onOutputLine: line =>
                {
                    if (Volatile.Read(ref challengeDelivered) == 1)
                        return;

                    buffer.AppendLine(line);
                    var challenge = DeviceCodeParser.TryParse(line) ?? DeviceCodeParser.TryParse(buffer.ToString());
                    if (challenge is not null && Interlocked.Exchange(ref challengeDelivered, 1) == 0)
                    {
                        onChallenge(challenge);
                    }
                },
                timeout: TimeSpan.FromMinutes(10),
                cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome> LoginWithServicePrincipalAsync(
        string appId,
        string credential,
        string tenantId,
        bool allowNoSubscriptions = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return OperationOutcome.Fail("App ID (Client ID) é obrigatório.");
        if (string.IsNullOrWhiteSpace(credential))
            return OperationOutcome.Fail("Client Secret ou caminho do certificado é obrigatório.");
        if (string.IsNullOrWhiteSpace(tenantId))
            return OperationOutcome.Fail("Tenant ID é obrigatório.");

        var args = new List<string>
        {
            "login",
            "--service-principal",
            "-u", appId.Trim(),
            "-p", credential,
            "--tenant", tenantId.Trim(),
            "--output", "json"
        };

        if (allowNoSubscriptions)
            args.Add("--allow-no-subscriptions");

        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(args, timeout: TimeSpan.FromSeconds(60), cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome> LogoutAsync(string? username = null, CancellationToken ct = default)
    {
        var args = new List<string> { "logout" };
        if (!string.IsNullOrWhiteSpace(username))
        {
            args.Add("--username");
            args.Add(username.Trim());
        }

        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(args, timeout: TimeSpan.FromSeconds(30), cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome> ClearAccountsAsync(CancellationToken ct = default)
    {
        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(["account", "clear"], timeout: TimeSpan.FromSeconds(30), cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome<AccessTokenInfo>> GetAccessTokenAsync(
        string? resource = null,
        string? tenantId = null,
        CancellationToken ct = default)
    {
        var effectiveResource = string.IsNullOrWhiteSpace(resource)
            ? "https://management.azure.com/"
            : resource.Trim();

        var args = new List<string> { "account", "get-access-token", "--output", "json" };
        if (!string.IsNullOrWhiteSpace(resource))
        {
            args.Add("--resource");
            args.Add(effectiveResource);
        }

        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            args.Add("--tenant");
            args.Add(tenantId.Trim());
        }

        var result = await _runner.RunAsync(args, timeout: TimeSpan.FromSeconds(45), cancellationToken: ct)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
            return OperationOutcome<AccessTokenInfo>.Fail(result.GetBestErrorMessage(), result.WasCancelled);

        try
        {
            var token = AzJsonParsers.ParseAccessToken(result.Stdout, effectiveResource);
            return token is not null
                ? OperationOutcome<AccessTokenInfo>.Ok(token)
                : OperationOutcome<AccessTokenInfo>.Fail("Resposta de token vazia ou inválida.");
        }
        catch (Exception ex)
        {
            return OperationOutcome<AccessTokenInfo>.Fail($"Falha ao interpretar token: {ex.Message}");
        }
    }

    public async Task<OperationOutcome<IReadOnlyList<AzureCloud>>> ListCloudsAsync(CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(["cloud", "list", "--output", "json"], timeout: TimeSpan.FromSeconds(30), cancellationToken: ct)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
            return OperationOutcome<IReadOnlyList<AzureCloud>>.Fail(result.GetBestErrorMessage(), result.WasCancelled);

        try
        {
            return OperationOutcome<IReadOnlyList<AzureCloud>>.Ok(AzJsonParsers.ParseClouds(result.Stdout));
        }
        catch (Exception ex)
        {
            return OperationOutcome<IReadOnlyList<AzureCloud>>.Fail($"Falha ao interpretar nuvens Azure: {ex.Message}");
        }
    }

    public async Task<OperationOutcome> SetCloudAsync(string cloudName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cloudName))
            return OperationOutcome.Fail("Nome da nuvem não informado.");

        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(
                ["cloud", "set", "--name", cloudName.Trim()],
                timeout: TimeSpan.FromSeconds(30),
                cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome<IReadOnlyList<CliDefaultItem>>> ListDefaultsAsync(CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(["configure", "--list-defaults", "--output", "json"], timeout: TimeSpan.FromSeconds(30), cancellationToken: ct)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
            return OperationOutcome<IReadOnlyList<CliDefaultItem>>.Fail(result.GetBestErrorMessage(), result.WasCancelled);

        try
        {
            return OperationOutcome<IReadOnlyList<CliDefaultItem>>.Ok(AzJsonParsers.ParseDefaults(result.Stdout));
        }
        catch (Exception ex)
        {
            return OperationOutcome<IReadOnlyList<CliDefaultItem>>.Fail($"Falha ao interpretar defaults do CLI: {ex.Message}");
        }
    }

    public async Task<OperationOutcome> SetDefaultsAsync(IDictionary<string, string> defaults, CancellationToken ct = default)
    {
        if (defaults.Count == 0)
            return OperationOutcome.Ok();

        var args = new List<string> { "configure", "--defaults" };
        foreach (var kvp in defaults)
        {
            if (string.IsNullOrWhiteSpace(kvp.Key))
                continue;
            args.Add($"{kvp.Key.Trim()}={kvp.Value?.Trim() ?? string.Empty}");
        }

        if (args.Count == 2)
            return OperationOutcome.Ok();

        using var _ = _watcher?.BeginInternalOperation();

        var result = await _runner.RunAsync(args, timeout: TimeSpan.FromSeconds(30), cancellationToken: ct)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? OperationOutcome.Ok()
            : OperationOutcome.Fail(result.GetBestErrorMessage(), result.WasCancelled);
    }

    public async Task<OperationOutcome<IReadOnlyList<AzureResourceGroup>>> ListResourceGroupsAsync(CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(
                ["group", "list", "--query", "[].{name:name,location:location}", "--output", "json"],
                timeout: TimeSpan.FromSeconds(45),
                cancellationToken: ct)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
            return OperationOutcome<IReadOnlyList<AzureResourceGroup>>.Fail(result.GetBestErrorMessage(), result.WasCancelled);

        try
        {
            var groups = AzJsonParsers.ParseResourceGroups(result.Stdout)
                .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return OperationOutcome<IReadOnlyList<AzureResourceGroup>>.Ok(groups);
        }
        catch (Exception ex)
        {
            return OperationOutcome<IReadOnlyList<AzureResourceGroup>>.Fail($"Falha ao listar Resource Groups: {ex.Message}");
        }
    }

    public async Task<OperationOutcome<IReadOnlyList<AzureLocation>>> ListLocationsAsync(CancellationToken ct = default)
    {
        var result = await _runner.RunAsync(
                ["account", "list-locations", "--query", "[].{name:name,displayName:displayName}", "--output", "json"],
                timeout: TimeSpan.FromSeconds(45),
                cancellationToken: ct)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
            return OperationOutcome<IReadOnlyList<AzureLocation>>.Fail(result.GetBestErrorMessage(), result.WasCancelled);

        try
        {
            var locations = AzJsonParsers.ParseLocations(result.Stdout)
                .OrderBy(l => l.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return OperationOutcome<IReadOnlyList<AzureLocation>>.Ok(locations);
        }
        catch (Exception ex)
        {
            return OperationOutcome<IReadOnlyList<AzureLocation>>.Fail($"Falha ao listar regiões Azure: {ex.Message}");
        }
    }

    public async Task<AzEnvironmentDiagnostics> GetDiagnosticsAsync(bool isWatcherActive, CancellationToken ct = default)
    {
        var azureDir = _watcher?.AzureConfigDir ?? AzureDirWatcher.ResolveAzureConfigDir();
        var resolved = _runner.ResolveAzExecutable();
        if (resolved is null)
        {
            return new AzEnvironmentDiagnostics
            {
                IsAzAvailable = false,
                AzureConfigDir = azureDir,
                AzureConfigDirExists = Directory.Exists(azureDir),
                IsWatcherActive = isWatcherActive,
                ErrorMessage = "Executável do Azure CLI não encontrado no PATH nem nos diretórios padrão."
            };
        }

        var versionResult = await _runner.RunAsync(["version", "--output", "json"], timeout: TimeSpan.FromSeconds(25), cancellationToken: ct)
            .ConfigureAwait(false);

        string? version = null;
        if (versionResult.IsSuccess)
        {
            try { version = AzJsonParsers.ParseCliVersion(versionResult.Stdout); }
            catch { version = null; }
        }

        return new AzEnvironmentDiagnostics
        {
            IsAzAvailable = versionResult.IsSuccess,
            AzCliVersion = version,
            AzCliPath = resolved.DisplayPath,
            ExecutionMode = resolved.ExecutionMode,
            AzureConfigDir = azureDir,
            AzureConfigDirExists = Directory.Exists(azureDir),
            IsWatcherActive = isWatcherActive,
            ErrorMessage = versionResult.IsSuccess ? null : versionResult.GetBestErrorMessage()
        };
    }

    private static IReadOnlyList<AzureTenant> MergeTenantsWithAccounts(
        IReadOnlyList<AzureTenant> rawTenants,
        IReadOnlyList<AzureAccount> accounts,
        string? activeTenantId)
    {
        var byId = new Dictionary<string, AzureTenant>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in rawTenants)
            byId[t.TenantId] = t;

        var subsByTenant = accounts
            .Where(a => !string.IsNullOrWhiteSpace(a.TenantId))
            .GroupBy(a => a.TenantId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var (tenantId, tenantAccounts) in subsByTenant)
        {
            var sample = tenantAccounts.First();
            if (byId.TryGetValue(tenantId, out var existing))
            {
                byId[tenantId] = existing with
                {
                    DisplayName = !string.IsNullOrWhiteSpace(existing.DisplayName) ? existing.DisplayName : sample.TenantDisplayName,
                    DefaultDomain = !string.IsNullOrWhiteSpace(existing.DefaultDomain) ? existing.DefaultDomain : sample.TenantDefaultDomain,
                    SubscriptionCount = tenantAccounts.Count,
                    IsActive = string.Equals(tenantId, activeTenantId, StringComparison.OrdinalIgnoreCase)
                };
            }
            else
            {
                byId[tenantId] = new AzureTenant
                {
                    TenantId = tenantId,
                    DisplayName = sample.TenantDisplayName,
                    DefaultDomain = sample.TenantDefaultDomain,
                    SubscriptionCount = tenantAccounts.Count,
                    IsActive = string.Equals(tenantId, activeTenantId, StringComparison.OrdinalIgnoreCase)
                };
            }
        }

        // Ensure tenants with 0 subscriptions still reflect active status if matched
        foreach (var key in byId.Keys.ToList())
        {
            var current = byId[key];
            if (!subsByTenant.ContainsKey(key))
            {
                byId[key] = current with
                {
                    IsActive = string.Equals(key, activeTenantId, StringComparison.OrdinalIgnoreCase)
                };
            }
        }

        return byId.Values
            .OrderByDescending(t => t.IsActive)
            .ThenByDescending(t => t.SubscriptionCount)
            .ThenBy(t => t.EffectiveName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsNotLoggedInMessage(string stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr))
            return false;

        return stderr.Contains("az login", StringComparison.OrdinalIgnoreCase) ||
               stderr.Contains("No subscriptions found", StringComparison.OrdinalIgnoreCase) ||
               stderr.Contains("Please run 'az login'", StringComparison.OrdinalIgnoreCase);
    }
}
