using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using TaskFlow.UI.Services.TaskFlowApi;

namespace TaskFlow.UI.Security;

/// <summary>Reads and writes the opaque, data-protected browser session cookie.</summary>
public sealed class SessionCookieService
{
    private const string ProtectorPurpose = "TaskFlow.UI.Session.v1";

    private readonly IDataProtector _protector;
    private readonly TaskFlowApiOptions _options;

    public SessionCookieService(IDataProtectionProvider provider, IOptions<TaskFlowApiOptions> options)
    {
        _protector = provider.CreateProtector(ProtectorPurpose);
        _options = options.Value;
    }

    public string? Read(HttpContext context)
    {
        var raw = context.Request.Cookies[_options.SessionCookieName];
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(raw);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public void Write(HttpContext context, string sessionId)
    {
        context.Response.Cookies.Append(
            _options.SessionCookieName,
            _protector.Protect(sessionId),
            BuildOptions(context, DateTimeOffset.UtcNow.AddMinutes(_options.SessionIdleMinutes)));
    }

    public void Delete(HttpContext context)
    {
        context.Response.Cookies.Delete(
            _options.SessionCookieName,
            BuildOptions(context, DateTimeOffset.UnixEpoch));
    }

    private static CookieOptions BuildOptions(HttpContext context, DateTimeOffset expiresAtUtc) => new()
    {
        HttpOnly = true,
        Secure = context.Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expiresAtUtc,
        IsEssential = true,
    };
}
