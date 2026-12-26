namespace TaskFlow.UI.Security;

public interface ISessionAccessor
{
    BffSession? Current { get; }

    BffSession Ensure();

    void SignIn(BffSession session);

    void SignOut();
}

public sealed class SessionAccessor(
    IHttpContextAccessor httpContextAccessor,
    BffSessionStore store,
    SessionCookieService cookies) : ISessionAccessor
{
    private bool _resolved;
    private BffSession? _current;

    public BffSession? Current
    {
        get
        {
            if (!_resolved)
            {
                _resolved = true;
                var context = httpContextAccessor.HttpContext;
                _current = context is null ? null : store.TryGet(cookies.Read(context));
            }

            return _current;
        }
    }

    public BffSession Ensure()
    {
        if (Current is { } existing)
        {
            return existing;
        }

        var context = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("A session can only be created inside an HTTP request.");
        var created = store.Create();
        cookies.Write(context, created.Id);
        _resolved = true;
        _current = created;
        return created;
    }

    public void SignIn(BffSession session)
    {
        var context = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("A session can only be signed in inside an HTTP request.");
        cookies.Write(context, session.Id);
        _resolved = true;
        _current = session;
    }

    public void SignOut()
    {
        var context = httpContextAccessor.HttpContext;
        if (context is not null)
        {
            cookies.Delete(context);
        }

        _resolved = true;
        _current = null;
    }
}
