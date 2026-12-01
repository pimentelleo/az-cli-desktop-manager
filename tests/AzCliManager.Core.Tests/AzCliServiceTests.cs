using AzCliManager.Core.Models;
using AzCliManager.Core.Services;

namespace AzCliManager.Core.Tests;

public class AzCliServiceTests
{
    private sealed class FakeAzCliRunner : IAzCliRunner
    {
        public string? CustomAzPath { get; set; }
        public int MaxLogEntries { get; set; } = 100;
        public List<IReadOnlyList<string>> CapturedCalls { get; } = [];
        public Func<IReadOnlyList<string>, Action<string>?, AzCliResult>? Handler { get; set; }

        public event Action<CommandLogEntry>? CommandLogged;

        public AzExecutableInfo? ResolveAzExecutable() =>
            new("python.exe", "az.cmd", "Fake", true, false);

        public IReadOnlyList<CommandLogEntry> GetCommandHistory() => [];
        public void ClearCommandHistory() { }

        public Task<AzCliResult> RunAsync(
            IReadOnlyList<string> args,
            Action<string>? onOutputLine = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            CapturedCalls.Add(args);
            var res = Handler?.Invoke(args, onOutputLine) ?? new AzCliResult { ExitCode = 0 };
            CommandLogged?.Invoke(new CommandLogEntry { SanitizedCommand = res.SanitizedCommand, ExitCode = res.ExitCode });
            return Task.FromResult(res);
        }
    }

    [Fact]
    public async Task LoginWithDeviceCode_InvokesChallengeCallbackImmediately()
    {
        var runner = new FakeAzCliRunner
        {
            Handler = (_, onLine) =>
            {
                onLine?.Invoke("To sign in, use a web browser to open the page https://microsoft.com/devicelogin and enter the code ZX98CV76B to authenticate.");
                return new AzCliResult { ExitCode = 0, Stdout = "[]" };
            }
        };

        var service = new AzCliService(runner);
        DeviceCodeChallenge? received = null;

        var outcome = await service.LoginWithDeviceCodeAsync("tenant-1", allowNoSubscriptions: true, c => received = c);

        Assert.True(outcome.IsSuccess);
        Assert.NotNull(received);
        Assert.Equal("ZX98CV76B", received.UserCode);
        Assert.Equal("https://microsoft.com/devicelogin", received.VerificationUrl);
        Assert.Contains("--use-device-code", runner.CapturedCalls[0]);
        Assert.Contains("--tenant", runner.CapturedCalls[0]);
        Assert.Contains("--allow-no-subscriptions", runner.CapturedCalls[0]);
    }

    [Fact]
    public async Task ListTenants_EnrichesSubscriptionCountAndActiveStatusFromAccounts()
    {
        var runner = new FakeAzCliRunner
        {
            Handler = (_, _) => new AzCliResult
            {
                ExitCode = 0,
                Stdout = """
                    [
                      { "tenantId": "t-1", "displayName": "Tenant One", "defaultDomain": "one.com" },
                      { "tenantId": "t-2", "displayName": "Tenant Two", "defaultDomain": "two.com" }
                    ]
                    """
            }
        };

        var accounts = new[]
        {
            new AzureAccount { Id = "s-1", Name = "Sub 1", TenantId = "t-1", IsDefault = true, State = "Enabled" },
            new AzureAccount { Id = "s-2", Name = "Sub 2", TenantId = "t-1", IsDefault = false, State = "Enabled" },
            new AzureAccount { Id = "s-3", Name = "Sub 3", TenantId = "t-3", TenantDisplayName = "Extra Tenant", State = "Enabled" }
        };

        var service = new AzCliService(runner);
        var outcome = await service.ListTenantsAsync(accounts);

        Assert.True(outcome.IsSuccess);
        Assert.NotNull(outcome.Value);
        Assert.Equal(3, outcome.Value.Count);

        var t1 = outcome.Value.Single(t => t.TenantId == "t-1");
        Assert.True(t1.IsActive);
        Assert.Equal(2, t1.SubscriptionCount);

        var t3 = outcome.Value.Single(t => t.TenantId == "t-3");
        Assert.Equal("Extra Tenant", t3.EffectiveName);
        Assert.Equal(1, t3.SubscriptionCount);
    }

    [Fact]
    public async Task GetCurrentAccount_ReturnsNullOkWhenNotLoggedIn()
    {
        var runner = new FakeAzCliRunner
        {
            Handler = (_, _) => new AzCliResult
            {
                ExitCode = 1,
                Stderr = "ERROR: Please run 'az login' to setup account."
            }
        };

        var service = new AzCliService(runner);
        var outcome = await service.GetCurrentAccountAsync();

        Assert.True(outcome.IsSuccess);
        Assert.Null(outcome.Value);
    }

    [Fact]
    public async Task SetDefaults_FormatsKeyValueArgumentsCleanly()
    {
        var runner = new FakeAzCliRunner();
        var service = new AzCliService(runner);

        var outcome = await service.SetDefaultsAsync(new Dictionary<string, string>
        {
            ["group"] = "rg-prod",
            ["location"] = ""
        });

        Assert.True(outcome.IsSuccess);
        Assert.Equal(["configure", "--defaults", "group=rg-prod", "location="], runner.CapturedCalls[0]);
    }
}
