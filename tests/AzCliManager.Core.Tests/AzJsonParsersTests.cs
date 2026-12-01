using AzCliManager.Core.Parsing;

namespace AzCliManager.Core.Tests;

public class AzJsonParsersTests
{
    [Fact]
    public void ParseAccounts_IgnoresLeadingWarningTextBeforeJsonArray()
    {
        const string raw = """
            WARNING: The command requires the extension foo.
            [
              {
                "environmentName": "AzureCloud",
                "homeTenantId": "tenant-home-1",
                "id": "sub-001",
                "isDefault": true,
                "name": "Production Core",
                "state": "Enabled",
                "tenantDefaultDomain": "contoso.com",
                "tenantDisplayName": "Contoso Corp",
                "tenantId": "tenant-001",
                "user": { "name": "leo@contoso.com", "type": "user" }
              }
            ]
            """;

        var accounts = AzJsonParsers.ParseAccounts(raw);

        var account = Assert.Single(accounts);
        Assert.Equal("sub-001", account.Id);
        Assert.Equal("Production Core", account.Name);
        Assert.True(account.IsDefault);
        Assert.True(account.IsEnabled);
        Assert.Equal("Contoso Corp", account.TenantLabel);
        Assert.Equal("leo@contoso.com", account.UserName);
    }

    [Fact]
    public void ParseAccessToken_PrefersUnixEpochExpiresOn()
    {
        var expectedUtc = new DateTimeOffset(2030, 5, 1, 12, 0, 0, TimeSpan.Zero);
        var epoch = expectedUtc.ToUnixTimeSeconds();

        var json = $$"""
            {
              "accessToken": "secret-jwt-value-1234567890",
              "expiresOn": "2020-01-01 00:00:00.000000",
              "expires_on": {{epoch}},
              "subscription": "sub-001",
              "tenant": "tenant-001",
              "tokenType": "Bearer"
            }
            """;

        var token = AzJsonParsers.ParseAccessToken(json, "https://management.azure.com/");

        Assert.NotNull(token);
        Assert.Equal(expectedUtc, token.ExpiresOn.ToUniversalTime());
        Assert.Equal("sub-001", token.Subscription);
        Assert.Contains("••••", token.MaskedToken);
    }

    [Fact]
    public void ParseCloudsAndDefaultsAndTenants_ParsesExpectedFields()
    {
        const string cloudsJson = """
            [
              {
                "isActive": true,
                "name": "AzureCloud",
                "profile": "latest",
                "endpoints": {
                  "resourceManager": "https://management.azure.com/",
                  "activeDirectory": "https://login.microsoftonline.com"
                }
              }
            ]
            """;

        var clouds = AzJsonParsers.ParseClouds(cloudsJson);
        var cloud = Assert.Single(clouds);
        Assert.Equal("AzureCloud", cloud.Name);
        Assert.True(cloud.IsActive);
        Assert.Equal("https://management.azure.com/", cloud.ResourceManagerEndpoint);

        const string defaultsJson = """
            [
              { "name": "group", "value": "rg-app", "source": "Local Context" },
              { "name": "location", "value": "brazilsouth", "source": "Local Context" }
            ]
            """;

        var defaults = AzJsonParsers.ParseDefaults(defaultsJson);
        Assert.Equal(2, defaults.Count);
        Assert.Equal("rg-app", defaults[0].Value);
        Assert.Equal("brazilsouth", defaults[1].Value);
    }
}
