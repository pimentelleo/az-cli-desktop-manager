using AzCliManager.Core.Models;
using AzCliManager.Core.Services;

namespace AzCliManager.Core.Tests;

public class JsonAppStateStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"AzCliStateTest-{Guid.NewGuid():N}");

    [Fact]
    public async Task UpdateAndReload_PersistsMetadataSettingsAndServicePrincipals()
    {
        var store1 = new JsonAppStateStore(_tempDir);
        await store1.UpdateAsync(s =>
        {
            s.Settings.Theme = AppThemePreference.Dark;
            s.SubscriptionMetadata["sub-1"] = new EntityMetadata
            {
                IsFavorite = true,
                Alias = "Core Prod",
                TagLabel = "Produção",
                TagColorHex = "#DC2626",
                IsWarningHighlight = true
            };
            s.ServicePrincipals.Add(new SavedServicePrincipal
            {
                Name = "CI Bot",
                AppId = "app-1",
                TenantId = "tenant-1",
                EncryptedSecret = "dpapi:fake"
            });
        });

        var store2 = new JsonAppStateStore(_tempDir);
        var loaded = await store2.LoadAsync();

        Assert.Equal(AppThemePreference.Dark, loaded.Settings.Theme);
        Assert.True(loaded.SubscriptionMetadata.TryGetValue("SUB-1", out var meta));
        Assert.Equal("Core Prod", meta.Alias);
        Assert.True(meta.IsWarningHighlight);
        Assert.Single(loaded.ServicePrincipals);
        Assert.Equal("CI Bot", loaded.ServicePrincipals[0].Name);
    }

    [Fact]
    public async Task Load_RecoversGracefullyFromCorruptedJsonFile()
    {
        Directory.CreateDirectory(_tempDir);
        await File.WriteAllTextAsync(Path.Combine(_tempDir, "state.json"), "{ invalid json");

        var store = new JsonAppStateStore(_tempDir);
        var state = await store.LoadAsync();

        Assert.NotNull(state);
        Assert.Empty(state.Profiles);
        Assert.NotEmpty(Directory.GetFiles(_tempDir, "state.json.corrupt-*.bak"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }
}
