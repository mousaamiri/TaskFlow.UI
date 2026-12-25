namespace TaskFlow.UI.Security;

/// <summary>
/// The only accepted QR payload format is <c>taskflow:user:&lt;guid&gt;</c>. Everything else (otpauth URIs,
/// URLs, other prefixes, empty GUIDs) is rejected without echoing the scanned content.
/// </summary>
public static class QrPayload
{
    public const string UserPrefix = "taskflow:user:";

    public static string ForUser(Guid userId) => $"{UserPrefix}{userId:D}";

    public static bool TryParseUserId(string? content, out Guid userId)
    {
        userId = Guid.Empty;
        if (string.IsNullOrEmpty(content) || !content.StartsWith(UserPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var raw = content[UserPrefix.Length..];
        if (raw.Length != 36)
        {
            return false;
        }

        return Guid.TryParseExact(raw, "D", out userId) && userId != Guid.Empty;
    }
}
