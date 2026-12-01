namespace AzCliManager.Core.Models;

public sealed record AzureCloud
{
    public string Name { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public string Profile { get; init; } = string.Empty;
    public string ResourceManagerEndpoint { get; init; } = string.Empty;
    public string ActiveDirectoryEndpoint { get; init; } = string.Empty;
    public string ManagementEndpoint { get; init; } = string.Empty;
    public string PortalEndpoint { get; init; } = string.Empty;
}
