using System.Globalization;
using System.Text.Json;
using AzCliManager.Core.Models;

namespace AzCliManager.Core.Parsing;

public static class AzJsonParsers
{
    public static AzureAccount? ParseAccount(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return null;

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            return null;

        return ReadAccount(doc.RootElement);
    }

    public static IReadOnlyList<AzureAccount> ParseAccounts(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            var single = ReadAccount(doc.RootElement);
            return single is null ? [] : [single];
        }

        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<AzureAccount>();
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            var acc = ReadAccount(element);
            if (acc is not null)
                list.Add(acc);
        }

        return list;
    }

    public static IReadOnlyList<AzureTenant> ParseTenants(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<AzureTenant>();
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            var tenantId = GetString(element, "tenantId");
            if (string.IsNullOrWhiteSpace(tenantId))
            {
                var idField = GetString(element, "id");
                if (!string.IsNullOrWhiteSpace(idField))
                    tenantId = idField.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? idField;
            }

            if (string.IsNullOrWhiteSpace(tenantId))
                continue;

            var domains = new List<string>();
            if (element.TryGetProperty("domains", out var domainsEl) && domainsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in domainsEl.EnumerateArray())
                {
                    if (d.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(d.GetString()))
                        domains.Add(d.GetString()!);
                }
            }

            list.Add(new AzureTenant
            {
                TenantId = tenantId,
                DisplayName = GetString(element, "displayName"),
                DefaultDomain = GetString(element, "defaultDomain") ?? domains.FirstOrDefault(),
                TenantCategory = GetString(element, "tenantCategory"),
                CountryCode = GetString(element, "countryCode"),
                Domains = domains
            });
        }

        return list;
    }

    public static IReadOnlyList<AzureCloud> ParseClouds(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<AzureCloud>();
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            var name = GetString(element, "name");
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var hasEndpoints = element.TryGetProperty("endpoints", out var endpoints) &&
                               endpoints.ValueKind == JsonValueKind.Object;

            list.Add(new AzureCloud
            {
                Name = name,
                IsActive = GetBool(element, "isActive"),
                Profile = GetString(element, "profile") ?? string.Empty,
                ResourceManagerEndpoint = hasEndpoints ? GetString(endpoints, "resourceManager") ?? string.Empty : string.Empty,
                ActiveDirectoryEndpoint = hasEndpoints ? GetString(endpoints, "activeDirectory") ?? string.Empty : string.Empty,
                ManagementEndpoint = hasEndpoints ? GetString(endpoints, "management") ?? string.Empty : string.Empty,
                PortalEndpoint = hasEndpoints ? GetString(endpoints, "portal") ?? string.Empty : string.Empty
            });
        }

        return list;
    }

    public static AccessTokenInfo? ParseAccessToken(string rawJson, string resource)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        var accessToken = GetString(root, "accessToken") ?? string.Empty;
        var expiresOnRaw = GetString(root, "expiresOn") ?? string.Empty;
        var expiresOn = ParseExpiresOn(root, expiresOnRaw);

        return new AccessTokenInfo
        {
            AccessToken = accessToken,
            ExpiresOn = expiresOn,
            ExpiresOnRaw = expiresOnRaw,
            Subscription = GetString(root, "subscription") ?? string.Empty,
            Tenant = GetString(root, "tenant") ?? string.Empty,
            TokenType = GetString(root, "tokenType") ?? "Bearer",
            Resource = resource,
            FetchedAt = DateTimeOffset.Now
        };
    }

    public static IReadOnlyList<CliDefaultItem> ParseDefaults(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<CliDefaultItem>();
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            var name = GetString(element, "name");
            if (string.IsNullOrWhiteSpace(name))
                continue;

            list.Add(new CliDefaultItem
            {
                Name = name,
                Value = GetString(element, "value") ?? string.Empty,
                Source = GetString(element, "source") ?? string.Empty
            });
        }

        return list;
    }

    public static IReadOnlyList<AzureResourceGroup> ParseResourceGroups(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<AzureResourceGroup>();
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            var name = GetString(element, "name");
            if (string.IsNullOrWhiteSpace(name))
                continue;

            list.Add(new AzureResourceGroup
            {
                Name = name,
                Location = GetString(element, "location") ?? string.Empty
            });
        }

        return list;
    }

    public static IReadOnlyList<AzureLocation> ParseLocations(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<AzureLocation>();
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            var name = GetString(element, "name");
            if (string.IsNullOrWhiteSpace(name))
                continue;

            list.Add(new AzureLocation
            {
                Name = name,
                DisplayName = GetString(element, "displayName") ?? name
            });
        }

        return list;
    }

    public static string? ParseCliVersion(string rawJson)
    {
        var json = ExtractJsonPayload(rawJson);
        if (string.IsNullOrWhiteSpace(json))
            return null;

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            return null;

        return GetString(doc.RootElement, "azure-cli");
    }

    public static string ExtractJsonPayload(string rawOutput)
    {
        if (string.IsNullOrWhiteSpace(rawOutput))
            return string.Empty;

        var cleaned = CommandSanitizer.StripAnsi(rawOutput).Trim();
        if (cleaned.StartsWith('{') || cleaned.StartsWith('['))
            return cleaned;

        var firstObj = cleaned.IndexOf('{');
        var firstArr = cleaned.IndexOf('[');
        var start = (firstObj, firstArr) switch
        {
            (-1, -1) => -1,
            (-1, _) => firstArr,
            (_, -1) => firstObj,
            _ => Math.Min(firstObj, firstArr)
        };

        return start < 0 ? string.Empty : cleaned[start..].Trim();
    }

    private static AzureAccount? ReadAccount(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return null;

        var id = GetString(element, "id");
        if (string.IsNullOrWhiteSpace(id))
            return null;

        var userName = string.Empty;
        var userType = string.Empty;
        if (element.TryGetProperty("user", out var userEl) && userEl.ValueKind == JsonValueKind.Object)
        {
            userName = GetString(userEl, "name") ?? string.Empty;
            userType = GetString(userEl, "type") ?? string.Empty;
        }

        var managedBy = new List<string>();
        if (element.TryGetProperty("managedByTenants", out var managedEl) && managedEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in managedEl.EnumerateArray())
            {
                var tid = item.ValueKind == JsonValueKind.Object
                    ? GetString(item, "tenantId")
                    : item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                if (!string.IsNullOrWhiteSpace(tid))
                    managedBy.Add(tid);
            }
        }

        return new AzureAccount
        {
            Id = id,
            Name = GetString(element, "name") ?? id,
            State = GetString(element, "state") ?? string.Empty,
            IsDefault = GetBool(element, "isDefault"),
            TenantId = GetString(element, "tenantId") ?? string.Empty,
            TenantDisplayName = GetString(element, "tenantDisplayName"),
            TenantDefaultDomain = GetString(element, "tenantDefaultDomain"),
            HomeTenantId = GetString(element, "homeTenantId"),
            EnvironmentName = GetString(element, "environmentName") ?? "AzureCloud",
            UserName = userName,
            UserType = userType,
            ManagedByTenants = managedBy
        };
    }

    private static DateTimeOffset ParseExpiresOn(JsonElement root, string expiresOnRaw)
    {
        if (root.TryGetProperty("expires_on", out var epochEl))
        {
            if (epochEl.ValueKind == JsonValueKind.Number && epochEl.TryGetInt64(out var seconds))
                return DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime();

            if (epochEl.ValueKind == JsonValueKind.String && long.TryParse(epochEl.GetString(), out var strSeconds))
                return DateTimeOffset.FromUnixTimeSeconds(strSeconds).ToLocalTime();
        }

        if (!string.IsNullOrWhiteSpace(expiresOnRaw))
        {
            if (DateTimeOffset.TryParse(expiresOnRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed))
                return parsed;

            if (DateTime.TryParse(expiresOnRaw, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var parsedLocal))
                return new DateTimeOffset(parsedLocal);
        }

        return default;
    }

    private static string? GetString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop))
            return null;

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    private static bool GetBool(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop))
            return false;

        return prop.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(prop.GetString(), out var parsed) && parsed,
            _ => false
        };
    }
}
