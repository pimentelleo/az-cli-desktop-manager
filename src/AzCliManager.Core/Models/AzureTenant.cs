namespace AzCliManager.Core.Models;

public sealed record AzureTenant
{
    public string TenantId { get; init; } = string.Empty;
    public string? DisplayName { get; init; }
    public string? DefaultDomain { get; init; }
    public string? TenantCategory { get; init; }
    public string? CountryCode { get; init; }
    public IReadOnlyList<string> Domains { get; init; } = [];
    public int SubscriptionCount { get; init; }
    public bool IsActive { get; init; }

    public string EffectiveName =>
        !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName :
        !string.IsNullOrWhiteSpace(DefaultDomain) ? DefaultDomain :
        TenantId;
}
