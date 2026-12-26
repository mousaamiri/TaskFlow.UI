using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Services.TaskFlowApi;

public sealed class ProjectsApiClient(ApiTransport transport)
{
    public Task<ApiResult<PagedResult<ProjectResponse>>> ListAsync(
        int offset, int pageSize, string? search, CancellationToken cancellationToken) =>
        transport.SendAsync<PagedResult<ProjectResponse>>(
            HttpMethod.Get,
            ApiQuery.Build(
                "/api/projects",
                ("offset", offset.ToString()),
                ("pageSize", pageSize.ToString()),
                ("search", search)),
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<ProjectResponse>> GetAsync(Guid projectId, CancellationToken cancellationToken) =>
        transport.SendAsync<ProjectResponse>(
            HttpMethod.Get,
            $"/api/projects/{projectId}",
            authenticated: true,
            allowRefreshRetry: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult<CreatedProjectResponse>> CreateAsync(
        string? name, string? description, CancellationToken cancellationToken) =>
        transport.SendAsync<CreatedProjectResponse>(
            HttpMethod.Post,
            "/api/projects",
            new CreateProjectRequest(name, description),
            authenticated: true,
            cancellationToken: cancellationToken);

    public Task<ApiResult> UpdateAsync(
        Guid projectId, string? name, string? description, string etag, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Put,
            $"/api/projects/{projectId}",
            new UpdateProjectRequest(name, description),
            authenticated: true,
            ifMatch: etag,
            cancellationToken: cancellationToken);

    public Task<ApiResult> DeleteAsync(Guid projectId, string etag, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Delete,
            $"/api/projects/{projectId}",
            body: null,
            authenticated: true,
            ifMatch: etag,
            cancellationToken: cancellationToken);
}
