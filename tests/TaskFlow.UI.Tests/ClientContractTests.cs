using System.Text.Json;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;
using TaskFlow.UI.Services.TaskFlowApi.Models;
using Xunit;

namespace TaskFlow.UI.Tests;

/// <summary>
/// Verifies that every typed API client hits the exact method/path/headers/body of the TaskFlow API
/// contract (50 controller operations). Test doubles are used only here.
/// </summary>
public sealed class ClientContractTests
{
    private static readonly Guid Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Id2 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static (ApiTransport Transport, BffSession Session, FakeApiHandler Handler) Setup(
        Func<HttpRequestMessage, string?, HttpResponseMessage> responder)
    {
        var handler = new FakeApiHandler(responder);
        var session = new BffSession("s-1", DateTimeOffset.UtcNow);
        session.SetTokens("at-1", DateTimeOffset.UtcNow.AddMinutes(10));
        session.SetCsrf("csrf-1");
        session.SetRefreshToken("rt-1", DateTimeOffset.UtcNow.AddDays(1));
        var accessor = new TestSessionAccessor(session);
        return (TestApi.Transport(handler, accessor), session, handler);
    }

    private static HttpResponseMessage Ok(string json = "{}") => TestApi.Json(200, json);

    private static HttpResponseMessage Accepted() => TestApi.Json(202, string.Empty);

    private static HttpResponseMessage NoContent() => TestApi.NoContent();

    [Fact]
    public async Task Auth_AnonymousAccountEndpoints_Contract()
    {
        var (transport, _, handler) = Setup((_, _) => Accepted());
        var auth = new AuthApiClient(transport, new TestSessionAccessor());

        await auth.RegisterAsync("a@b.c", "Ali", "IT", "Secret123!", CancellationToken.None);
        await auth.ConfirmEmailAsync("a@b.c", "tok", CancellationToken.None);
        await auth.ResendConfirmationAsync("a@b.c", CancellationToken.None);
        await auth.ForgotPasswordAsync("a@b.c", CancellationToken.None);
        await auth.ResetPasswordAsync("a@b.c", "tok", "NewSecret1!", CancellationToken.None);

        var requests = handler.Requests;
        Assert.Equal(
            ["/api/auth/register", "/api/auth/confirm-email", "/api/auth/resend-confirmation", "/api/auth/forgot-password", "/api/auth/reset-password"],
            requests.Select(r => r.PathAndQuery).ToArray());
        Assert.All(requests, r => Assert.Equal("POST", r.Method));
        Assert.All(requests, r => Assert.Null(r.Header("Authorization")));
        Assert.All(requests, r => Assert.Null(r.Header("X-CSRF-TOKEN")));
        Assert.Contains("\"displayName\":\"Ali\"", requests[0].Body);
        Assert.Contains("\"department\":\"IT\"", requests[0].Body);
        Assert.Contains("\"newPassword\":\"NewSecret1!\"", requests[4].Body);
    }

    [Fact]
    public async Task Auth_EnrollmentAndTwoFactorSetup_Contract()
    {
        var (transport, session, handler) = Setup((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/auth/2fa/enroll/begin" => Ok("""{"sharedKey":"KEY","authenticatorUri":"otpauth://totp/TaskFlow"}"""),
                "/api/auth/2fa/enroll/confirm" => Ok(
                    $$"""{"accessToken":"at-2","tokenType":"Bearer","expiresAtUtc":"{{DateTimeOffset.UtcNow.AddMinutes(10):O}}","status":"authenticated","recoveryCodes":["c1","c2"]}"""),
                "/api/auth/2fa/setup" => Ok("""{"sharedKey":"KEY2","authenticatorUri":"otpauth://totp/TaskFlow"}"""),
                "/api/auth/2fa/confirm" => Ok("""{"recoveryCodes":["d1"]}"""),
                "/api/auth/2fa/recovery-codes/regenerate" => Ok("""{"recoveryCodes":["e1"]}"""),
                "/api/auth/2fa/disable" => NoContent(),
                "/api/auth/logout-all" => NoContent(),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var auth = new AuthApiClient(transport, new TestSessionAccessor(session));
        session.SetPendingChallenge(new PendingChallenge("ch-enr", DateTimeOffset.UtcNow.AddMinutes(5), PendingChallengeKind.Enrollment));

        var begin = await auth.BeginEnrollmentAsync(null, CancellationToken.None);
        var confirm = await auth.ConfirmEnrollmentAsync("123456", CancellationToken.None);
        var setup = await auth.BeginSetupAsync("pw", CancellationToken.None);
        var confirmSetup = await auth.ConfirmSetupAsync("pw", "654321", CancellationToken.None);
        var regen = await auth.RegenerateRecoveryCodesAsync("pw", CancellationToken.None);
        var disable = await auth.DisableTwoFactorAsync("pw", "111111", CancellationToken.None);
        var logoutAll = await auth.LogoutAllAsync(CancellationToken.None);

        Assert.True(begin.IsSuccess && confirm.IsSuccess && setup.IsSuccess && confirmSetup.IsSuccess && regen.IsSuccess && disable.IsSuccess && logoutAll.IsSuccess);

        var requests = handler.Requests;
        Assert.Equal(
            ["/api/auth/2fa/enroll/begin", "/api/auth/2fa/enroll/confirm", "/api/auth/2fa/setup", "/api/auth/2fa/confirm", "/api/auth/2fa/recovery-codes/regenerate", "/api/auth/2fa/disable", "/api/auth/logout-all"],
            requests.Select(r => r.PathAndQuery).ToArray());
        Assert.Equal("csrf-1", requests[0].Header("X-CSRF-TOKEN"));
        Assert.Equal("csrf-1", requests[1].Header("X-CSRF-TOKEN"));
        Assert.Null(requests[0].Header("Authorization"));
        Assert.Equal("Bearer at-2", requests[2].Header("Authorization"));
        Assert.Equal("Bearer at-2", requests[6].Header("Authorization"));
        Assert.Null(requests[6].Header("X-CSRF-TOKEN"));
        Assert.Contains("\"challengeToken\":\"ch-enr\"", requests[0].Body);
        Assert.Contains("\"challengeToken\":\"ch-enr\"", requests[1].Body);
        Assert.Contains("\"code\":\"654321\"", requests[3].Body);
    }

    [Fact]
    public async Task Me_Endpoints_Contract()
    {
        var (transport, _, handler) = Setup((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/me" => Ok("""{"userId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","userName":"ali","isAuthenticated":true,"roles":[],"claims":[]}"""),
                "/api/me/permissions" => Ok("""{"permissions":["Tasks.Read"]}"""),
                "/api/me/tasks" => Ok("""{"items":[],"offset":20,"pageSize":10,"totalCount":0}"""),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var me = new MeApiClient(transport, new TestSessionAccessor());

        await me.GetMeAsync(CancellationToken.None);
        await me.GetPermissionsAsync(CancellationToken.None);
        await me.GetMyTasksAsync(20, 10, "search me", "Todo", CancellationToken.None);

        var requests = handler.Requests;
        Assert.Equal("/api/me", requests[0].PathAndQuery);
        Assert.Equal("/api/me/permissions", requests[1].PathAndQuery);
        Assert.Equal("/api/me/tasks?offset=20&pageSize=10&search=search%20me&status=Todo", requests[2].PathAndQuery);
        Assert.All(requests, r => Assert.Equal("Bearer at-1", r.Header("Authorization")));
    }

    [Fact]
    public async Task Projects_Endpoints_Contract()
    {
        var (transport, _, handler) = Setup((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/projects" when request.Method.Method == "GET" => Ok("""{"items":[],"offset":0,"pageSize":20,"totalCount":0}"""),
                "/api/projects" when request.Method.Method == "POST" => Ok($$"""{"id":"{{Id}}"}"""),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" when request.Method.Method == "GET" => Ok(
                    $$"""{"id":"{{Id}}","name":"P","description":null,"createdAtUtc":"2026-01-01T00:00:00Z"}"""),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" => NoContent(),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var projects = new ProjectsApiClient(transport);

        await projects.ListAsync(0, 20, "p", CancellationToken.None);
        await projects.GetAsync(Id, CancellationToken.None);
        await projects.CreateAsync("P", "d", CancellationToken.None);
        await projects.UpdateAsync(Id, "P2", "d2", "\"p1\"", CancellationToken.None);
        await projects.DeleteAsync(Id, "\"p2\"", CancellationToken.None);

        var requests = handler.Requests;
        Assert.Equal("/api/projects?offset=0&pageSize=20&search=p", requests[0].PathAndQuery);
        Assert.Equal("GET", requests[1].Method);
        Assert.Equal("POST", requests[2].Method);
        Assert.Equal("PUT", requests[3].Method);
        Assert.Equal("DELETE", requests[4].Method);
        Assert.Equal("\"p1\"", requests[3].Header("If-Match"));
        Assert.Equal("\"p2\"", requests[4].Header("If-Match"));
        Assert.Contains("\"name\":\"P2\"", requests[3].Body);
    }

    [Fact]
    public async Task Members_Endpoints_Contract()
    {
        var (transport, _, handler) = Setup((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/members" when request.Method.Method == "GET" => Ok("""{"items":[],"offset":0,"pageSize":20,"totalCount":0}"""),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/members" when request.Method.Method == "POST" => Ok($$"""{"userId":"{{Id2}}"}"""),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/members/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/role" => NoContent(),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/members/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb" => NoContent(),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var members = new MembersApiClient(transport);

        await members.ListAsync(Id, 0, 20, true, CancellationToken.None);
        await members.AddAsync(Id, Id2, "Employee", "\"m0\"", CancellationToken.None);
        await members.ChangeRoleAsync(Id, Id2, "TeamLeader", "\"m1\"", CancellationToken.None);
        await members.DeactivateAsync(Id, Id2, "\"m2\"", CancellationToken.None);
        await members.AddAsync(Id, Id2, "Employee", "\"m3\"", CancellationToken.None);

        var requests = handler.Requests;
        Assert.Equal("/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/members?offset=0&pageSize=20&isActive=true", requests[0].PathAndQuery);
        Assert.Equal("POST", requests[1].Method);
        Assert.Equal("\"m0\"", requests[1].Header("If-Match"));
        Assert.Equal("PUT", requests[2].Method);
        Assert.Equal("\"m1\"", requests[2].Header("If-Match"));
        Assert.Equal("DELETE", requests[3].Method);
        Assert.Equal("\"m2\"", requests[3].Header("If-Match"));
        Assert.Equal("POST", requests[4].Method);
        Assert.Equal("\"m3\"", requests[4].Header("If-Match"));
    }

    [Fact]
    public async Task Tasks_Endpoints_Contract()
    {
        var (transport, _, handler) = Setup((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks" when request.Method.Method == "GET" => Ok("""{"items":[],"offset":0,"pageSize":20,"totalCount":0}"""),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks" when request.Method.Method == "POST" => Ok($$"""{"id":"{{Id2}}"}"""),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb" when request.Method.Method == "GET" => Ok(TaskJson()),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb" => NoContent(),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/status" => NoContent(),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/assignee" => NoContent(),
                "/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/reopen" => NoContent(),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var tasks = new TasksApiClient(transport);

        await tasks.ListByProjectAsync(Id, 0, 20, "s", "Done", CancellationToken.None);
        await tasks.GetAsync(Id, Id2, CancellationToken.None);
        await tasks.CreateAsync(Id, "T", "d", Id2, DateTimeOffset.Parse("2026-01-02T00:00:00Z"), CancellationToken.None);
        await tasks.UpdateAsync(Id, Id2, "T2", "d2", null, "\"t1\"", CancellationToken.None);
        await tasks.ChangeStatusAsync(Id, Id2, "InProgress", "\"t2\"", CancellationToken.None);
        await tasks.AssignAsync(Id, Id2, null, "\"t3\"", CancellationToken.None);
        await tasks.ReopenAsync(Id, Id2, "reason", "\"t4\"", CancellationToken.None);

        var requests = handler.Requests;
        Assert.Equal("/api/projects/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/tasks?offset=0&pageSize=20&search=s&status=Done", requests[0].PathAndQuery);
        Assert.Equal("POST", requests[2].Method);
        Assert.Contains("\"assigneeId\":\"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\"", requests[2].Body);
        Assert.DoesNotContain("createdBy", requests[2].Body);
        Assert.DoesNotContain("projectId", requests[2].Body);
        Assert.Equal("\"t1\"", requests[3].Header("If-Match"));
        Assert.Equal("\"t2\"", requests[4].Header("If-Match"));
        Assert.Equal("\"t3\"", requests[5].Header("If-Match"));
        Assert.Equal("\"t4\"", requests[6].Header("If-Match"));
        Assert.Equal("PUT", requests[4].Method);
        Assert.Equal("PUT", requests[5].Method);
        Assert.Equal("POST", requests[6].Method);
        Assert.Contains("\"status\":\"InProgress\"", requests[4].Body);
        Assert.Contains("\"assigneeId\":null", requests[5].Body);
        Assert.Contains("\"reason\":\"reason\"", requests[6].Body);
    }

    [Fact]
    public async Task Admin_Endpoints_Contract()
    {
        var (transport, _, handler) = Setup((request, _) =>
            request.RequestUri!.AbsolutePath switch
            {
                "/api/admin/roles" => Ok($$"""[{"id":"{{Id}}","name":"Admin","isPrivileged":true}]"""),
                "/api/admin/permissions" => Ok("""[{"code":"Tasks.Read","description":"d","isAdministrative":false}]"""),
                "/api/admin/roles/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/permissions" when request.Method.Method == "GET" => Ok(
                    $$"""{"roleId":"{{Id}}","roleName":"Admin","permissions":["Tasks.Read"]}"""),
                "/api/admin/roles/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/permissions/Tasks.Read" => NoContent(),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/roles" when request.Method.Method == "GET" => Ok($$"""{"userId":"{{Id}}","roles":[]}"""),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/permissions" when request.Method.Method == "GET" => Ok($$"""{"userId":"{{Id}}","permissions":[]}"""),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/roles/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb" => NoContent(),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/grants" when request.Method.Method == "GET" => Ok($$"""{"userId":"{{Id}}","grants":[]}"""),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/grants" when request.Method.Method == "POST" => Ok(
                    $$"""{"id":"{{Id2}}","userId":"{{Id}}","permissionCode":"Tasks.Read","grantedBy":"{{Id}}","reason":"r","grantedAtUtc":"2026-01-01T00:00:00Z","expiresAtUtc":"2026-01-02T00:00:00Z"}"""),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/grants/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb" => NoContent(),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/deactivate" => NoContent(),
                "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/reactivate" => NoContent(),
                _ => throw new InvalidOperationException("unexpected " + request.RequestUri),
            });
        var admin = new AdminApiClient(transport);

        await admin.ListRolesAsync(CancellationToken.None);
        await admin.ListPermissionsAsync(CancellationToken.None);
        await admin.GetRolePermissionsAsync(Id, CancellationToken.None);
        await admin.AddRolePermissionAsync(Id, "Tasks.Read", CancellationToken.None);
        await admin.RemoveRolePermissionAsync(Id, "Tasks.Read", CancellationToken.None);
        await admin.GetUserRolesAsync(Id, CancellationToken.None);
        await admin.GetUserPermissionsAsync(Id, CancellationToken.None);
        await admin.AssignRoleAsync(Id, Id2, CancellationToken.None);
        await admin.RemoveRoleAsync(Id, Id2, CancellationToken.None);
        await admin.ListGrantsAsync(Id, CancellationToken.None);
        await admin.CreateGrantAsync(Id, "Tasks.Read", "r", DateTimeOffset.Parse("2026-01-02T00:00:00Z"), CancellationToken.None);
        await admin.RevokeGrantAsync(Id, Id2, CancellationToken.None);
        await admin.DeactivateUserAsync(Id, CancellationToken.None);
        await admin.ReactivateUserAsync(Id, CancellationToken.None);

        var requests = handler.Requests;
        Assert.Equal(14, requests.Count);
        Assert.Equal(("GET", "/api/admin/roles"), (requests[0].Method, requests[0].PathAndQuery));
        Assert.Equal(("PUT", "/api/admin/roles/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/permissions/Tasks.Read"), (requests[3].Method, requests[3].PathAndQuery));
        Assert.Equal(("DELETE", "/api/admin/roles/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/permissions/Tasks.Read"), (requests[4].Method, requests[4].PathAndQuery));
        Assert.Equal(("PUT", "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/roles/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), (requests[7].Method, requests[7].PathAndQuery));
        Assert.Equal(("DELETE", "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/roles/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), (requests[8].Method, requests[8].PathAndQuery));
        Assert.Equal(("POST", "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/grants"), (requests[10].Method, requests[10].PathAndQuery));
        Assert.Contains("\"permissionCode\":\"Tasks.Read\"", requests[10].Body);
        Assert.Contains("\"reason\":\"r\"", requests[10].Body);
        Assert.Equal(("DELETE", "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/grants/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), (requests[11].Method, requests[11].PathAndQuery));
        Assert.Equal(("POST", "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/deactivate"), (requests[12].Method, requests[12].PathAndQuery));
        Assert.Equal(("POST", "/api/admin/users/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/reactivate"), (requests[13].Method, requests[13].PathAndQuery));
        Assert.All(requests, r => Assert.Equal("Bearer at-1", r.Header("Authorization")));
    }

    private static string TaskJson() =>
        $$"""
        {"id":"{{Id2}}","projectId":"{{Id}}","title":"T","description":null,"status":"Todo","assigneeId":null,"createdBy":"{{Id}}","dueAtUtc":null,"createdAtUtc":"2026-01-01T00:00:00Z","updatedAtUtc":"2026-01-01T00:00:00Z","reopenedAtUtc":null,"lastReopenReason":null,"etag":"\"t1\""}
        """;
}
