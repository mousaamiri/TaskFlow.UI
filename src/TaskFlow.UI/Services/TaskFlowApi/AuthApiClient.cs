using System.Text.Json;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.Services.TaskFlowApi;

public enum LoginOutcomeKind
{
    Authenticated = 1,
    RequiresTwoFactor = 2,
    RequiresEnrollment = 3,
    Failed = 4,
}

public sealed record LoginOutcome(LoginOutcomeKind Kind, ApiProblem? Problem = null)
{
    public static LoginOutcome Authenticated() => new(LoginOutcomeKind.Authenticated);
    public static LoginOutcome TwoFactor() => new(LoginOutcomeKind.RequiresTwoFactor);
    public static LoginOutcome Enrollment() => new(LoginOutcomeKind.RequiresEnrollment);
    public static LoginOutcome Failed(ApiProblem problem) => new(LoginOutcomeKind.Failed, problem);
}

public sealed class AuthApiClient(ApiTransport transport, ISessionAccessor sessionAccessor)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    public Task<ApiResult> RegisterAsync(
        string email, string displayName, string? department, string password, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            "/api/auth/register",
            new RegisterRequest(email, displayName, department, password),
            authenticated: false,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ConfirmEmailAsync(string email, string token, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            "/api/auth/confirm-email",
            new ConfirmEmailRequest(email, token),
            authenticated: false,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ResendConfirmationAsync(string email, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            "/api/auth/resend-confirmation",
            new ResendConfirmationRequest(email),
            authenticated: false,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ForgotPasswordAsync(string email, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            "/api/auth/forgot-password",
            new ForgotPasswordRequest(email),
            authenticated: false,
            cancellationToken: cancellationToken);

    public Task<ApiResult> ResetPasswordAsync(
        string email, string token, string newPassword, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            "/api/auth/reset-password",
            new ResetPasswordRequest(email, token, newPassword),
            authenticated: false,
            cancellationToken: cancellationToken);

    public async Task<LoginOutcome> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var session = sessionAccessor.Ensure();
        session.ClearPendingChallenge();
        session.SetPendingEnrollment(null);

        if (string.IsNullOrEmpty(session.CsrfToken))
        {
            await transport.FetchCsrfAsync(session, cancellationToken);
        }

        var result = await transport.SendAsync<LoginOutcomeDto>(
            HttpMethod.Post,
            "/api/auth/login",
            new { email, password },
            authenticated: false,
            csrf: true,
            cancellationToken: cancellationToken);

        if (!result.IsSuccess)
        {
            return LoginOutcome.Failed(result.Problem!);
        }

        return Interpret(result.Value, session);
    }

    public async Task<LoginOutcome> CompleteTwoFactorAsync(string code, CancellationToken cancellationToken)
    {
        var session = sessionAccessor.Current;
        var pending = session?.PendingChallenge;
        if (session is null || pending is null || pending.Kind != PendingChallengeKind.TwoFactor)
        {
            return LoginOutcome.Failed(new ApiProblem(
                400, "challenge.missing", "No pending two-factor challenge.", null,
                new Dictionary<string, string[]>(), null));
        }

        if (pending.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            session.ClearPendingChallenge();
            return LoginOutcome.Failed(new ApiProblem(
                400, "challenge.expired", "The two-factor challenge has expired.", null,
                new Dictionary<string, string[]>(), null));
        }

        var result = await transport.SendAsync<LoginOutcomeDto>(
            HttpMethod.Post,
            "/api/auth/login/2fa",
            new TwoFactorChallengeRequest(pending.ChallengeToken, code),
            authenticated: false,
            csrf: true,
            cancellationToken: cancellationToken);

        if (!result.IsSuccess)
        {
            return LoginOutcome.Failed(result.Problem!);
        }

        session.ClearPendingChallenge();
        if (string.IsNullOrEmpty(result.Value?.AccessToken))
        {
            return LoginOutcome.Failed(new ApiProblem(
                500, "response.invalid", "Unexpected two-factor response.", null,
                new Dictionary<string, string[]>(), null));
        }

        session.SetTokens(result.Value.AccessToken, result.Value.ExpiresAtUtc ?? DateTimeOffset.UtcNow.AddMinutes(10));
        return LoginOutcome.Authenticated();
    }

    public async Task<ApiResult<TwoFactorSetupResponse>> BeginEnrollmentAsync(
        string? recoveryAuthorization, CancellationToken cancellationToken)
    {
        var session = sessionAccessor.Current;
        var pending = session?.PendingChallenge;
        if (session is null || pending is null || pending.Kind != PendingChallengeKind.Enrollment)
        {
            return ApiResult<TwoFactorSetupResponse>.Fail(new ApiProblem(
                400, "challenge.missing", "No pending enrollment challenge.", null,
                new Dictionary<string, string[]>(), null));
        }

        var result = await transport.SendAsync<TwoFactorSetupResponse>(
            HttpMethod.Post,
            "/api/auth/2fa/enroll/begin",
            new BeginTwoFactorEnrollmentRequest(pending.ChallengeToken, recoveryAuthorization),
            authenticated: false,
            csrf: true,
            cancellationToken: cancellationToken);

        if (result.IsSuccess && result.Value is not null)
        {
            session.SetPendingEnrollment(new TwoFactorSetupState(result.Value.SharedKey, result.Value.AuthenticatorUri));
        }

        return result;
    }

    public async Task<ApiResult<IReadOnlyList<string>>> ConfirmEnrollmentAsync(
        string code, CancellationToken cancellationToken)
    {
        var session = sessionAccessor.Current;
        var pending = session?.PendingChallenge;
        if (session is null || pending is null || pending.Kind != PendingChallengeKind.Enrollment)
        {
            return ApiResult<IReadOnlyList<string>>.Fail(new ApiProblem(
                400, "challenge.missing", "No pending enrollment challenge.", null,
                new Dictionary<string, string[]>(), null));
        }

        var result = await transport.SendAsync<TwoFactorEnrollmentResponse>(
            HttpMethod.Post,
            "/api/auth/2fa/enroll/confirm",
            new TwoFactorChallengeRequest(pending.ChallengeToken, code),
            authenticated: false,
            csrf: true,
            cancellationToken: cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            return ApiResult<IReadOnlyList<string>>.Fail(result.Problem!);
        }

        session.SetTokens(result.Value.AccessToken, result.Value.ExpiresAtUtc);
        session.ClearPendingChallenge();
        session.SetPendingEnrollment(null);
        session.SetPendingRecoveryCodes(result.Value.RecoveryCodes);
        return ApiResult<IReadOnlyList<string>>.Ok(result.Value.RecoveryCodes);
    }

    public async Task<ApiResult<TwoFactorSetupResponse>> BeginSetupAsync(
        string password, CancellationToken cancellationToken)
    {
        var result = await transport.SendAsync<TwoFactorSetupResponse>(
            HttpMethod.Post,
            "/api/auth/2fa/setup",
            new BeginTwoFactorSetupRequest(password),
            authenticated: true,
            cancellationToken: cancellationToken);

        if (result.IsSuccess && result.Value is not null)
        {
            sessionAccessor.Current?.SetPendingSetup(
                new TwoFactorSetupState(result.Value.SharedKey, result.Value.AuthenticatorUri));
        }

        return result;
    }

    public async Task<ApiResult<IReadOnlyList<string>>> ConfirmSetupAsync(
        string password, string code, CancellationToken cancellationToken)
    {
        var result = await transport.SendAsync<RecoveryCodesResponse>(
            HttpMethod.Post,
            "/api/auth/2fa/confirm",
            new ConfirmTwoFactorSetupRequest(password, code),
            authenticated: true,
            cancellationToken: cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            return ApiResult<IReadOnlyList<string>>.Fail(result.Problem!);
        }

        sessionAccessor.Current?.SetPendingSetup(null);
        sessionAccessor.Current?.SetPendingRecoveryCodes(result.Value.RecoveryCodes);
        return ApiResult<IReadOnlyList<string>>.Ok(result.Value.RecoveryCodes);
    }

    public async Task<ApiResult<IReadOnlyList<string>>> RegenerateRecoveryCodesAsync(
        string password, CancellationToken cancellationToken)
    {
        var result = await transport.SendAsync<RecoveryCodesResponse>(
            HttpMethod.Post,
            "/api/auth/2fa/recovery-codes/regenerate",
            new RegenerateRecoveryCodesRequest(password),
            authenticated: true,
            cancellationToken: cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            return ApiResult<IReadOnlyList<string>>.Fail(result.Problem!);
        }

        sessionAccessor.Current?.SetPendingRecoveryCodes(result.Value.RecoveryCodes);
        return ApiResult<IReadOnlyList<string>>.Ok(result.Value.RecoveryCodes);
    }

    public Task<ApiResult> DisableTwoFactorAsync(
        string password, string code, CancellationToken cancellationToken) =>
        transport.SendNoContentAsync(
            HttpMethod.Post,
            "/api/auth/2fa/disable",
            new DisableTwoFactorRequest(password, code),
            authenticated: true,
            cancellationToken: cancellationToken);

    public async Task<ApiResult> LogoutAsync(CancellationToken cancellationToken)
    {
        var session = sessionAccessor.Current;
        if (session is null)
        {
            return ApiResult.Ok();
        }

        await session.RefreshLock.WaitAsync(cancellationToken);
        try
        {
            if (string.IsNullOrEmpty(session.RefreshToken))
            {
                session.MarkRevoked();
                return ApiResult.Ok();
            }

            if (string.IsNullOrEmpty(session.CsrfToken))
            {
                await transport.FetchCsrfAsync(session, cancellationToken);
            }

            var result = await transport.SendNoContentAsync(
                HttpMethod.Post,
                "/api/auth/logout",
                body: null,
                authenticated: false,
                csrf: true,
                sendRefreshCookie: true,
                cancellationToken: cancellationToken);

            session.MarkRevoked();
            return result;
        }
        finally
        {
            session.RefreshLock.Release();
        }
    }

    public async Task<ApiResult> LogoutAllAsync(CancellationToken cancellationToken)
    {
        var result = await transport.SendNoContentAsync(
            HttpMethod.Post,
            "/api/auth/logout-all",
            body: null,
            authenticated: true,
            cancellationToken: cancellationToken);

        sessionAccessor.Current?.MarkRevoked();
        return result;
    }

    private static LoginOutcome Interpret(LoginOutcomeDto? dto, BffSession session)
    {
        if (dto is null)
        {
            return LoginOutcome.Failed(new ApiProblem(
                500, "response.invalid", "Unexpected login response.", null,
                new Dictionary<string, string[]>(), null));
        }

        if (string.Equals(dto.Status, "authenticated", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(dto.AccessToken))
        {
            session.SetTokens(dto.AccessToken, dto.ExpiresAtUtc ?? DateTimeOffset.UtcNow.AddMinutes(10));
            session.ClearPendingChallenge();
            return LoginOutcome.Authenticated();
        }

        if (string.Equals(dto.Status, "requiresTwoFactor", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(dto.ChallengeToken))
        {
            session.SetPendingChallenge(new PendingChallenge(
                dto.ChallengeToken,
                dto.ExpiresAtUtc ?? DateTimeOffset.UtcNow.AddMinutes(5),
                PendingChallengeKind.TwoFactor));
            return LoginOutcome.TwoFactor();
        }

        if (string.Equals(dto.Status, "requiresEnrollment", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(dto.ChallengeToken))
        {
            session.SetPendingChallenge(new PendingChallenge(
                dto.ChallengeToken,
                dto.ExpiresAtUtc ?? DateTimeOffset.UtcNow.AddMinutes(5),
                PendingChallengeKind.Enrollment));
            return LoginOutcome.Enrollment();
        }

        return LoginOutcome.Failed(new ApiProblem(
            500, "response.invalid", "Unexpected login response.", null,
            new Dictionary<string, string[]>(), null));
    }
}
