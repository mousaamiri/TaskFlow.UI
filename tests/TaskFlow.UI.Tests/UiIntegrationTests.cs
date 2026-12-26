using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskFlow.UI.Services.TaskFlowApi;
using Xunit;

namespace TaskFlow.UI.Tests;

/// <summary>Scriptable stand-in for the TaskFlow API used by the MVC integration tests.</summary>
public sealed class TaskFlowApiStub
{
    private static readonly Guid FixedUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid FixedProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public string LoginMode { get; set; } = "authenticated";

    public IReadOnlyList<string> Permissions { get; set; } =
        ["Tasks.Read", "Tasks.Update", "Tasks.Create", "Tasks.Assign", "Projects.Read", "Projects.Create", "Projects.Update", "Members.Manage"];

    public bool FailStatusChangeWith412 { get; set; }

    public FakeApiHandler CreateHandler() => new(Respond);

    private HttpResponseMessage Respond(HttpRequestMessage request, string? body)
    {
        var path = request.RequestUri!.AbsolutePath;
        var method = request.Method.Method;
        var bearer = request.Headers.Authorization?.Parameter;

        if (method == "GET" && path == "/api/auth/csrf")
        {
            return TestApi.Json(
                200,
                """{"csrfToken":"csrf-1"}""",
                setCookies: ["__Secure-tf_csrf=csrf-1; Path=/; Secure; HttpOnly"]);
        }

        if (method == "POST" && path == "/api/auth/login")
        {
            return LoginResponse(body);
        }

        if (method == "POST" && path == "/api/auth/login/2fa")
        {
            return Authenticated("token-2fa");
        }

        if (method == "POST" && path == "/api/auth/logout")
        {
            return TestApi.NoContent();
        }

        if (method == "GET" && path == "/api/me")
        {
            var name = bearer is null ? "unknown" : bearer.Replace("token-", string.Empty, StringComparison.Ordinal);
            return TestApi.Json(
                200,
                $$"""{"userId":"{{FixedUserId}}","userName":"{{name}}","isAuthenticated":true,"roles":[],"claims":[]}""");
        }

        if (method == "GET" && path == "/api/me/permissions")
        {
            var permissions = string.Join(",", Permissions.Select(p => $"\"{p}\""));
            return TestApi.Json(200, $$"""{"permissions":[{{permissions}}]}""");
        }

        if (method == "GET" && path == "/api/me/tasks")
        {
            var owner = bearer?.Replace("token-", string.Empty, StringComparison.Ordinal) ?? "unknown";
            var title = char.ToUpperInvariant(owner[0]) + owner[1..] + " Task";
            return TestApi.Json(200, PagedTask(title));
        }

        if (method == "GET" && path == "/api/projects")
        {
            return TestApi.Json(
                200,
                $$"""{"items":[{"id":"{{FixedProjectId}}","name":"Demo Project","description":"desc","createdAtUtc":"2026-01-01T00:00:00Z"}],"offset":0,"pageSize":20,"totalCount":1}""");
        }

        if (method == "GET" && path == $"/api/projects/{FixedProjectId}")
        {
            return TestApi.Json(
                200,
                $$"""{"id":"{{FixedProjectId}}","name":"Demo Project","description":"desc","createdAtUtc":"2026-01-01T00:00:00Z"}""",
                etag: "\"p1\"");
        }

        if (method == "POST" && path == $"/api/projects/{FixedProjectId}/tasks")
        {
            return TestApi.Json(201, $$"""{"id":"{{FixedProjectId}}"}""", etag: "\"t1\"");
        }

        if (method == "GET" && path == $"/api/projects/{FixedProjectId}/tasks/{FixedProjectId}")
        {
            return TestApi.Json(200, TaskJson("Detail Task", "Todo"), etag: "\"t1\"");
        }

        if (method == "PUT" && path.StartsWith($"/api/projects/{FixedProjectId}/tasks/", StringComparison.Ordinal)
            && path.EndsWith("/status", StringComparison.Ordinal))
        {
            return FailStatusChangeWith412
                ? TestApi.Problem(412, "concurrency.conflict")
                : TestApi.NoContent();
        }

        return TestApi.Problem(404, "not_found", "stub: " + method + " " + path);
    }

    private HttpResponseMessage LoginResponse(string? body)
    {
        var email = "user@example.com";
        if (!string.IsNullOrEmpty(body))
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("email", out var emailElement))
            {
                email = emailElement.GetString() ?? email;
            }
        }

        var owner = email.Split('@')[0].ToLowerInvariant();
        var future = DateTimeOffset.UtcNow.AddMinutes(10).ToString("O");

        return LoginMode switch
        {
            "requiresTwoFactor" => TestApi.Json(
                200,
                $$"""{"status":"requiresTwoFactor","challengeToken":"ch-2fa","expiresAtUtc":"{{future}}"}"""),
            "requiresEnrollment" => TestApi.Json(
                200,
                $$"""{"status":"requiresEnrollment","challengeToken":"ch-enr","expiresAtUtc":"{{future}}"}"""),
            "invalid" => TestApi.Problem(401, "auth.denied"),
            _ => Authenticated("token-" + owner),
        };
    }

    private static HttpResponseMessage Authenticated(string token) =>
        TestApi.Json(
            200,
            $$"""{"accessToken":"{{token}}","tokenType":"Bearer","expiresAtUtc":"{{DateTimeOffset.UtcNow.AddMinutes(10):O}}","status":"authenticated"}""",
            setCookies: ["__Secure-tf_refresh=rt-1; Path=/; Secure; HttpOnly; Max-Age=3600"]);

    private static string PagedTask(string title) =>
        $$"""{"items":[{{TaskJson(title, "Todo")}}],"offset":0,"pageSize":20,"totalCount":1}""";

    private static string TaskJson(string title, string status) =>
        $$"""
        {"id":"{{FixedProjectId}}","projectId":"{{FixedProjectId}}","title":"{{title}}","description":"d","status":"{{status}}","assigneeId":null,"createdBy":"{{FixedUserId}}","dueAtUtc":null,"createdAtUtc":"2026-01-01T00:00:00Z","updatedAtUtc":"2026-01-01T00:00:00Z","reopenedAtUtc":null,"lastReopenReason":null,"etag":"\"t1\""}
        """;
}

public sealed class UiWebFactory(FakeApiHandler handler) : WebApplicationFactory<Program>
{
    public FakeApiHandler Handler { get; } = handler;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.UseSetting("TaskFlowApi:BaseUrl", "http://api.test");
        builder.UseSetting("TaskFlowApi:TimeZoneId", "UTC");
        builder.UseSetting("TaskFlowApi:ProfileCacheSeconds", "0");
        builder.ConfigureServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddHttpClient(ApiTransport.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => Handler);
        });
    }
}

public sealed class UiIntegrationTests
{
    private static readonly Regex TokenPattern =
        new("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", RegexOptions.Compiled);

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string path)
    {
        var html = await client.GetStringAsync(path);
        var match = TokenPattern.Match(html);
        Assert.True(match.Success, "Antiforgery token was not rendered on " + path);
        return match.Groups[1].Value;
    }

    private static HttpClient NewClient(UiWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
        });

    private static async Task<HttpResponseMessage> PostLoginAsync(
        HttpClient client, string email, string password, string token) =>
        await client.PostAsync(
            "/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Email"] = email,
                ["Password"] = password,
                ["ReturnUrl"] = string.Empty,
            }));

    [Fact]
    public async Task LoginPage_Renders_WithAntiforgeryToken()
    {
        var stub = new TaskFlowApiStub();
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var response = await client.GetAsync("/account/login");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("ورود به TaskFlow", html);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.Contains("lang=\"fa\"", html);
        Assert.Contains("dir=\"rtl\"", html);
    }

    [Fact]
    public async Task PostLogin_WithoutAntiforgery_IsRejected()
    {
        var stub = new TaskFlowApiStub();
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var response = await client.PostAsync(
            "/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = "alice@example.com",
                ["Password"] = "Secret123!",
            }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(factory.Handler.RequestsTo("POST", "/api/auth/login"));
    }

    [Fact]
    public async Task Login_Authenticated_RedirectsToTasks_AndRendersMyTasks()
    {
        var stub = new TaskFlowApiStub();
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var token = await GetAntiforgeryTokenAsync(client, "/account/login");
        var login = await PostLoginAsync(client, "alice@example.com", "Secret123!", token);

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/", login.Headers.Location!.ToString());

        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, home.StatusCode);
        Assert.Equal("/tasks", home.Headers.Location!.ToString());

        var tasks = await client.GetAsync("/tasks");
        var html = await tasks.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, tasks.StatusCode);
        Assert.Contains("Alice Task", html);

        var apiLogin = Assert.Single(factory.Handler.RequestsTo("POST", "/api/auth/login"));
        Assert.Equal("csrf-1", apiLogin.Header("X-CSRF-TOKEN"));
        Assert.Contains("__Secure-tf_csrf=csrf-1", apiLogin.Header("Cookie"));

        var meRequests = factory.Handler.RequestsTo("GET", "/api/me").Where(r => r.PathAndQuery == "/api/me").ToArray();
        Assert.NotEmpty(meRequests);
        Assert.All(meRequests, r => Assert.Equal("Bearer token-alice", r.Header("Authorization")));

        Assert.True(login.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(cookies, c => c.StartsWith("tf_session=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Login_RequiresTwoFactor_RedirectsToTwoFactor()
    {
        var stub = new TaskFlowApiStub { LoginMode = "requiresTwoFactor" };
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var token = await GetAntiforgeryTokenAsync(client, "/account/login");
        var login = await PostLoginAsync(client, "alice@example.com", "Secret123!", token);

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/account/two-factor", login.Headers.Location!.ToString());
        Assert.Empty(factory.Handler.RequestsTo("GET", "/api/me"));
    }

    [Fact]
    public async Task Login_RequiresEnrollment_RedirectsToEnroll()
    {
        var stub = new TaskFlowApiStub { LoginMode = "requiresEnrollment" };
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var token = await GetAntiforgeryTokenAsync(client, "/account/login");
        var login = await PostLoginAsync(client, "alice@example.com", "Secret123!", token);

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/account/enroll", login.Headers.Location!.ToString());
        Assert.Empty(factory.Handler.RequestsTo("GET", "/api/me"));
    }

    [Fact]
    public async Task Unauthenticated_Projects_RedirectsToLogin()
    {
        var stub = new TaskFlowApiStub();
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var response = await client.GetAsync("/projects");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/login", response.Headers.Location!.ToString());
        Assert.Empty(factory.Handler.RequestsTo("GET", "/api/projects"));
    }

    [Fact]
    public async Task TwoClients_HaveIsolatedSessionsAndTokens()
    {
        var stub = new TaskFlowApiStub();
        using var factory = new UiWebFactory(stub.CreateHandler());
        var aliceClient = NewClient(factory);
        var bobClient = NewClient(factory);

        var aliceToken = await GetAntiforgeryTokenAsync(aliceClient, "/account/login");
        var bobToken = await GetAntiforgeryTokenAsync(bobClient, "/account/login");
        await PostLoginAsync(aliceClient, "alice@example.com", "Secret123!", aliceToken);
        await PostLoginAsync(bobClient, "bob@example.com", "Secret123!", bobToken);

        var aliceHtml = await (await aliceClient.GetAsync("/tasks")).Content.ReadAsStringAsync();
        var bobHtml = await (await bobClient.GetAsync("/tasks")).Content.ReadAsStringAsync();

        Assert.Contains("Alice Task", aliceHtml);
        Assert.DoesNotContain("Bob Task", aliceHtml);
        Assert.Contains("Bob Task", bobHtml);
        Assert.DoesNotContain("Alice Task", bobHtml);

        var authorizations = factory.Handler.RequestsTo("GET", "/api/me/tasks")
            .Select(r => r.Header("Authorization"))
            .ToArray();
        Assert.Contains("Bearer token-alice", authorizations);
        Assert.Contains("Bearer token-bob", authorizations);
    }

    [Fact]
    public async Task PostLogout_WithoutAntiforgery_IsRejected()
    {
        var stub = new TaskFlowApiStub();
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var response = await client.PostAsync("/account/logout", new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(factory.Handler.RequestsTo("POST", "/api/auth/logout"));
    }

    [Fact]
    public async Task TaskStatusChange_Conflict_ShowsPersianMessage()
    {
        var stub = new TaskFlowApiStub { FailStatusChangeWith412 = true };
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var token = await GetAntiforgeryTokenAsync(client, "/account/login");
        await PostLoginAsync(client, "alice@example.com", "Secret123!", token);
        var projectId = "22222222-2222-2222-2222-222222222222";
        var taskId = "22222222-2222-2222-2222-222222222222";

        var detail = await client.GetAsync($"/projects/{projectId}/tasks/{taskId}");
        var detailHtml = await detail.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var pageToken = TokenPattern.Match(detailHtml).Groups[1].Value;

        var post = await client.PostAsync(
            $"/projects/{projectId}/tasks/{taskId}/status",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = pageToken,
                ["status"] = "Done",
                ["etag"] = "\"t1\"",
            }));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        var follow = await client.GetAsync(post.Headers.Location!.ToString());
        var followHtml = await follow.Content.ReadAsStringAsync();
        Assert.Contains("تغییر کرده است", followHtml);

        var apiCall = Assert.Single(factory.Handler.RequestsTo("PUT", $"/api/projects/{projectId}/tasks/{taskId}/status"));
        Assert.Equal("\"t1\"", apiCall.Header("If-Match"));
    }

    [Fact]
    public async Task CreateTask_WithEmptyOptionalFields_RedirectsToTaskDetail()
    {
        var stub = new TaskFlowApiStub();
        using var factory = new UiWebFactory(stub.CreateHandler());
        var client = NewClient(factory);

        var token = await GetAntiforgeryTokenAsync(client, "/account/login");
        await PostLoginAsync(client, "alice@example.com", "Secret123!", token);
        var projectId = "22222222-2222-2222-2222-222222222222";

        var form = await client.GetStringAsync($"/projects/{projectId}/tasks/new");
        var pageToken = TokenPattern.Match(form).Groups[1].Value;

        var post = await client.PostAsync(
            $"/projects/{projectId}/tasks/new",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = pageToken,
                ["Title"] = "New Task",
                ["Description"] = string.Empty,
                ["AssigneeId"] = string.Empty,
                ["DueAtLocal"] = string.Empty,
            }));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal($"/projects/{projectId}/tasks/{projectId}", post.Headers.Location!.ToString());

        var apiCall = Assert.Single(factory.Handler.RequestsTo("POST", $"/api/projects/{projectId}/tasks"));
        Assert.Contains("\"title\":\"New Task\"", apiCall.Body);
        Assert.Contains("\"assigneeId\":null", apiCall.Body);
    }
}
