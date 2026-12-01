namespace AzCliManager.Core.Models;

public enum ServicePrincipalAuthType
{
    ClientSecret,
    CertificatePath
}

public sealed class SavedServicePrincipal
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string AppId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public ServicePrincipalAuthType AuthType { get; set; } = ServicePrincipalAuthType.ClientSecret;
    public string? EncryptedSecret { get; set; }
    public string? CertificatePath { get; set; }
    public bool AllowNoSubscriptions { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset? LastUsedAt { get; set; }
}
