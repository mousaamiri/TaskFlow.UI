namespace TaskFlow.UI.Services.TaskFlowApi;

public class ApiResult
{
    public bool IsSuccess { get; init; }

    public ApiProblem? Problem { get; init; }

    public string? ETag { get; init; }

    public static ApiResult Ok(string? etag = null) => new() { IsSuccess = true, ETag = etag };

    public static ApiResult Fail(ApiProblem problem) => new() { IsSuccess = false, Problem = problem };
}

public sealed class ApiResult<T> : ApiResult
{
    public T? Value { get; init; }

    public static ApiResult<T> Ok(T value, string? etag = null) =>
        new() { IsSuccess = true, Value = value, ETag = etag };

    public static new ApiResult<T> Fail(ApiProblem problem) =>
        new() { IsSuccess = false, Problem = problem };
}
