using AzCliManager.Core.Services;

namespace AzCliManager.Core.Tests;

public class ProfileSwapServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _appDataDir;
    private readonly string _fakeAzureDir;

    public ProfileSwapServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"AzCliMgrTest-{Guid.NewGuid():N}");
        _appDataDir = Path.Combine(_tempRoot, "appdata");
        _fakeAzureDir = Path.Combine(_tempRoot, "dot-azure");
        Directory.CreateDirectory(_appDataDir);
        Directory.CreateDirectory(_fakeAzureDir);
    }

    [Fact]
    public async Task SwitchProfile_SwapsManagedFilesPreservingExtensionsAndSavesExternalChanges()
    {
        // Seed initial ~/.azure with session files + shared cliextensions/
        await File.WriteAllTextAsync(Path.Combine(_fakeAzureDir, "azureProfile.json"), "{\"profile\":\"A\"}");
        await File.WriteAllTextAsync(Path.Combine(_fakeAzureDir, "config"), "[defaults]\ngroup = rg-a");
        var extDir = Path.Combine(_fakeAzureDir, "cliextensions", "azure-devops");
        Directory.CreateDirectory(extDir);
        await File.WriteAllTextAsync(Path.Combine(extDir, "ext.txt"), "keep-me");

        var store = new JsonAppStateStore(_appDataDir);
        var swapper = new ProfileSwapService(store, watcher: null, azureConfigDirOverride: _fakeAzureDir);

        var profileA = await swapper.EnsureInitializedAsync();
        Assert.Equal("Padrão", profileA.Name);

        // Simulate external terminal change in ~/.azure before switching
        await File.WriteAllTextAsync(Path.Combine(_fakeAzureDir, "azureProfile.json"), "{\"profile\":\"A-updated\"}");

        // Create empty profile B and activate immediately
        var profileB = await swapper.CreateProfileAsync("Cliente B", "Isolado", "#10B981", cloneCurrentLive: false, activateImmediately: true);

        // Profile B is clean -> managed session files removed from ~/.azure, but cliextensions preserved!
        Assert.False(File.Exists(Path.Combine(_fakeAzureDir, "azureProfile.json")));
        Assert.False(File.Exists(Path.Combine(_fakeAzureDir, "config")));
        Assert.True(File.Exists(Path.Combine(extDir, "ext.txt")));

        // Simulate login in Profile B
        await File.WriteAllTextAsync(Path.Combine(_fakeAzureDir, "azureProfile.json"), "{\"profile\":\"B-logged-in\"}");

        // Switch back to Profile A -> A-updated and config restored!
        await swapper.SwitchProfileAsync(profileA.Id);
        Assert.Equal("{\"profile\":\"A-updated\"}", await File.ReadAllTextAsync(Path.Combine(_fakeAzureDir, "azureProfile.json")));
        Assert.Equal("[defaults]\ngroup = rg-a", await File.ReadAllTextAsync(Path.Combine(_fakeAzureDir, "config")));
        Assert.True(File.Exists(Path.Combine(extDir, "ext.txt")));

        // Switch back to Profile B -> B-logged-in restored and config absent!
        await swapper.SwitchProfileAsync(profileB.Id);
        Assert.Equal("{\"profile\":\"B-logged-in\"}", await File.ReadAllTextAsync(Path.Combine(_fakeAzureDir, "azureProfile.json")));
        Assert.False(File.Exists(Path.Combine(_fakeAzureDir, "config")));
    }

    [Fact]
    public async Task DeleteProfile_BlocksActiveAndLastProfile()
    {
        var store = new JsonAppStateStore(_appDataDir);
        var swapper = new ProfileSwapService(store, watcher: null, azureConfigDirOverride: _fakeAzureDir);
        var first = await swapper.EnsureInitializedAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => swapper.DeleteProfileAsync(first.Id));

        var second = await swapper.CreateProfileAsync("Secundário", "", "#7C3AED", cloneCurrentLive: false, activateImmediately: false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => swapper.DeleteProfileAsync(first.Id));

        await swapper.DeleteProfileAsync(second.Id);
        var loaded = await store.LoadAsync();
        Assert.Single(loaded.Profiles);
    }

    [Fact]
    public async Task SwitchProfile_RollsBackPreviousFilesWhenTargetWriteFails()
    {
        var liveProfile = Path.Combine(_fakeAzureDir, "azureProfile.json");
        var liveConfig = Path.Combine(_fakeAzureDir, "config");
        await File.WriteAllTextAsync(liveProfile, "{\"profile\":\"A-original\"}");
        await File.WriteAllTextAsync(liveConfig, "config-A");

        var store = new JsonAppStateStore(_appDataDir);
        var swapper = new ProfileSwapService(store, watcher: null, azureConfigDirOverride: _fakeAzureDir);
        await swapper.EnsureInitializedAsync();

        var profileB = await swapper.CreateProfileAsync("B", "", "#EF4444", cloneCurrentLive: false, activateImmediately: false);
        await File.WriteAllTextAsync(Path.Combine(swapper.GetProfileDirectory(profileB.Id), "azureProfile.json"), "{\"profile\":\"B\"}");
        await File.WriteAllTextAsync(Path.Combine(swapper.GetProfileDirectory(profileB.Id), "config"), "config-B");

        // Lock liveConfig exclusively so overwriting it fails mid-swap after azureProfile.json was already overwritten
        await using (new FileStream(liveConfig, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.ThrowsAsync<IOException>(() => swapper.SwitchProfileAsync(profileB.Id));
        }

        // Rollback must have restored azureProfile.json back to A-original
        Assert.Equal("{\"profile\":\"A-original\"}", await File.ReadAllTextAsync(liveProfile));
        Assert.Equal("config-A", await File.ReadAllTextAsync(liveConfig));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }
}
