using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Services.TaskFlowApi;

public sealed class MeApiClient(ApiTransport transport, ISessionAccessor sessionAccessor)
{
    public async Task<ApiResult<MeResponse>> GetMeAsync(CancellationToken cancellationToken) =>
        await transport.SendAsync<MeResponse>(
            HttpMethod.Get,
            "/api/me",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public async Task<ApiResult<MePermissionsResponse>> GetPermissionsAsync(CancellationToken cancellationToken) =>
        await transport.SendAsync<MePermissionsResponse>(
            HttpMethod.Get,
            "/api/me/permissions",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public async Task<ApiResult<PagedResult<TaskResponse>>> GetMyTasksAsync(
        int offset, int pageSize, string? search, string? status, CancellationToken cancellationToken) =>
        await transport.SendAsync<PagedResult<TaskResponse>>(
            HttpMethod.Get,
            ApiQuery.Build(
                "/api/me/tasks",
                ("offset", offset.ToString()),
                ("pageSize", pageSize.ToString()),
                ("search", search),
                ("status", status)),
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public async Task<bool> RefreshProfileAsync(CancellationToken cancellationToken)
    {
        var session = sessionAccessor.Current;
        if (session is null || string.IsNullOrEmpty(session.AccessToken))
        {
            return false;
        }

        var me = await GetMeAsync(cancellationToken);
        if (!me.IsSuccess || me.Value is null)
        {
            return false;
        }

        var permissions = await GetPermissionsAsync(cancellationToken);
        var codes = permissions.IsSuccess && permissions.Value is not null
            ? permissions.Value.Permissions
            : [];

        session.SetProfile(me.Value, codes, DateTimeOffset.UtcNow);
        return true;
    }
}
