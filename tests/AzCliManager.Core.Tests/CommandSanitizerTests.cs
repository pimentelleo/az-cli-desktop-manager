using AzCliManager.Core.Parsing;

namespace AzCliManager.Core.Tests;

public class CommandSanitizerTests
{
    [Fact]
    public void FormatSanitizedCommand_MasksPasswordAndSecretFlags()
    {
        var args = new[]
        {
            "login", "--service-principal",
            "-u", "11111111-1111-1111-1111-111111111111",
            "-p", "Super$ecret!Value",
            "--tenant", "22222222-2222-2222-2222-222222222222"
        };

        var sanitized = CommandSanitizer.FormatSanitizedCommand(args);

        Assert.DoesNotContain("Super$ecret!Value", sanitized);
        Assert.Contains("-p ***", sanitized);
        Assert.Contains("11111111-1111-1111-1111-111111111111", sanitized);
    }

    [Fact]
    public void FormatSanitizedCommand_MasksInlineSecretArguments()
    {
        var args = new[] { "login", "--password=MyInlinePassword", "--client-secret=AnotherSecret" };

        var sanitized = CommandSanitizer.FormatSanitizedCommand(args);

        Assert.DoesNotContain("MyInlinePassword", sanitized);
        Assert.DoesNotContain("AnotherSecret", sanitized);
        Assert.Contains("--password=***", sanitized);
        Assert.Contains("--client-secret=***", sanitized);
    }

    [Fact]
    public void SanitizeOutputForLog_RedactsAccessTokenAndBearerJwtAndAnsi()
    {
        var raw = "\x1B[32m{\"accessToken\": \"eyJhbGciOiJSUzI1NiJ9.payload.sig\", \"tokenType\": \"Bearer\"}\x1B[0m\nAuthorization: Bearer aaa.bbb.ccc";

        var sanitized = CommandSanitizer.SanitizeOutputForLog(raw);

        Assert.DoesNotContain("\x1B", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJhbGciOiJSUzI1NiJ9", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("aaa.bbb.ccc", sanitized, StringComparison.Ordinal);
        Assert.Contains("\"***REDACTED***\"", sanitized);
        Assert.Contains("Bearer ***REDACTED***", sanitized);
    }
}
