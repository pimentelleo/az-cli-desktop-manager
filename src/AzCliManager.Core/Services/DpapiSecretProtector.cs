using System.Security.Cryptography;
using System.Text;

namespace AzCliManager.Core.Services;

public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string ciphertext);
}

public sealed class DpapiSecretProtector : ISecretProtector
{
    private const string Prefix = "dpapi:";
    private static readonly byte[] AppEntropy = "AzCliDesktopManager.DPAPI.v1"u8.ToArray();

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
            return string.Empty;

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("A criptografia Windows DPAPI está disponível apenas no Windows.");

        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var protectedBytes = ProtectedData.Protect(plainBytes, AppEntropy, DataProtectionScope.CurrentUser);
        return Prefix + Convert.ToBase64String(protectedBytes);
    }

    public string Unprotect(string ciphertext)
    {
        if (string.IsNullOrEmpty(ciphertext))
            return string.Empty;

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("A descriptografia Windows DPAPI está disponível apenas no Windows.");

        if (!ciphertext.StartsWith(Prefix, StringComparison.Ordinal))
            throw new CryptographicException("Formato de segredo criptografado inválido.");

        var protectedBytes = Convert.FromBase64String(ciphertext[Prefix.Length..]);
        var plainBytes = ProtectedData.Unprotect(protectedBytes, AppEntropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(plainBytes);
    }
}
