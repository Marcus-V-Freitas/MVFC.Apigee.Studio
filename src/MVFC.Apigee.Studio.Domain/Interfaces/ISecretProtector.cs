namespace MVFC.Apigee.Studio.Domain.Interfaces;

/// <summary>
/// Encrypts values that are written to disk.
/// </summary>
public interface ISecretProtector
{
    /// <summary>
    /// Encrypts a value.
    /// </summary>
    string Protect(string value);

    /// <summary>
    /// Decrypts a value. Null when it was encrypted by another user or machine.
    /// </summary>
    string? Unprotect(string protectedValue);
}
