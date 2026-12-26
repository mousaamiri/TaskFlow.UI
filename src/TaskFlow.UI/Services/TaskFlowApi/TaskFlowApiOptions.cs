namespace TaskFlow.UI.Services.TaskFlowApi;

/// <summary>Validated settings for the TaskFlow API connection and the BFF session cookie.</summary>
public sealed class TaskFlowApiOptions
{
    public const string SectionName = "TaskFlowApi";

    public string BaseUrl { get; set; } = "https://localhost:7001";

    public int TimeoutSeconds { get; set; } = 20;

    public int RefreshLeewaySeconds { get; set; } = 30;

    public string SessionCookieName { get; set; } = "tf_session";

    public int SessionIdleMinutes { get; set; } = 480;

    public string RefreshCookieName { get; set; } = "__Secure-tf_refresh";

    public string CsrfCookieName { get; set; } = "__Secure-tf_csrf";

    public string CsrfHeaderName { get; set; } = "X-CSRF-TOKEN";

    public string TimeZoneId { get; set; } = "Asia/Tehran";

    public int ProfileCacheSeconds { get; set; } = 15;

    public string ApiHealthProbePath { get; set; } = "/openapi/v1.json";
}
