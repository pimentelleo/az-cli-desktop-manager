using System.Text.RegularExpressions;
using AzCliManager.Core.Models;

namespace AzCliManager.Core.Parsing;

public static partial class DeviceCodeParser
{
    public static DeviceCodeChallenge? TryParse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var cleaned = CommandSanitizer.StripAnsi(text);
        var urlMatch = DeviceLoginUrlRegex().Match(cleaned);
        var codeMatch = DeviceCodeRegex().Match(cleaned);

        if (!urlMatch.Success || !codeMatch.Success)
            return null;

        var url = urlMatch.Value.TrimEnd('.', ',', ';', ')', ']');
        var code = codeMatch.Groups[1].Value.Trim();

        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(code))
            return null;

        return new DeviceCodeChallenge(url, code, cleaned.Trim());
    }

    [GeneratedRegex(@"https?://[^\s""'<>]+devicelogin[^\s""'<>]*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DeviceLoginUrlRegex();

    [GeneratedRegex(@"(?:enter\s+the\s+code|code)\s+([A-Z0-9-]{6,20})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DeviceCodeRegex();
}
