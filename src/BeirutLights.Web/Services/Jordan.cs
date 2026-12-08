namespace BeirutLights.Web.Services;

/// <summary>Jordan-specific address and phone rules for accounts, addresses and checkout.</summary>
public static class Jordan
{
    public static readonly IReadOnlyList<string> Governorates =
    [
        "عمّان", "إربد", "الزرقاء", "البلقاء", "مادبا", "الكرك",
        "الطفيلة", "معان", "العقبة", "المفرق", "جرش", "عجلون"
    ];

    /// <summary>
    /// Normalises a Jordanian mobile number to +9627XXXXXXXX. Accepts 07XXXXXXXX, 7XXXXXXXX, 9627…, 009627… and +9627…,
    /// with spaces or dashes. Returns null when it is not a Jordanian mobile number (operators 77, 78, 79).
    /// </summary>
    public static string? NormalizeMobile(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var digits = new string(input.Where(char.IsAsciiDigit).ToArray());
        // Arabic-Indic digits typed on an Arabic keyboard
        if (digits.Length == 0)
            digits = new string(input.Where(char.IsDigit).Select(c => (char)('0' + (int)char.GetNumericValue(c))).ToArray());

        if (digits.StartsWith("00962")) digits = digits[5..];
        else if (digits.StartsWith("962")) digits = digits[3..];
        else if (digits.StartsWith('0')) digits = digits[1..];

        return digits.Length == 9 && digits[0] == '7' && digits[1] is '7' or '8' or '9'
            ? "+962" + digits
            : null;
    }

    /// <summary>+962791234567 → 079 123 4567 (how Jordanians write it).</summary>
    public static string FormatMobile(string normalized) =>
        normalized.StartsWith("+962") && normalized.Length == 13
            ? $"0{normalized[4..6]} {normalized[6..9]} {normalized[9..]}"
            : normalized;
}
