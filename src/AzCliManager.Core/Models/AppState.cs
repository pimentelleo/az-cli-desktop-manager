namespace AzCliManager.Core.Models;

public enum AppThemePreference
{
    System,
    Light,
    Dark
}

public enum CloseWindowBehavior
{
    MinimizeToTray,
    ExitApplication
}

public sealed class AppSettings
{
    public AppThemePreference Theme { get; set; } = AppThemePreference.System;
    public CloseWindowBehavior CloseBehavior { get; set; } = CloseWindowBehavior.MinimizeToTray;
    public bool StartWithWindows { get; set; }
    public string? CustomAzCliPath { get; set; }
    public bool EnableExternalSync { get; set; } = true;
    public int ExternalSyncDebounceMs { get; set; } = 750;
    public int MaxCommandLogEntries { get; set; } = 250;
}

public sealed class PersistedAppState
{
    public AppSettings Settings { get; set; } = new();
    public string? ActiveProfileId { get; set; }
    public List<ManagedProfile> Profiles { get; set; } = [];
    public List<SavedServicePrincipal> ServicePrincipals { get; set; } = [];
    public Dictionary<string, EntityMetadata> SubscriptionMetadata { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, EntityMetadata> TenantMetadata { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
