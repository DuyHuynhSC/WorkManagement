using WorkManagement.Helpers;
using Xunit;

namespace WorkManagement.Tests;

public class SecretProtectorSharedKeyTests
{
    [Fact]
    public void ProtectShared_And_Unprotect_WithSameMasterKey_RoundTrips()
    {
        const string key = "SharedMasterKey-2026!";
        const string secret = "OracleSysPassword#99";

        string encrypted = SecretProtector.ProtectShared(secret, key);

        Assert.StartsWith(SecretProtector.AesEncryptedPrefix, encrypted);
        Assert.True(SecretProtector.IsEncrypted(encrypted));
        Assert.Equal(secret, SecretProtector.Unprotect(encrypted, key));
    }

    [Fact]
    public void Unprotect_WithWrongMasterKey_ReturnsEmptyInsteadOfThrowing()
    {
        string encrypted = SecretProtector.ProtectShared("Secret123", "CorrectKey");
        string result = SecretProtector.Unprotect(encrypted, "WrongKey");
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Unprotect_BackwardCompatible_WithDpapiAndPlainText()
    {
        Assert.Equal("PlainValue", SecretProtector.Unprotect("PlainValue", "AnyKey"));

        string dpapi = SecretProtector.Protect("DpapiSecret");
        Assert.Equal("DpapiSecret", SecretProtector.Unprotect(dpapi, "AnyKey"));
    }
}
