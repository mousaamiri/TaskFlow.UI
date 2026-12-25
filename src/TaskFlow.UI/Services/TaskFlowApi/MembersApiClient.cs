using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Services.TaskFlowApi;

public sealed class MembersApiClient(ApiTransport transport)
{
    public Task<ApiResult<PagedResult<ProjectMemberResponse>>> ListAsync(
        Guid projectId,
        int offset,
        int pageSize,
        bool? isActive,
        CancellationToken cancellationToken) =>
        transport.SendAsync<PagedResult<ProjectMemberResponse>>(
            HttpMethod.Get,
            ApiQuery.Build(
                $"/api/projects/{projectId}/members",
                ("offset", offset.ToString()),
                ("pageSize", pageSize.ToString()),
                ("isActive", isActive?.ToString().ToLowerInvariant())),
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<CreatedProjectMemberResponse>> AddAsync(
        Guid projectId,
        Guid userId,
        string? responsibility,
        string projectEtag,
        CancellationToken cancellationToken) =>
        transport.SendAsync<CreatedProjectMemberResponse>(
            HttpMethod.Post,
            $"/api/projects/{projectId}/members",
            new AddProjectMemberRequest(userId, responsibility),
            authenticated: true,
            ifMatch: projectEtag,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ChangeRoleAsync(
        Guid projectId,
        Guid userId,
        string? responsibility,
        string memberEtag,
        CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Put,
            $"/api/projects/{projectId}/members/{userId}/role",
            new ChangeProjectMemberRoleRequest(responsibility),
            authenticated: true,
            ifMatch: memberEtag,
            cancellationToken: cancellationToken);

    public Task<ApiResult> DeactivateAsync(
        Guid projectId, Guid userId, string memberEtag, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Delete,
            $"/api/projects/{projectId}/members/{userId}",
            body: null,
            authenticated: true,
            ifMatch: memberEtag,
            cancellationToken: cancellationToken);
}
