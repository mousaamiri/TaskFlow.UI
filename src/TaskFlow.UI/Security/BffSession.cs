using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Security;

public sealed record PendingChallenge(string ChallengeToken, DateTimeOffset ExpiresAtUtc, PendingChallengeKind Kind);

public enum PendingChallengeKind
{
    TwoFactor = 1,
    Enrollment = 2,
}

public sealed record TwoFactorSetupState(string SharedKey, string AuthenticatorUri);

internal sealed record ApiCookie(string Name, string Value, DateTimeOffset? ExpiresAtUtc, string Path);

/// <summary>
/// Server-side state for one browser session. Tokens, API cookies, the API CSRF token and pending
/// two-factor challenges never leave the server; the browser only holds an opaque session id.
/// </summary>
public sealed class BffSession
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ApiCookie> _cookies = new(StringComparer.Ordinal);

    public BffSession(string id, DateTimeOffset nowUtc)
    {
        Id = id;
        CreatedAtUtc = nowUtc;
        LastSeenAtUtc = nowUtc;
    }

    public string Id { get; }

    public DateTimeOffset CreatedAtUtc { get; }

    public DateTimeOffset LastSeenAtUtc { get; private set; }

    /// <summary>Serializes refresh/logout for this session so rotation never races.</summary>
    public SemaphoreSlim RefreshLock { get; } = new(1, 1);

    public string? AccessToken { get; private set; }

    public DateTimeOffset AccessExpiresAtUtc { get; private set; }

    public string? RefreshToken { get; private set; }

    public DateTimeOffset RefreshExpiresAtUtc { get; private set; }

    public bool Revoked { get; private set; }

    public string? CsrfToken { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserName { get; private set; }

    public IReadOnlyList<string> Roles { get; private set; } = [];

    public IReadOnlyList<MeClaimResponse> Claims { get; private set; } = [];

    public IReadOnlyList<string> Permissions { get; private set; } = [];

    public DateTimeOffset? ProfileFetchedAtUtc { get; private set; }

    public PendingChallenge? PendingChallenge { get; private set; }

    public TwoFactorSetupState? PendingEnrollment { get; private set; }

    public TwoFactorSetupState? PendingSetup { get; private set; }

    public IReadOnlyList<string>? PendingRecoveryCodes { get; private set; }

    public void Touch(DateTimeOffset nowUtc) => LastSeenAtUtc = nowUtc;

    public void SetTokens(string accessToken, DateTimeOffset expiresAtUtc)
    {
        lock (_gate)
        {
            AccessToken = accessToken;
            AccessExpiresAtUtc = expiresAtUtc;
            Revoked = false;
        }
    }

    public void SetRefreshToken(string token, DateTimeOffset expiresAtUtc)
    {
        lock (_gate)
        {
            RefreshToken = token;
            RefreshExpiresAtUtc = expiresAtUtc;
        }
    }

    public void ClearRefreshToken()
    {
        lock (_gate)
        {
            RefreshToken = null;
            RefreshExpiresAtUtc = default;
        }
    }

    public void MarkRevoked()
    {
        lock (_gate)
        {
            Revoked = true;
            AccessToken = null;
            AccessExpiresAtUtc = default;
            RefreshToken = null;
            RefreshExpiresAtUtc = default;
            CsrfToken = null;
            _cookies.Clear();
            UserId = null;
            UserName = null;
            Roles = [];
            Claims = [];
            Permissions = [];
            ProfileFetchedAtUtc = null;
            PendingChallenge = null;
            PendingEnrollment = null;
            PendingSetup = null;
            PendingRecoveryCodes = null;
        }
    }

    public void ClearUserData()
    {
        lock (_gate)
        {
            UserId = null;
            UserName = null;
            Roles = [];
            Claims = [];
            Permissions = [];
            ProfileFetchedAtUtc = null;
            PendingSetup = null;
            PendingRecoveryCodes = null;
        }
    }

    public void SetCsrf(string? token)
    {
        lock (_gate)
        {
            CsrfToken = token;
        }
    }

    public void SetCookie(string name, string value, DateTimeOffset? expiresAtUtc, string path)
    {
        lock (_gate)
        {
            _cookies[name] = new ApiCookie(name, value, expiresAtUtc, string.IsNullOrEmpty(path) ? "/" : path);
        }
    }

    public void RemoveCookie(string name)
    {
        lock (_gate)
        {
            _cookies.Remove(name);
        }
    }

    public string BuildCookieHeader(string requestPath)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            var parts = new List<string>(_cookies.Count);
            foreach (var cookie in _cookies.Values)
            {
                if (cookie.ExpiresAtUtc is { } expires && expires <= now)
                {
                    continue;
                }

                if (!requestPath.StartsWith(cookie.Path, StringComparison.Ordinal))
                {
                    continue;
                }

                parts.Add($"{cookie.Name}={cookie.Value}");
            }

            return string.Join("; ", parts);
        }
    }

    public void SetProfile(MeResponse me, IReadOnlyList<string> permissions, DateTimeOffset fetchedAtUtc)
    {
        lock (_gate)
        {
            UserId = me.UserId;
            UserName = me.UserName;
            Roles = me.Roles;
            Claims = me.Claims;
            Permissions = permissions;
            ProfileFetchedAtUtc = fetchedAtUtc;
        }
    }

    public void InvalidateProfile()
    {
        lock (_gate)
        {
            ProfileFetchedAtUtc = null;
        }
    }

    public void SetPendingChallenge(PendingChallenge challenge)
    {
        lock (_gate)
        {
            PendingChallenge = challenge;
        }
    }

    public void ClearPendingChallenge()
    {
        lock (_gate)
        {
            PendingChallenge = null;
        }
    }

    public void SetPendingEnrollment(TwoFactorSetupState? state)
    {
        lock (_gate)
        {
            PendingEnrollment = state;
        }
    }

    public void SetPendingSetup(TwoFactorSetupState? state)
    {
        lock (_gate)
        {
            PendingSetup = state;
        }
    }

    public void SetPendingRecoveryCodes(IReadOnlyList<string>? codes)
    {
        lock (_gate)
        {
            PendingRecoveryCodes = codes;
        }
    }

    public IReadOnlyList<string>? TakePendingRecoveryCodes()
    {
        lock (_gate)
        {
            var codes = PendingRecoveryCodes;
            PendingRecoveryCodes = null;
            return codes;
        }
    }

    /// <summary>Copies the authenticated state into a freshly rotated session id.</summary>
    public void CopyStateTo(BffSession target)
    {
        lock (_gate)
        {
            target.AccessToken = AccessToken;
            target.AccessExpiresAtUtc = AccessExpiresAtUtc;
            target.RefreshToken = RefreshToken;
            target.RefreshExpiresAtUtc = RefreshExpiresAtUtc;
            target.Revoked = Revoked;
            target.CsrfToken = CsrfToken;
            target.UserId = UserId;
            target.UserName = UserName;
            target.Roles = Roles;
            target.Claims = Claims;
            target.Permissions = Permissions;
            target.ProfileFetchedAtUtc = ProfileFetchedAtUtc;
            target.PendingChallenge = PendingChallenge;
            target.PendingEnrollment = PendingEnrollment;
            target.PendingSetup = PendingSetup;
            target.PendingRecoveryCodes = PendingRecoveryCodes;
            target._cookies.Clear();
            foreach (var pair in _cookies)
            {
                target._cookies[pair.Key] = pair.Value;
            }
        }
    }
}
