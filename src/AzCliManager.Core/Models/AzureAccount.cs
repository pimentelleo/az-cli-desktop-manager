namespace AzCliManager.Core.Models;

public sealed record AzureAccount
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public bool IsDefault { get; init; }
    public string TenantId { get; init; } = string.Empty;
    public string? TenantDisplayName { get; init; }
    public string? TenantDefaultDomain { get; init; }
    public string? HomeTenantId { get; init; }
    public string EnvironmentName { get; init; } = "AzureCloud";
    public string UserName { get; init; } = string.Empty;
    public string UserType { get; init; } = string.Empty;
    public IReadOnlyList<string> ManagedByTenants { get; init; } = [];

    public bool IsEnabled => string.Equals(State, "Enabled", StringComparison.OrdinalIgnoreCase);

    public string TenantLabel =>
        !string.IsNullOrWhiteSpace(TenantDisplayName) ? TenantDisplayName :
        !string.IsNullOrWhiteSpace(TenantDefaultDomain) ? TenantDefaultDomain :
        TenantId;

    public string UserTypeDisplay => UserType.ToLowerInvariant() switch
    {
        "serviceprincipal" => "Service Principal",
        "managedidentity" => "Managed Identity",
        "user" => "Usuário",
        _ => string.IsNullOrWhiteSpace(UserType) ? "Conta" : UserType
    };
}
