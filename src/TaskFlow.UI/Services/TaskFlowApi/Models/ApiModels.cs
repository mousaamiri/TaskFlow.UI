using System.Text.Json.Serialization;

namespace TaskFlow.UI.Services.TaskFlowApi.Models;

public sealed record CsrfTokenResponse(string CsrfToken);

public sealed record LoginResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAtUtc,
    string Status = "authenticated");

public sealed record TwoFactorChallengeResponse(
    string Status,
    string ChallengeToken,
    DateTimeOffset ExpiresAtUtc);

public sealed record LoginOutcomeDto(
    string? AccessToken,
    string? TokenType,
    DateTimeOffset? ExpiresAtUtc,
    string? Status,
    string? ChallengeToken);

public sealed record TwoFactorChallengeRequest(string? ChallengeToken, string? Code);

public sealed record BeginTwoFactorEnrollmentRequest(string? ChallengeToken, string? RecoveryAuthorization);

public sealed record TwoFactorSetupResponse(string SharedKey, string AuthenticatorUri);

public sealed record BeginTwoFactorSetupRequest(string? Password);

public sealed record ConfirmTwoFactorSetupRequest(string? Password, string? Code);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record RegenerateRecoveryCodesRequest(string? Password);

public sealed record DisableTwoFactorRequest(string? Password, string? Code);

public sealed record TwoFactorEnrollmentResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAtUtc,
    string Status,
    IReadOnlyList<string> RecoveryCodes);

public sealed record RegisterRequest(string Email, string DisplayName, string? Department, string Password);

public sealed record ConfirmEmailRequest(string Email, string Token);

public sealed record ResendConfirmationRequest(string Email);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);

public sealed record MeResponse(
    Guid UserId,
    string? UserName,
    bool IsAuthenticated,
    IReadOnlyList<string> Roles,
    IReadOnlyList<MeClaimResponse> Claims);

public sealed record MeClaimResponse(string Type, string Value);

public sealed record MePermissionsResponse(IReadOnlyList<string> Permissions);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Offset, int PageSize, int TotalCount);

public sealed record ProjectResponse(Guid Id, string Name, string? Description, DateTimeOffset CreatedAtUtc);

public sealed record CreatedProjectResponse(Guid Id);

public sealed record CreateProjectRequest(string? Name, string? Description);

public sealed record UpdateProjectRequest(string? Name, string? Description);

public sealed record CreateTaskRequest(
    string? Title,
    string? Description,
    Guid? AssigneeId,
    DateTimeOffset? DueAtUtc);

public sealed record UpdateTaskRequest(string? Title, string? Description, DateTimeOffset? DueAtUtc);

public sealed record ChangeTaskStatusRequest(string? Status);

public sealed record AssignTaskRequest(Guid? AssigneeId);

public sealed record ReopenTaskRequest(string? Reason);

public sealed record CreatedTaskResponse(Guid Id);

public sealed record TaskResponse(
    Guid Id,
    Guid ProjectId,
    string Title,
    string? Description,
    string Status,
    Guid? AssigneeId,
    Guid CreatedBy,
    DateTimeOffset? DueAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? ReopenedAtUtc,
    string? LastReopenReason,
    [property: JsonPropertyName("etag")] string ETag);

public sealed record AddProjectMemberRequest(Guid UserId, string? Responsibility);

public sealed record ChangeProjectMemberRoleRequest(string? Responsibility);

public sealed record CreatedProjectMemberResponse(Guid UserId);

public sealed record ProjectMemberResponse(
    Guid ProjectId,
    Guid UserId,
    string Responsibility,
    bool IsActive,
    DateTimeOffset JoinedAtUtc,
    [property: JsonPropertyName("etag")] string ETag);

public sealed record RoleResponse(Guid Id, string Name, bool IsPrivileged);

public sealed record PermissionResponse(string Code, string Description, bool IsAdministrative);

public sealed record RolePermissionsResponse(Guid RoleId, string RoleName, IReadOnlyList<string> Permissions);

public sealed record UserRolesResponse(Guid UserId, IReadOnlyList<RoleResponse> Roles);

public sealed record UserPermissionsResponse(Guid UserId, IReadOnlyList<string> Permissions);

public sealed record GrantResponse(
    Guid Id,
    Guid UserId,
    string PermissionCode,
    Guid GrantedBy,
    string Reason,
    DateTimeOffset GrantedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc,
    Guid? RevokedBy);

public sealed record UserGrantsResponse(Guid UserId, IReadOnlyList<GrantResponse> Grants);

public sealed record CreateGrantRequest(string? PermissionCode, string? Reason, DateTimeOffset? ExpiresAtUtc);
