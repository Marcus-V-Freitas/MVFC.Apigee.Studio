using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace MVFC.Apigee.Studio.Blazor.Services;

/// <summary>
/// Encrypts with the ASP.NET Core keys, which belong to the user of the operating system.
/// </summary>
internal sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("HttpClientVariables");

    /// <inheritdoc/>
    public string Protect(string value) => _protector.Protect(value);

    /// <inheritdoc/>
    public string? Unprotect(string protectedValue)
    {
        try
        {
            return _protector.Unprotect(protectedValue);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
