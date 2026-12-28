using System.Security.Cryptography;
using System.Text;
namespace Stark;

static class ProjectSecrets
{
    public static string Validate(string key)
    {
        key = key.Trim().ToUpperInvariant();
        if (!Regex.IsMatch(key, @"\A[A-Z_][A-Z0-9_]{0,100}\z") ||
            key is "PATH" or "PATHEXT" or "COMSPEC" or "SYSTEMROOT" or "WINDIR" or "HOST" or "PORT" or "NODE_OPTIONS" or "RUBYOPT" or "PYTHONPATH")
            throw new IOException("Enter a variable name such as APP_KEY. System and listener settings are reserved.");
        return key;
    }
    public static string Seal(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        try { return Convert.ToBase64String(ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    public static string Open(string encoded)
    {
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(encoded), null, DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}