using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using TaskFlow.UI.Services.TaskFlowApi;

namespace TaskFlow.UI.Security;

/// <summary>
/// Single-instance, in-memory session store. Sessions are lost on restart and are not shared between
/// replicas; see README for the deployment constraint.
/// </summary>
public sealed class BffSessionStore
{
    private readonly ConcurrentDictionary<string, BffSession> _sessions = new(StringComparer.Ordinal);
    private readonly TimeSpan _idleTimeout;
    private readonly TimeProvider _time;

    public BffSessionStore(IOptions<TaskFlowApiOptions> options, TimeProvider time)
    {
        _idleTimeout = TimeSpan.FromMinutes(Math.Max(5, options.Value.SessionIdleMinutes));
        _time = time;
    }

    public BffSession Create()
    {
        Sweep();
        var session = new BffSession(NewId(), _time.GetUtcNow());
        _sessions[session.Id] = session;
        return session;
    }

    public BffSession? TryGet(string? id)
    {
        if (string.IsNullOrEmpty(id) || !_sessions.TryGetValue(id, out var session))
        {
            return null;
        }

        var now = _time.GetUtcNow();
        if (IsExpired(session, now))
        {
            _sessions.TryRemove(id, out _);
            return null;
        }

        session.Touch(now);
        return session;
    }

    public BffSession Rotate(string? oldId)
    {
        var replacement = Create();
        if (!string.IsNullOrEmpty(oldId) && _sessions.TryGetValue(oldId, out var previous))
        {
            previous.CopyStateTo(replacement);
            _sessions.TryRemove(oldId, out _);
        }

        return replacement;
    }

    public void Remove(string? id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            _sessions.TryRemove(id, out _);
        }
    }

    private bool IsExpired(BffSession session, DateTimeOffset now)
    {
        if (now - session.LastSeenAtUtc > _idleTimeout)
        {
            return true;
        }

        return session.Revoked && session.AccessToken is null && session.RefreshToken is null;
    }

    private void Sweep()
    {
        var now = _time.GetUtcNow();
        foreach (var pair in _sessions)
        {
            if (IsExpired(pair.Value, now))
            {
                _sessions.TryRemove(pair.Key, out _);
            }
        }
    }

    private static string NewId()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
