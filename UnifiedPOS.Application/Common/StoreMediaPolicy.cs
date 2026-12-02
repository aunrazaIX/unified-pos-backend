namespace UnifiedPOS.Application.Common;

public static class StoreMediaPolicy
{
    public const int MaximumImages = 8;
    public const int MaximumFileBytes = 5 * 1024 * 1024;
    public const int MaximumPixels = 16_000_000;
    public const int MaximumDimension = 8192;

    public static string? ValidateMapsUrl(string? value)
    {
        if (value == null) return null;
        value = value.Trim();
        if (value.Length == 0) return null;
        if (value.Length > 2048 || value.Contains('\\') || value.Any(char.IsControl) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Port != 443 || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            throw PosException.Invalid("Supply an HTTPS Google Maps URL without credentials or a fragment.");
        var path = uri.AbsolutePath;
        var supported = uri.Host switch
        {
            "google.com" or "www.google.com" => path == "/maps" || path.StartsWith("/maps/", StringComparison.Ordinal),
            "maps.google.com" => true,
            "maps.app.goo.gl" => path.Length > 1 && path[1..].All(char.IsAsciiLetterOrDigit),
            "goo.gl" => path.StartsWith("/maps/", StringComparison.Ordinal) && path.Length > 6 && path[6..].All(char.IsAsciiLetterOrDigit),
            _ => false
        };
        if (!supported) throw PosException.Invalid("Unsupported Google Maps URL. Use google.com/maps, maps.google.com, maps.app.goo.gl or goo.gl/maps links.");
        return value;
    }
}
