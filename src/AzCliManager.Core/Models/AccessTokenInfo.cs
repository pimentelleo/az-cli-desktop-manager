namespace AzCliManager.Core.Models;

public enum TokenHealthState
{
    Unknown,
    Valid,
    ExpiringSoon,
    Expired
}

public sealed record AccessTokenInfo
{
    public string AccessToken { get; init; } = string.Empty;
    public DateTimeOffset ExpiresOn { get; init; }
    public string ExpiresOnRaw { get; init; } = string.Empty;
    public string Subscription { get; init; } = string.Empty;
    public string Tenant { get; init; } = string.Empty;
    public string TokenType { get; init; } = "Bearer";
    public string Resource { get; init; } = "https://management.azure.com/";
    public DateTimeOffset FetchedAt { get; init; } = DateTimeOffset.Now;

    public TimeSpan Remaining => ExpiresOn - DateTimeOffset.Now;

    public TokenHealthState GetHealthState(DateTimeOffset? now = null)
    {
        if (ExpiresOn == default)
            return TokenHealthState.Unknown;

        var remaining = ExpiresOn - (now ?? DateTimeOffset.Now);
        if (remaining <= TimeSpan.Zero)
            return TokenHealthState.Expired;
        if (remaining <= TimeSpan.FromMinutes(10))
            return TokenHealthState.ExpiringSoon;
        return TokenHealthState.Valid;
    }

    public string MaskedToken
    {
        get
        {
            if (string.IsNullOrEmpty(AccessToken))
                return string.Empty;
            if (AccessToken.Length <= 20)
                return new string('•', AccessToken.Length);
            return $"{AccessToken[..12]}••••••••••••{AccessToken[^6..]}";
        }
    }
}
