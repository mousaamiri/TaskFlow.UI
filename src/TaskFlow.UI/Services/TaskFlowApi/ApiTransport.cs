using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Services.TaskFlowApi;

/// <summary>
/// Single place that talks to the TaskFlow API: builds per-request headers from the BFF session, keeps
/// API cookies in that session only, rotates refresh tokens single-flight and normalizes problems.
/// </summary>
public sealed class ApiTransport
{
    public const string HttpClientName = "TaskFlowApi";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly IHttpClientFactory _factory;
    private readonly TaskFlowApiOptions _options;
    private readonly ISessionAccessor _sessionAccessor;
    private readonly ILogger<ApiTransport> _logger;

    public ApiTransport(
        IHttpClientFactory factory,
        IOptions<TaskFlowApiOptions> options,
        ISessionAccessor sessionAccessor,
        ILogger<ApiTransport> logger)
    {
        _factory = factory;
        _options = options.Value;
        _sessionAccessor = sessionAccessor;
        _logger = logger;
    }

    public Task<ApiResult<T>> SendAsync<T>(
        HttpMethod method,
        string path,
        object? body = null,
        bool authenticated = true,
        bool csrf = false,
        bool sendRefreshCookie = false,
        string? ifMatch = null,
        bool allowRefreshRetry = false,
        CancellationToken cancellationToken = default) =>
        SendAsync<T>(
            method,
            path,
            body,
            authenticated,
            csrf,
            sendRefreshCookie,
            ifMatch,
            allowRefreshRetry,
            _sessionAccessor.Ensure(),
            cancellationToken);

    public async Task<ApiResult<T>> SendAsync<T>(
        HttpMethod method,
        string path,
        object? body,
        bool authenticated,
        bool csrf,
        bool sendRefreshCookie,
        string? ifMatch,
        bool allowRefreshRetry,
        BffSession session,
        CancellationToken cancellationToken)
    {
        if (authenticated && !await EnsureAccessTokenAsync(session, cancellationToken))
        {
            return ApiResult<T>.Fail(ApiProblem.SessionExpired());
        }

        if (csrf && string.IsNullOrEmpty(session.CsrfToken))
        {
            await FetchCsrfAsync(session, cancellationToken);
        }

        var response = await SendRawAsync(
            session, method, path, body, authenticated, csrf, sendRefreshCookie, ifMatch, cancellationToken);

        if (response.StatusCode == 401 && authenticated)
        {
            var refreshed = await TryRefreshAsync(session, cancellationToken, force: true);
            if (refreshed && allowRefreshRetry)
            {
                response = await SendRawAsync(
                    session, method, path, body, authenticated, csrf, sendRefreshCookie, ifMatch, cancellationToken);
            }
            else if (refreshed)
            {
                return ApiResult<T>.Fail(new ApiProblem(
                    401,
                    "session.refreshed",
                    "The session token was refreshed; retry the operation.",
                    null,
                    new Dictionary<string, string[]>(),
                    null));
            }
            else
            {
                session.MarkRevoked();
                return ApiResult<T>.Fail(ApiProblem.SessionExpired());
            }
        }

        if (response.StatusCode == 401 && !authenticated)
        {
            return ApiResult<T>.Fail(ParseProblem(response));
        }

        return ToResult<T>(response);
    }

    public async Task<ApiResult> SendNoContentAsync(
        HttpMethod method,
        string path,
        object? body = null,
        bool authenticated = true,
        bool csrf = false,
        bool sendRefreshCookie = false,
        string? ifMatch = null,
        bool allowRefreshRetry = false,
        CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<JsonElement>(
            method,
            path,
            body,
            authenticated,
            csrf,
            sendRefreshCookie,
            ifMatch,
            allowRefreshRetry,
            cancellationToken);

        return result.IsSuccess ? ApiResult.Ok(result.ETag) : ApiResult.Fail(result.Problem!);
    }

    public async Task<bool> EnsureAccessTokenAsync(BffSession session, CancellationToken cancellationToken)
    {
        if (session.AccessToken is { Length: > 0 }
            && session.AccessExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(_options.RefreshLeewaySeconds))
        {
            return true;
        }

        if (session.RefreshToken is { Length: > 0 })
        {
            return await TryRefreshAsync(session, cancellationToken, force: true);
        }

        return false;
    }

    public async Task<bool> FetchCsrfAsync(BffSession session, CancellationToken cancellationToken)
    {
        var response = await SendRawAsync(
            session,
            HttpMethod.Get,
            "/api/auth/csrf",
            body: null,
            authenticated: false,
            csrf: false,
            sendRefreshCookie: false,
            ifMatch: null,
            cancellationToken);

        if (response.StatusCode != 200)
        {
            return false;
        }

        try
        {
            var dto = JsonSerializer.Deserialize<CsrfTokenResponse>(response.Body, JsonOptions);
            if (string.IsNullOrEmpty(dto?.CsrfToken))
            {
                return false;
            }

            session.SetCsrf(dto.CsrfToken);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public async Task<bool> TryRefreshAsync(BffSession session, CancellationToken cancellationToken, bool force)
    {
        var observedToken = session.AccessToken;
        await session.RefreshLock.WaitAsync(cancellationToken);
        try
        {
            var tokenIsFresh = session.AccessToken is { Length: > 0 }
                && session.AccessExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(_options.RefreshLeewaySeconds);
            var rotatedByAnotherCaller = !string.Equals(session.AccessToken, observedToken, StringComparison.Ordinal);

            if (tokenIsFresh && (!force || rotatedByAnotherCaller))
            {
                return true;
            }

            if (string.IsNullOrEmpty(session.RefreshToken))
            {
                return false;
            }

            if (string.IsNullOrEmpty(session.CsrfToken) && !await FetchCsrfAsync(session, cancellationToken))
            {
                return false;
            }

            var response = await SendRawAsync(
                session,
                HttpMethod.Post,
                "/api/auth/refresh",
                body: null,
                authenticated: false,
                csrf: true,
                sendRefreshCookie: true,
                ifMatch: null,
                cancellationToken);

            if (response.StatusCode == 200)
            {
                try
                {
                    var login = JsonSerializer.Deserialize<LoginResponse>(response.Body, JsonOptions);
                    if (string.IsNullOrEmpty(login?.AccessToken))
                    {
                        return false;
                    }

                    session.SetTokens(login.AccessToken, login.ExpiresAtUtc);
                    session.InvalidateProfile();
                    return true;
                }
                catch (JsonException)
                {
                    return false;
                }
            }

            if (response.StatusCode is 400 or 401)
            {
                session.MarkRevoked();
            }

            return false;
        }
        finally
        {
            session.RefreshLock.Release();
        }
    }

    /// <summary>Anonymous, session-less probe used by the readiness endpoint.</summary>
    public async Task<int> ProbeAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var client = _factory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return (int)response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return 0;
        }
    }

    private async Task<RawResponse> SendRawAsync(
        BffSession session,
        HttpMethod method,
        string path,
        object? body,
        bool authenticated,
        bool csrf,
        bool sendRefreshCookie,
        string? ifMatch,
        CancellationToken cancellationToken)
    {
        var client = _factory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        request.Headers.Accept.ParseAdd("application/json");

        if (authenticated && session.AccessToken is { Length: > 0 } accessToken)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        var cookieHeader = session.BuildCookieHeader(path);
        if (sendRefreshCookie && session.RefreshToken is { Length: > 0 } refreshToken)
        {
            var pair = $"{_options.RefreshCookieName}={refreshToken}";
            cookieHeader = cookieHeader.Length == 0 ? pair : $"{cookieHeader}; {pair}";
        }

        if (cookieHeader.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        if (csrf && session.CsrfToken is { Length: > 0 } csrfToken)
        {
            request.Headers.TryAddWithoutValidation(_options.CsrfHeaderName, csrfToken);
        }

        if (!string.IsNullOrEmpty(ifMatch))
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var bodyText = response.StatusCode == HttpStatusCode.NoContent
                ? string.Empty
                : await response.Content.ReadAsStringAsync(cancellationToken);

            ApplySetCookies(session, response);

            TimeSpan? retryAfter = null;
            if (response.Headers.RetryAfter?.Delta is { } delta)
            {
                retryAfter = delta;
            }
            else if (response.Headers.RetryAfter?.Date is { } date)
            {
                retryAfter = date - DateTimeOffset.UtcNow;
            }

            return new RawResponse((int)response.StatusCode, bodyText, response.Headers.ETag?.ToString(), retryAfter);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("TaskFlow API request timed out for {Method} {Path}", method.Method, path);
            return new RawResponse(0, string.Empty, null, null);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "TaskFlow API request failed for {Method} {Path}", method.Method, path);
            return new RawResponse(0, string.Empty, null, null);
        }
    }

    private void ApplySetCookies(BffSession session, HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return;
        }

        foreach (var raw in values)
        {
            var parsed = SetCookieParser.Parse(raw);
            if (parsed is null)
            {
                continue;
            }

            if (string.Equals(parsed.Name, _options.RefreshCookieName, StringComparison.Ordinal))
            {
                if (parsed.IsExpired)
                {
                    session.ClearRefreshToken();
                }
                else
                {
                    session.SetRefreshToken(
                        parsed.Value,
                        parsed.ExpiresAtUtc ?? DateTimeOffset.UtcNow.AddDays(14));
                }

                continue;
            }

            if (string.Equals(parsed.Name, _options.CsrfCookieName, StringComparison.Ordinal))
            {
                if (parsed.IsExpired)
                {
                    session.RemoveCookie(parsed.Name);
                    session.SetCsrf(null);
                }
                else
                {
                    session.SetCookie(parsed.Name, parsed.Value, parsed.ExpiresAtUtc, parsed.Path ?? "/");
                }

                continue;
            }

            if (parsed.IsExpired)
            {
                session.RemoveCookie(parsed.Name);
            }
            else
            {
                session.SetCookie(parsed.Name, parsed.Value, parsed.ExpiresAtUtc, parsed.Path ?? "/");
            }
        }
    }

    private static ApiResult<T> ToResult<T>(RawResponse response)
    {
        if (response.StatusCode is >= 200 and < 300)
        {
            if (response.StatusCode == 204 || string.IsNullOrWhiteSpace(response.Body))
            {
                return ApiResult<T>.Ok(default!, response.ETag);
            }

            try
            {
                var value = JsonSerializer.Deserialize<T>(response.Body, JsonOptions);
                return ApiResult<T>.Ok(value!, response.ETag);
            }
            catch (JsonException)
            {
                return ApiResult<T>.Fail(new ApiProblem(
                    response.StatusCode,
                    "response.invalid",
                    null,
                    null,
                    new Dictionary<string, string[]>(),
                    null));
            }
        }

        return ApiResult<T>.Fail(ParseProblem(response));
    }

    private static ApiProblem ParseProblem(RawResponse response)
    {
        if (response.StatusCode == 0)
        {
            return ApiProblem.Transport();
        }

        ProblemDto? dto = null;
        if (!string.IsNullOrWhiteSpace(response.Body))
        {
            try
            {
                dto = JsonSerializer.Deserialize<ProblemDto>(response.Body, JsonOptions);
            }
            catch (JsonException)
            {
                dto = null;
            }
        }

        var errors = dto?.Errors is null
            ? new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            : dto.Errors.ToDictionary(
                pair => pair.Key,
                pair => pair.Value ?? [],
                StringComparer.OrdinalIgnoreCase);

        return new ApiProblem(
            response.StatusCode,
            dto?.Code,
            dto?.Detail,
            dto?.TraceId,
            errors,
            response.RetryAfter);
    }

    private sealed record RawResponse(int StatusCode, string Body, string? ETag, TimeSpan? RetryAfter);

    private sealed record ProblemDto(
        int? Status,
        string? Title,
        string? Detail,
        string? Code,
        string? TraceId,
        Dictionary<string, string[]>? Errors);
}

internal sealed record ParsedSetCookie(
    string Name,
    string Value,
    string? Path,
    DateTimeOffset? ExpiresAtUtc,
    bool IsExpired);

internal static class SetCookieParser
{
    public static ParsedSetCookie? Parse(string header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        var parts = header.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        var first = parts[0];
        var equals = first.IndexOf('=');
        if (equals <= 0)
        {
            return null;
        }

        var name = first[..equals].Trim();
        var value = first[(equals + 1)..].Trim();
        string? path = null;
        DateTimeOffset? expires = null;
        TimeSpan? maxAge = null;
        var expiredByMaxAge = false;

        for (var index = 1; index < parts.Length; index++)
        {
            var attribute = parts[index];
            var separator = attribute.IndexOf('=');
            var key = separator < 0 ? attribute : attribute[..separator].Trim();
            var attributeValue = separator < 0 ? string.Empty : attribute[(separator + 1)..].Trim();

            if (key.Equals("Path", StringComparison.OrdinalIgnoreCase))
            {
                path = attributeValue;
            }
            else if (key.Equals("Expires", StringComparison.OrdinalIgnoreCase)
                && DateTimeOffset.TryParse(attributeValue, out var parsedExpires))
            {
                expires = parsedExpires;
            }
            else if (key.Equals("Max-Age", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(attributeValue, out var seconds))
            {
                maxAge = TimeSpan.FromSeconds(seconds);
                expiredByMaxAge = seconds <= 0;
            }
        }

        if (maxAge is { } age)
        {
            expires = DateTimeOffset.UtcNow.Add(age);
        }

        var isExpired = string.IsNullOrEmpty(value)
            || expiredByMaxAge
            || (expires is { } expiry && expiry <= DateTimeOffset.UtcNow);

        return new ParsedSetCookie(name, value, path, expires, isExpired);
    }
}
