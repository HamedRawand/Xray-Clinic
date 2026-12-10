using NasimXray.Api.Models;
using NasimXray.Shared.Dtos.Patients;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Services;

// Server-side checks of what a client sends. The client's forms already refuse most of this; the server is the only real gate
// (anything with a valid token can call the API directly), so the same rules live here and answer with a plain 400 message instead
// of letting a bad value travel to the database and come back as a 500.
// Every method returns null when the value is fine, otherwise the sentence to show.
public static class InputRules
{
    public const decimal MaxMoney = 99_999_999.99m;     // the money columns are numeric(10,2)

    public static string? Text(string? value, string field, int maxLength, bool required = false, bool allowNewLines = false)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return required ? $"{field} is required." : null;
        if (v.Length > maxLength) return $"{field} is too long ({maxLength} characters at most).";
        foreach (var c in v)
            if (char.IsControl(c) && !(allowNewLines && c is '\n' or '\r' or '\t'))
                return $"{field} contains characters that are not allowed.";
        return null;
    }

    // Name, birth date, sex, phone and address of a patient (new, edited, or registered during a check-in).
    public static string? Patient(PatientUpsertRequest r)
    {
        if (Text(r.FullName, "The patient's name", 150, required: true) is { } name) return name;
        if (Text(r.PhoneNumber, "The phone number", 30) is { } phone) return phone;
        if (Text(r.Address, "The address", 250, allowNewLines: true) is { } address) return address;

        var sex = r.Sex?.Trim();
        if (!string.IsNullOrEmpty(sex) && sex != "Male" && sex != "Female") return "Sex must be Male or Female.";

        if (r.DateOfBirth is { } dob)
        {
            var utc = dob.Kind == DateTimeKind.Local ? dob.ToUniversalTime() : dob;
            if (utc > DateTime.UtcNow.AddDays(1)) return "The date of birth cannot be in the future.";
            if (utc < new DateTime(1900, 1, 1)) return "The date of birth is not valid.";
        }
        return null;
    }

    // An amount of money: at least `min`, at most the column size, no more than two decimals.
    public static string? Money(decimal amount, string field, decimal min = 0.01m)
    {
        if (amount < min) return min == 0 ? $"{field} cannot be negative." : $"{field} must be at least {min:0.00}.";
        if (amount > MaxMoney) return $"{field} is too large.";
        if (decimal.Round(amount, 2) != amount) return $"{field} can have at most two decimal places.";
        return null;
    }

    public static string? Method(PaymentMethod method) =>
        Enum.IsDefined(method) ? null : "The payment method is not valid.";

    // A sign-in name: 3-50 letters, digits and . _ - @ (no spaces).
    public static string? Username(string? username)
    {
        var u = username?.Trim();
        if (string.IsNullOrEmpty(u)) return "The user name is required.";
        if (u.Length < 3 || u.Length > 50) return "The user name must be 3 to 50 characters.";
        if (!u.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' or '@'))
            return "The user name can only contain letters, digits and . _ - @";
        return null;
    }

    public static string? ExamType(string? name, string? modality, string? bodyPart, decimal price)
    {
        if (Text(name, "The exam name", 100, required: true) is { } n) return n;
        if (Text(modality, "The modality", 50) is { } m) return m;
        if (Text(bodyPart, "The body part", 50) is { } b) return b;
        return Money(price, "The price", min: 0);
    }

    // For log and audit lines: a name typed by a stranger, made safe (no control characters, bounded length).
    public static string Safe(string? value, int max = 50)
    {
        var s = new string((value ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return s.Length > max ? s[..max] : s;
    }
}
