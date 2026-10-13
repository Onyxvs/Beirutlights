namespace BeirutLights.Web.Services;

public static class ArabicText
{
    public static string Digits(int n) => string.Concat(n.ToString().Select(c => char.IsDigit(c) ? (char)('٠' + (c - '0')) : c));

    /// <summary>"منتج" with Arabic number agreement (1, 2, 3–10, 11+).</summary>
    public static string ProductCount(int n) => n switch
    {
        1 => "منتج واحد",
        2 => "منتجان",
        >= 3 and <= 10 => $"{Digits(n)} منتجات",
        _ => $"{Digits(n)} منتجًا"
    };
}
