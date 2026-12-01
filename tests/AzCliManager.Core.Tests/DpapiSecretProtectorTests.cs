using System.Security.Cryptography;
using AzCliManager.Core.Services;

namespace AzCliManager.Core.Tests;

public class DpapiSecretProtectorTests
{
    [Fact]
    public void ProtectAndUnprotect_RoundTripsSecretWithoutPlaintextLeak()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var protector = new DpapiSecretProtector();
        const string secret = "p@ssw0rd!With&Special|Chars^%";

        var encrypted = protector.Protect(secret);

        Assert.StartsWith("dpapi:", encrypted);
        Assert.DoesNotContain(secret, encrypted);
        Assert.Equal(secret, protector.Unprotect(encrypted));
    }

    [Fact]
    public void Unprotect_ThrowsForInvalidPrefix()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var protector = new DpapiSecretProtector();
        Assert.Throws<CryptographicException>(() => protector.Unprotect("plaintext-secret"));
    }
}
