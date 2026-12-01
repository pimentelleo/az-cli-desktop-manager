using System.Text.RegularExpressions;

namespace AzCliManager.Core.Parsing;

public static partial class CommandSanitizer
{
    private static readonly HashSet<string> SensitiveFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "-p",
        "--password",
        "--client-secret",
        "--secret",
        "--federated-token",
        "--token"
    };

    private static readonly string[] SensitiveInlinePrefixes =
    [
        "-p=",
        "--password=",
        "--client-secret=",
        "--secret=",
        "--federated-token=",
        "--token="
    ];

    public static string FormatSanitizedCommand(IReadOnlyList<string> args)
    {
        if (args.Count == 0)
            return "az";

        var sanitized = new List<string>(args.Count);
        var maskNext = false;

        foreach (var rawArg in args)
        {
            if (maskNext)
            {
                sanitized.Add("***");
                maskNext = false;
                continue;
            }

            if (SensitiveFlags.Contains(rawArg))
            {
                sanitized.Add(rawArg);
                maskNext = true;
                continue;
            }

            var inlinePrefix = SensitiveInlinePrefixes.FirstOrDefault(
                p => rawArg.StartsWith(p, StringComparison.OrdinalIgnoreCase));

            if (inlinePrefix is not null)
            {
                sanitized.Add($"{rawArg[..inlinePrefix.Length]}***");
                continue;
            }

            sanitized.Add(QuoteIfNeeded(rawArg));
        }

        return "az " + string.Join(' ', sanitized);
    }

    public static string SanitizeOutputForLog(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var cleaned = StripAnsi(text);
        cleaned = AccessTokenJsonRegex().Replace(cleaned, "$1\"***REDACTED***\"");
        cleaned = BearerTokenRegex().Replace(cleaned, "$1***REDACTED***");
        return cleaned;
    }

    public static string StripAnsi(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return AnsiEscapeRegex().Replace(text, string.Empty);
    }

    private static string QuoteIfNeeded(string arg)
    {
        if (string.IsNullOrEmpty(arg))
            return "\"\"";
        return arg.Any(char.IsWhiteSpace) ? $"\"{arg}\"" : arg;
    }

    [GeneratedRegex(@"\x1B\[[0-?]*[ -/]*[@-~]", RegexOptions.Compiled)]
    private static partial Regex AnsiEscapeRegex();

    [GeneratedRegex(@"(""accessToken""\s*:\s*)""[^""]*""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AccessTokenJsonRegex();

    [GeneratedRegex(@"(Bearer\s+)[A-Za-z0-9\-_]+\.[A-Za-z0-9\-_]+\.[A-Za-z0-9\-_]+", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex BearerTokenRegex();
}
