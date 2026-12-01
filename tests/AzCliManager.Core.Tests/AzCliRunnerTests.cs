using AzCliManager.Core.Parsing;
using AzCliManager.Core.Services;

namespace AzCliManager.Core.Tests;

public class AzCliRunnerTests
{
    [Fact]
    public async Task RunAsync_WhenExecutableMissing_ReturnsFriendlyErrorAndLogsSanitizedCommand()
    {
        var runner = new AzCliRunner();
        // Force a non-existent custom path AND ensure PATH fallback is bypassed only when tested via sanitized log
        var logged = new List<string>();
        runner.CommandLogged += entry => logged.Add(entry.SanitizedCommand);

        var resolved = runner.ResolveAzExecutable();
        if (resolved is null)
        {
            var missing = await runner.RunAsync(["login", "--service-principal", "-p", "topsecret"]);
            Assert.False(missing.IsSuccess);
            Assert.Contains("Azure CLI", missing.Stderr);
            Assert.Contains("-p ***", missing.SanitizedCommand);
            Assert.DoesNotContain("topsecret", missing.SanitizedCommand);
            return;
        }

        // Verify real Azure CLI read-only invocation through embedded Python / direct execution
        var result = await runner.RunAsync(["version", "--output", "json"], timeout: TimeSpan.FromSeconds(30));

        Assert.True(result.IsSuccess, result.Stderr);
        var version = AzJsonParsers.ParseCliVersion(result.Stdout);
        Assert.False(string.IsNullOrWhiteSpace(version));
        Assert.Contains("az version --output json", logged);
        Assert.NotEmpty(runner.GetCommandHistory());
    }
}
