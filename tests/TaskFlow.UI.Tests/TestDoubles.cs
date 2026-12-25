using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;

namespace TaskFlow.UI.Tests;

public sealed record RecordedRequest(
    string Method,
    string PathAndQuery,
    IReadOnlyDictionary<string, string> Headers,
    string? Body)
{
    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
}

/// <summary>In-memory HTTP handler that records every request and answers through a delegate.</summary>
public sealed class FakeApiHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string?, HttpResponseMessage> _responder;
    private readonly List<RecordedRequest> _requests = [];

    public FakeApiHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> responder) =>
        _responder = responder;

    public IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (_requests)
            {
                return _requests.ToArray();
            }
        }
    }

    public IEnumerable<RecordedRequest> RequestsTo(string method, string path) =>
        Requests.Where(r => r.Method == method && r.PathAndQuery.StartsWith(path, StringComparison.Ordinal));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in request.Headers)
        {
            headers[header.Key] = string.Join(",", header.Value);
        }

        lock (_requests)
        {
            _requests.Add(new RecordedRequest(
                request.Method.Method,
                request.RequestUri?.PathAndQuery ?? string.Empty,
                headers,
                body));
        }

        return _responder(request, body);
    }
}

public sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) =>
        new(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };
}

public sealed class TestSessionAccessor : ISessionAccessor
{
    public TestSessionAccessor(BffSession? session = null) => Current = session;

    public BffSession? Current { get; private set; }

    public BffSession Ensure() => Current ??= new BffSession("session-1", DateTimeOffset.UtcNow);

    public void SignIn(BffSession session) => Current = session;

    public void SignOut() => Current = null;

    public void Set(BffSession session) => Current = session;
}

public static class TestApi
{
    public static readonly TaskFlowApiOptions DefaultOptions = new()
    {
        BaseUrl = "http://api.test",
        TimeZoneId = "UTC",
        ProfileCacheSeconds = 0,
    };

    public static ApiTransport Transport(
        FakeApiHandler handler,
        ISessionAccessor accessor,
        TaskFlowApiOptions? options = null) =>
        new(
            new FakeHttpClientFactory(handler),
            Options.Create(options ?? DefaultOptions),
            accessor,
            NullLogger<ApiTransport>.Instance);

    public static HttpResponseMessage Json(
        int status,
        string json,
        string? etag = null,
        string? retryAfterSeconds = null,
        IReadOnlyList<string>? setCookies = null)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (etag is not null)
        {
            response.Headers.TryAddWithoutValidation("ETag", etag);
        }

        if (retryAfterSeconds is not null)
        {
            response.Headers.TryAddWithoutValidation("Retry-After", retryAfterSeconds);
        }

        if (setCookies is not null)
        {
            response.Headers.TryAddWithoutValidation("Set-Cookie", setCookies);
        }

        return response;
    }

    public static HttpResponseMessage NoContent(string? etag = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.NoContent);
        if (etag is not null)
        {
            response.Headers.TryAddWithoutValidation("ETag", etag);
        }

        return response;
    }

    public static HttpResponseMessage Problem(int status, string code, string? detail = null, string? traceId = "trace-1") =>
        Json(
            status,
            $$"""
            {"type":"about:blank","title":"problem","status":{{status}},"code":"{{code}}","detail":{{(detail is null ? "null" : $"\"{detail}\"")}},"traceId":"{{traceId}}"}
            """);
}
