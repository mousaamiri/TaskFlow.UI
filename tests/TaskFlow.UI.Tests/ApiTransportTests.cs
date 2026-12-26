using System.Net;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;
using TaskFlow.UI.Services.TaskFlowApi.Models;
using Xunit;

namespace TaskFlow.UI.Tests;

public sealed class ApiTransportTests
{
    private static string Future() => DateTimeOffset.UtcNow.AddMinutes(10).ToString("O");

    private static BffSession NewSession()
    {
        var session = new BffSession("s-1", DateTimeOffset.UtcNow);
        session.SetCsrf("csrf-1");
        return session;
    }

    [Fact]
    public async Task Login_Authenticated_SendsCsrf_AndStoresTokens()
    {
        var handler = new FakeApiHandler((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/auth/csrf" => TestApi.Json(
                    200,
                    """{"csrfToken":"csrf-1"}""",
                    setCookies: ["__Secure-tf_csrf=csrf-1; Path=/; Secure; HttpOnly"]),
                "/api/auth/login" => TestApi.Json(
                    200,
                    $$"""{"accessToken":"at-1","tokenType":"Bearer","expiresAtUtc":"{{Future()}}","status":"authenticated"}""",
                    setCookies: ["__Secure-tf_refresh=rt-1; Path=/; Secure; HttpOnly; Max-Age=3600"]),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var accessor = new TestSessionAccessor(new BffSession("s-1", DateTimeOffset.UtcNow));
        var auth = new AuthApiClient(TestApi.Transport(handler, accessor), accessor);

        var outcome = await auth.LoginAsync("user@example.com", "Secret123!", CancellationToken.None);

        Assert.Equal(LoginOutcomeKind.Authenticated, outcome.Kind);
        var session = accessor.Current!;
        Assert.Equal("at-1", session.AccessToken);
        Assert.Equal("rt-1", session.RefreshToken);
        Assert.Equal("csrf-1", session.CsrfToken);

        var login = Assert.Single(handler.RequestsTo("POST", "/api/auth/login"));
        Assert.Equal("csrf-1", login.Header("X-CSRF-TOKEN"));
        Assert.Contains("__Secure-tf_csrf=csrf-1", login.Header("Cookie"));
        Assert.Contains("\"email\":\"user@example.com\"", login.Body);
    }

    [Fact]
    public async Task Login_RequiresTwoFactor_DoesNotAuthenticate_AndCompletesWithCode()
    {
        var handler = new FakeApiHandler((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/auth/csrf" => TestApi.Json(200, """{"csrfToken":"csrf-1"}"""),
                "/api/auth/login" => TestApi.Json(
                    200,
                    $$"""{"status":"requiresTwoFactor","challengeToken":"ch-1","expiresAtUtc":"{{Future()}}"}"""),
                "/api/auth/login/2fa" => TestApi.Json(
                    200,
                    $$"""{"accessToken":"at-2","tokenType":"Bearer","expiresAtUtc":"{{Future()}}","status":"authenticated"}"""),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var accessor = new TestSessionAccessor(new BffSession("s-1", DateTimeOffset.UtcNow));
        var auth = new AuthApiClient(TestApi.Transport(handler, accessor), accessor);

        var outcome = await auth.LoginAsync("user@example.com", "Secret123!", CancellationToken.None);

        Assert.Equal(LoginOutcomeKind.RequiresTwoFactor, outcome.Kind);
        Assert.Null(accessor.Current!.AccessToken);
        Assert.Equal("ch-1", accessor.Current.PendingChallenge!.ChallengeToken);

        var completed = await auth.CompleteTwoFactorAsync("654321", CancellationToken.None);

        Assert.Equal(LoginOutcomeKind.Authenticated, completed.Kind);
        Assert.Equal("at-2", accessor.Current.AccessToken);
        Assert.Null(accessor.Current.PendingChallenge);
        var twoFactor = Assert.Single(handler.RequestsTo("POST", "/api/auth/login/2fa"));
        Assert.Contains("\"challengeToken\":\"ch-1\"", twoFactor.Body);
        Assert.Contains("\"code\":\"654321\"", twoFactor.Body);
    }

    [Fact]
    public async Task Login_RequiresEnrollment_DoesNotAuthenticate()
    {
        var handler = new FakeApiHandler((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/auth/csrf" => TestApi.Json(200, """{"csrfToken":"csrf-1"}"""),
                "/api/auth/login" => TestApi.Json(
                    200,
                    $$"""{"status":"requiresEnrollment","challengeToken":"ch-enroll","expiresAtUtc":"{{Future()}}"}"""),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var accessor = new TestSessionAccessor(new BffSession("s-1", DateTimeOffset.UtcNow));
        var auth = new AuthApiClient(TestApi.Transport(handler, accessor), accessor);

        var outcome = await auth.LoginAsync("user@example.com", "Secret123!", CancellationToken.None);

        Assert.Equal(LoginOutcomeKind.RequiresEnrollment, outcome.Kind);
        Assert.Null(accessor.Current!.AccessToken);
        Assert.Equal(PendingChallengeKind.Enrollment, accessor.Current.PendingChallenge!.Kind);
        Assert.Empty(handler.RequestsTo("POST", "/api/auth/refresh"));
    }

    [Fact]
    public async Task Login_Forbidden_DoesNotAttemptRefresh()
    {
        var handler = new FakeApiHandler((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/auth/csrf" => TestApi.Json(200, """{"csrfToken":"csrf-1"}"""),
                "/api/auth/login" => TestApi.Problem(403, "auth.denied"),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var accessor = new TestSessionAccessor(new BffSession("s-1", DateTimeOffset.UtcNow));
        var auth = new AuthApiClient(TestApi.Transport(handler, accessor), accessor);

        var outcome = await auth.LoginAsync("user@example.com", "wrong", CancellationToken.None);

        Assert.Equal(LoginOutcomeKind.Failed, outcome.Kind);
        Assert.Equal(403, outcome.Problem!.Status);
        Assert.Empty(handler.RequestsTo("POST", "/api/auth/refresh"));
        Assert.Null(accessor.Current!.AccessToken);
    }

    [Fact]
    public async Task ConcurrentRefresh_IsSingleFlight_AndRotatesTokenOnce()
    {
        var refreshCalls = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new FakeApiHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/auth/refresh")
            {
                Interlocked.Increment(ref refreshCalls);
                release.Task.GetAwaiter().GetResult();
                return TestApi.Json(
                    200,
                    $$"""{"accessToken":"at-new","tokenType":"Bearer","expiresAtUtc":"{{Future()}}","status":"authenticated"}""",
                    setCookies: ["__Secure-tf_refresh=rt-new; Path=/; Secure; HttpOnly; Max-Age=3600"]);
            }

            throw new InvalidOperationException("unexpected " + request.RequestUri);
        });

        var session = new BffSession("s-1", DateTimeOffset.UtcNow);
        session.SetTokens("at-old", DateTimeOffset.UtcNow.AddSeconds(-5));
        session.SetRefreshToken("rt-old", DateTimeOffset.UtcNow.AddDays(1));
        session.SetCsrf("csrf-1");
        var accessor = new TestSessionAccessor(session);
        var transport = TestApi.Transport(handler, accessor);

        var tasks = Enumerable.Range(0, 5)
            .Select(_ => Task.Run(() => transport.EnsureAccessTokenAsync(session, CancellationToken.None)))
            .ToArray();

        while (Volatile.Read(ref refreshCalls) == 0)
        {
            await Task.Delay(5);
        }

        await Task.Delay(100);
        release.SetResult();

        var results = await Task.WhenAll(tasks);

        Assert.All(results, Assert.True);
        Assert.Equal(1, refreshCalls);
        Assert.Equal("at-new", session.AccessToken);
        Assert.Equal("rt-new", session.RefreshToken);

        var refresh = Assert.Single(handler.RequestsTo("POST", "/api/auth/refresh"));
        Assert.Equal("csrf-1", refresh.Header("X-CSRF-TOKEN"));
        Assert.Contains("__Secure-tf_refresh=rt-old", refresh.Header("Cookie"));
    }

    [Fact]
    public async Task Logout_SendsCsrfAndRefreshCookie_AndRevokesSession()
    {
        var handler = new FakeApiHandler((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/auth/logout" => TestApi.NoContent(),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var session = new BffSession("s-1", DateTimeOffset.UtcNow);
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        session.SetRefreshToken("rt-1", DateTimeOffset.UtcNow.AddDays(1));
        session.SetCsrf("csrf-1");
        var accessor = new TestSessionAccessor(session);
        var auth = new AuthApiClient(TestApi.Transport(handler, accessor), accessor);

        var result = await auth.LogoutAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(session.Revoked);
        Assert.Null(session.AccessToken);
        var logout = Assert.Single(handler.RequestsTo("POST", "/api/auth/logout"));
        Assert.Equal("csrf-1", logout.Header("X-CSRF-TOKEN"));
        Assert.Contains("__Secure-tf_refresh=rt-1", logout.Header("Cookie"));
        Assert.Null(logout.Header("Authorization"));
    }

    [Fact]
    public async Task TwoSessions_DoNotShareAuthorizationOrCookies()
    {
        var handler = new FakeApiHandler((request, _) =>
            TestApi.Json(200, """{"userId":"11111111-1111-1111-1111-111111111111","userName":"u","isAuthenticated":true,"roles":[],"claims":[]}"""));
        var sessionA = new BffSession("a", DateTimeOffset.UtcNow);
        sessionA.SetTokens("token-a", DateTimeOffset.UtcNow.AddMinutes(10));
        sessionA.SetCookie("__Secure-tf_csrf", "csrf-a", DateTimeOffset.UtcNow.AddHours(1), "/");
        var sessionB = new BffSession("b", DateTimeOffset.UtcNow);
        sessionB.SetTokens("token-b", DateTimeOffset.UtcNow.AddMinutes(10));
        sessionB.SetCookie("__Secure-tf_csrf", "csrf-b", DateTimeOffset.UtcNow.AddHours(1), "/");

        var transportA = TestApi.Transport(handler, new TestSessionAccessor(sessionA));
        var transportB = TestApi.Transport(handler, new TestSessionAccessor(sessionB));

        await transportA.SendAsync<MeResponse>(HttpMethod.Get, "/api/me", authenticated: true, cancellationToken: CancellationToken.None);
        await transportB.SendAsync<MeResponse>(HttpMethod.Get, "/api/me", authenticated: true, cancellationToken: CancellationToken.None);

        var requests = handler.RequestsTo("GET", "/api/me").ToArray();
        Assert.Equal(2, requests.Length);
        Assert.Equal("Bearer token-a", requests[0].Header("Authorization"));
        Assert.Contains("csrf-a", requests[0].Header("Cookie"));
        Assert.Equal("Bearer token-b", requests[1].Header("Authorization"));
        Assert.Contains("csrf-b", requests[1].Header("Cookie"));
    }

    [Fact]
    public async Task NoContent_IsNotParsedAsJson()
    {
        var handler = new FakeApiHandler((_, _) => TestApi.NoContent("\"v2\""));
        var session = NewSession();
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        var transport = TestApi.Transport(handler, new TestSessionAccessor(session));

        var result = await transport.SendNoContentAsync(HttpMethod.Delete, "/api/projects/x", authenticated: true);

        Assert.True(result.IsSuccess);
        Assert.Equal("\"v2\"", result.ETag);
    }

    [Fact]
    public async Task ProblemJson_IsMappedWithCodeTraceAndErrors()
    {
        var handler = new FakeApiHandler((_, _) => TestApi.Json(
            400,
            """{"status":400,"code":"auth.invalid_request","detail":"bad","traceId":"trace-9","errors":{"email":["invalid"]}}"""));
        var session = NewSession();
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        var transport = TestApi.Transport(handler, new TestSessionAccessor(session));

        var result = await transport.SendAsync<MeResponse>(HttpMethod.Get, "/api/me", authenticated: true);

        Assert.False(result.IsSuccess);
        Assert.Equal(400, result.Problem!.Status);
        Assert.Equal("auth.invalid_request", result.Problem.Code);
        Assert.Equal("trace-9", result.Problem.TraceId);
        Assert.Contains("invalid", result.Problem.Errors["email"]);
    }

    [Fact]
    public async Task RateLimited_RespectsRetryAfter()
    {
        var handler = new FakeApiHandler((_, _) => TestApi.Json(429, "{}", retryAfterSeconds: "30"));
        var session = NewSession();
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        var transport = TestApi.Transport(handler, new TestSessionAccessor(session));

        var result = await transport.SendAsync<MeResponse>(HttpMethod.Get, "/api/me", authenticated: true);

        Assert.Equal(429, result.Problem!.Status);
        Assert.Equal(TimeSpan.FromSeconds(30), result.Problem.RetryAfter);
        Assert.Contains("30", ApiProblemMessages.Describe(result.Problem));
    }

    [Fact]
    public async Task TransportFailure_ReturnsStatusZero()
    {
        var handler = new FakeApiHandler((_, _) => throw new HttpRequestException("boom"));
        var session = NewSession();
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        var transport = TestApi.Transport(handler, new TestSessionAccessor(session));

        var result = await transport.SendAsync<MeResponse>(HttpMethod.Get, "/api/me", authenticated: true);

        Assert.Equal(0, result.Problem!.Status);
        Assert.True(result.Problem.IsTransportFailure);
        Assert.Contains("در دسترس نیست", ApiProblemMessages.Describe(result.Problem));
    }

    [Fact]
    public async Task UpdateProject_SendsQuotedIfMatch_AndMaps412()
    {
        var handler = new FakeApiHandler((request, _) =>
            request.RequestUri!.AbsolutePath == "/api/projects/22222222-2222-2222-2222-222222222222"
                ? TestApi.Problem(412, "concurrency.conflict")
                : throw new InvalidOperationException("unexpected " + request.RequestUri));
        var session = NewSession();
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        var projects = new ProjectsApiClient(TestApi.Transport(handler, new TestSessionAccessor(session)));

        var result = await projects.UpdateAsync(
            Guid.Parse("22222222-2222-2222-2222-222222222222"), "name", "desc", "\"v1\"", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.True(result.Problem!.IsPreconditionFailed);
        var request = Assert.Single(handler.RequestsTo("PUT", "/api/projects/"));
        Assert.Equal("\"v1\"", request.Header("If-Match"));
    }

    [Fact]
    public async Task TaskStatusChange_SendsIfMatch_AndMapsPreconditionFailed()
    {
        var projectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var taskId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var handler = new FakeApiHandler((_, _) => TestApi.Problem(412, "concurrency.conflict"));
        var session = NewSession();
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        var tasks = new TasksApiClient(TestApi.Transport(handler, new TestSessionAccessor(session)));

        var result = await tasks.ChangeStatusAsync(projectId, taskId, "Done", "\"v3\"", CancellationToken.None);

        Assert.True(result.Problem!.IsPreconditionFailed);
        var request = Assert.Single(handler.RequestsTo("PUT", $"/api/projects/{projectId}/tasks/{taskId}/status"));
        Assert.Equal("\"v3\"", request.Header("If-Match"));
        Assert.Contains("\"status\":\"Done\"", request.Body);
    }
}
