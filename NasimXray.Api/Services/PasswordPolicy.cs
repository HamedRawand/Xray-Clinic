using System.Text;

namespace NasimXray.Api.Services;

// One rule set for every way a password can be set: a new user, an administrator's reset and a user changing their own.
// (Before, only "create" and "reset" checked the length and "change" checked nothing.)
public static class PasswordPolicy
{
    public const int MinLength = 8;

    // BCrypt only uses the first 72 bytes of a password; accepting more would silently ignore the rest.
    public const int MaxBytes = 72;

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password12", "password123", "passw0rd", "p@ssw0rd", "p@ssword",
        "12345678", "123456789", "1234567890", "123123123", "87654321", "11111111", "00000000", "88888888",
        "qwertyui", "qwerty123", "qwertyuiop", "abcd1234", "abc12345", "asdfghjk", "iloveyou", "welcome1", "letmein1",
        "admin123", "admin1234", "admin@123", "admin@1234", "administrator", "changeme", "changeme1",
    };

    // null = the password is acceptable; otherwise the reason, in plain words.
    public static string? Validate(string? password, string? username)
    {
        if (string.IsNullOrEmpty(password)) return "Password is required.";
        if (password.Length < MinLength) return $"Password must be at least {MinLength} characters.";
        if (Encoding.UTF8.GetByteCount(password) > MaxBytes) return $"Password is too long ({MaxBytes} bytes at most).";
        if (string.IsNullOrWhiteSpace(password)) return "Password cannot be only spaces.";
        if (password.Distinct().Count() == 1) return "Password cannot be one character repeated.";
        if (!string.IsNullOrWhiteSpace(username) && string.Equals(password.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase))
            return "Password cannot be the same as the user name.";
        if (Common.Contains(password.Trim())) return "That password is too common. Choose another one.";
        return null;
    }
}
