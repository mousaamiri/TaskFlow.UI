using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Services.TaskFlowApi;

public sealed class AdminApiClient(ApiTransport transport)
{
    public Task<ApiResult<IReadOnlyList<RoleResponse>>> ListRolesAsync(CancellationToken cancellationToken) =>
        transport.SendAsync<IReadOnlyList<RoleResponse>>(
            HttpMethod.Get,
            "/api/admin/roles",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<IReadOnlyList<PermissionResponse>>> ListPermissionsAsync(CancellationToken cancellationToken) =>
        transport.SendAsync<IReadOnlyList<PermissionResponse>>(
            HttpMethod.Get,
            "/api/admin/permissions",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<RolePermissionsResponse>> GetRolePermissionsAsync(
        Guid roleId, CancellationToken cancellationToken) =>
        transport.SendAsync<RolePermissionsResponse>(
            HttpMethod.Get,
            $"/api/admin/roles/{roleId}/permissions",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> AddRolePermissionAsync(
        Guid roleId, string code, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Put,
            $"/api/admin/roles/{roleId}/permissions/{Uri.EscapeDataString(code)}",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> RemoveRolePermissionAsync(
        Guid roleId, string code, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Delete,
            $"/api/admin/roles/{roleId}/permissions/{Uri.EscapeDataString(code)}",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<UserRolesResponse>> GetUserRolesAsync(
        Guid userId, CancellationToken cancellationToken) =>
        transport.SendAsync<UserRolesResponse>(
            HttpMethod.Get,
            $"/api/admin/users/{userId}/roles",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<UserPermissionsResponse>> GetUserPermissionsAsync(
        Guid userId, CancellationToken cancellationToken) =>
        transport.SendAsync<UserPermissionsResponse>(
            HttpMethod.Get,
            $"/api/admin/users/{userId}/permissions",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> AssignRoleAsync(Guid userId, Guid roleId, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Put,
            $"/api/admin/users/{userId}/roles/{roleId}",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> RemoveRoleAsync(Guid userId, Guid roleId, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Delete,
            $"/api/admin/users/{userId}/roles/{roleId}",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<UserGrantsResponse>> ListGrantsAsync(
        Guid userId, CancellationToken cancellationToken) =>
        transport.SendAsync<UserGrantsResponse>(
            HttpMethod.Get,
            $"/api/admin/users/{userId}/grants",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<GrantResponse>> CreateGrantAsync(
        Guid userId,
        string? permissionCode,
        string? reason,
        DateTimeOffset? expiresAtUtc,
        CancellationToken cancellationToken) =>
        transport.SendAsync<GrantResponse>(
            HttpMethod.Post,
            $"/api/admin/users/{userId}/grants",
            new CreateGrantRequest(permissionCode, reason, expiresAtUtc),
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> RevokeGrantAsync(
        Guid userId, Guid grantId, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Delete,
            $"/api/admin/users/{userId}/grants/{grantId}",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> DeactivateUserAsync(Guid userId, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            $"/api/admin/users/{userId}/deactivate",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ReactivateUserAsync(Guid userId, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            $"/api/admin/users/{userId}/reactivate",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);
}
