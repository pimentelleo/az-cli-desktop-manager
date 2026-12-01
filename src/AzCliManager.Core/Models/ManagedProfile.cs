namespace AzCliManager.Core.Models;

public sealed class ManagedProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#0078D4";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset LastUsedAt { get; set; } = DateTimeOffset.Now;

    // Cached summary for quick display in UI & Tray without swapping ~/.azure
    public string? CachedUserName { get; set; }
    public string? CachedUserType { get; set; }
    public string? CachedSubscriptionName { get; set; }
    public string? CachedSubscriptionId { get; set; }
    public string? CachedTenantId { get; set; }
    public string? CachedCloudName { get; set; }
}
