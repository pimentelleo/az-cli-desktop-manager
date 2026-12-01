using AzCliManager.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzCliManager.App.ViewModels;

public sealed partial class SubscriptionItemViewModel : ObservableObject
{
    public AzureAccount Account { get; }
    public EntityMetadata Metadata { get; }

    public SubscriptionItemViewModel(AzureAccount account, EntityMetadata metadata)
    {
        Account = account;
        Metadata = metadata;
    }

    public string Id => Account.Id;
    public string Name => Account.Name;
    public string State => Account.State;
    public bool IsEnabled => Account.IsEnabled;
    public bool IsDefault => Account.IsDefault;
    public string TenantId => Account.TenantId;
    public string TenantLabel => Account.TenantLabel;
    public string EnvironmentName => Account.EnvironmentName;
    public string UserName => Account.UserName;
    public string UserTypeDisplay => Account.UserTypeDisplay;

    public bool IsFavorite => Metadata.IsFavorite;
    public string? Alias => Metadata.Alias;
    public bool HasAlias => !string.IsNullOrWhiteSpace(Metadata.Alias);
    public string DisplayTitle => HasAlias ? Metadata.Alias! : Account.Name;
    public string? TagLabel => Metadata.TagLabel;
    public bool HasTag => !string.IsNullOrWhiteSpace(Metadata.TagLabel);
    public string TagColorHex => string.IsNullOrWhiteSpace(Metadata.TagColorHex) ? "#0078D4" : Metadata.TagColorHex!;
    public bool IsWarningHighlight => Metadata.IsWarningHighlight;
}

public sealed partial class TenantItemViewModel : ObservableObject
{
    public AzureTenant Tenant { get; }
    public EntityMetadata Metadata { get; }

    public TenantItemViewModel(AzureTenant tenant, EntityMetadata metadata)
    {
        Tenant = tenant;
        Metadata = metadata;
    }

    public string TenantId => Tenant.TenantId;
    public string EffectiveName => Tenant.EffectiveName;
    public string? DefaultDomain => Tenant.DefaultDomain;
    public string? TenantCategory => Tenant.TenantCategory;
    public int SubscriptionCount => Tenant.SubscriptionCount;
    public bool IsActive => Tenant.IsActive;
    public string SubscriptionCountLabel => SubscriptionCount == 1
        ? "1 subscription"
        : $"{SubscriptionCount} subscriptions";

    public bool IsFavorite => Metadata.IsFavorite;
    public string? Alias => Metadata.Alias;
    public bool HasAlias => !string.IsNullOrWhiteSpace(Metadata.Alias);
    public string DisplayTitle => HasAlias ? Metadata.Alias! : Tenant.EffectiveName;
    public string? TagLabel => Metadata.TagLabel;
    public bool HasTag => !string.IsNullOrWhiteSpace(Metadata.TagLabel);
    public string TagColorHex => string.IsNullOrWhiteSpace(Metadata.TagColorHex) ? "#0078D4" : Metadata.TagColorHex!;
}

public sealed partial class ProfileItemViewModel : ObservableObject
{
    private readonly Action<string>? _onActivate;

    public ManagedProfile Profile { get; }
    public bool IsActive { get; }

    public ProfileItemViewModel(ManagedProfile profile, bool isActive, Action<string>? onActivate = null)
    {
        Profile = profile;
        IsActive = isActive;
        _onActivate = onActivate;
    }

    public string Id => Profile.Id;
    public string Name => Profile.Name;
    public string Description => Profile.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Profile.Description);
    public string ColorHex => string.IsNullOrWhiteSpace(Profile.ColorHex) ? "#0078D4" : Profile.ColorHex;
    public string SummaryLine => !string.IsNullOrWhiteSpace(Profile.CachedSubscriptionName)
        ? $"{Profile.CachedSubscriptionName} • {Profile.CachedUserName ?? "Conectado"}"
        : !string.IsNullOrWhiteSpace(Profile.CachedUserName)
            ? Profile.CachedUserName!
            : "Sem sessão registrada ainda";
    public string CloudLabel => string.IsNullOrWhiteSpace(Profile.CachedCloudName) ? "AzureCloud" : Profile.CachedCloudName!;
    public string LastUsedLabel => $"Último uso: {Profile.LastUsedAt.ToLocalTime():dd/MM/yyyy HH:mm}";

    public void TriggerActivate() => _onActivate?.Invoke(Id);
}

public sealed partial class ServicePrincipalItemViewModel : ObservableObject
{
    public SavedServicePrincipal Model { get; }

    public ServicePrincipalItemViewModel(SavedServicePrincipal model)
    {
        Model = model;
    }

    public string Id => Model.Id;
    public string Name => Model.Name;
    public string AppId => Model.AppId;
    public string TenantId => Model.TenantId;
    public bool AllowNoSubscriptions => Model.AllowNoSubscriptions;
    public string AuthTypeBadge => Model.AuthType == ServicePrincipalAuthType.CertificatePath
        ? "Certificado local"
        : "Client Secret • DPAPI";
    public string LastUsedLabel => Model.LastUsedAt.HasValue
        ? $"Último login: {Model.LastUsedAt.Value.ToLocalTime():dd/MM/yyyy HH:mm}"
        : "Nunca utilizado";
}

public sealed class CloudItemViewModel
{
    public AzureCloud Cloud { get; }

    public CloudItemViewModel(AzureCloud cloud) => Cloud = cloud;

    public string Name => Cloud.Name;
    public bool IsActive => Cloud.IsActive;
    public string Profile => Cloud.Profile;
    public string ResourceManagerEndpoint => Cloud.ResourceManagerEndpoint;
    public string ActiveDirectoryEndpoint => Cloud.ActiveDirectoryEndpoint;
    public string ManagementEndpoint => Cloud.ManagementEndpoint;
}

public sealed class CommandLogItemViewModel
{
    public CommandLogEntry Entry { get; }

    public CommandLogItemViewModel(CommandLogEntry entry) => Entry = entry;

    public string TimestampLabel => Entry.Timestamp.ToLocalTime().ToString("HH:mm:ss");
    public string SanitizedCommand => Entry.SanitizedCommand;
    public string StatusLabel => Entry.StatusLabel;
    public string DurationLabel => Entry.Duration.TotalSeconds >= 1
        ? $"{Entry.Duration.TotalSeconds:F2}s"
        : $"{Entry.Duration.TotalMilliseconds:F0}ms";
    public bool IsSuccess => Entry.IsSuccess;
    public bool WasCancelled => Entry.WasCancelled;
    public string StatusColorHex => Entry.WasCancelled ? "#D97706" : Entry.IsSuccess ? "#059669" : "#DC2626";
    public string Stdout => string.IsNullOrWhiteSpace(Entry.Stdout) ? "(sem saída padrão)" : Entry.Stdout;
    public string Stderr => string.IsNullOrWhiteSpace(Entry.Stderr) ? "(sem saída de erro)" : Entry.Stderr;
    public bool HasStderr => !string.IsNullOrWhiteSpace(Entry.Stderr);
}
