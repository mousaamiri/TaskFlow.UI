using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Services.TaskFlowApi;

public sealed class TasksApiClient(ApiTransport transport)
{
    public Task<ApiResult<PagedResult<TaskResponse>>> ListByProjectAsync(
        Guid projectId,
        int offset,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken) =>
        transport.SendAsync<PagedResult<TaskResponse>>(
            HttpMethod.Get,
            ApiQuery.Build(
                $"/api/projects/{projectId}/tasks",
                ("offset", offset.ToString()),
                ("pageSize", pageSize.ToString()),
                ("search", search),
                ("status", status)),
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<TaskResponse>> GetAsync(
        Guid projectId, Guid taskId, CancellationToken cancellationToken) =>
        transport.SendAsync<TaskResponse>(
            HttpMethod.Get,
            $"/api/projects/{projectId}/tasks/{taskId}",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<CreatedTaskResponse>> CreateAsync(
        Guid projectId,
        string? title,
        string? description,
        Guid? assigneeId,
        DateTimeOffset? dueAtUtc,
        CancellationToken cancellationToken) =>
        transport.SendAsync<CreatedTaskResponse>(
            HttpMethod.Post,
            $"/api/projects/{projectId}/tasks",
            new CreateTaskRequest(title, description, assigneeId, dueAtUtc),
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> UpdateAsync(
        Guid projectId,
        Guid taskId,
        string? title,
        string? description,
        DateTimeOffset? dueAtUtc,
        string etag,
        CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Put,
            $"/api/projects/{projectId}/tasks/{taskId}",
            new UpdateTaskRequest(title, description, dueAtUtc),
            authenticated: true,
            ifMatch: etag,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ChangeStatusAsync(
        Guid projectId, Guid taskId, string status, string etag, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Put,
            $"/api/projects/{projectId}/tasks/{taskId}/status",
            new ChangeTaskStatusRequest(status),
            authenticated: true,
            ifMatch: etag,
            cancellationToken: cancellationToken);

    public Task<ApiResult> AssignAsync(
        Guid projectId, Guid taskId, Guid? assigneeId, string etag, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Put,
            $"/api/projects/{projectId}/tasks/{taskId}/assignee",
            new AssignTaskRequest(assigneeId),
            authenticated: true,
            ifMatch: etag,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ReopenAsync(
        Guid projectId, Guid taskId, string reason, string etag, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            $"/api/projects/{projectId}/tasks/{taskId}/reopen",
            new ReopenTaskRequest(reason),
            authenticated: true,
            ifMatch: etag,
            cancellationToken: cancellationToken);
}
