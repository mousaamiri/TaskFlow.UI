using TaskFlow.UI.Services.TaskFlowApi.Models;

namespace TaskFlow.UI.ViewModels;

public static class Pagination
{
    public static int PageNumber(int offset, int pageSize) => offset / Math.Max(1, pageSize) + 1;

    public static int TotalPages(int totalCount, int pageSize) =>
        Math.Max(1, (int)Math.Ceiling(totalCount / (double)Math.Max(1, pageSize)));

    public static bool HasPrevious(int offset) => offset > 0;

    public static bool HasNext(int offset, int pageSize, int totalCount) => offset + pageSize < totalCount;
}

public sealed class LoginViewModel
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string? ReturnUrl { get; set; }
}

public sealed class TwoFactorViewModel
{
    public string Code { get; set; } = string.Empty;
    public DateTimeOffset? ExpiresAtUtc { get; set; }
}

public sealed class EnrollViewModel
{
    public string? RecoveryAuthorization { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
}

public sealed class EnrollConfirmViewModel
{
    public string Code { get; set; } = string.Empty;
    public string SharedKey { get; set; } = string.Empty;
    public string AuthenticatorUri { get; set; } = string.Empty;
    public string QrDataUri { get; set; } = string.Empty;
    public string? RecoveryAuthorization { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
}

public sealed class RegisterViewModel
{
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public sealed class ConfirmEmailViewModel
{
    public string Email { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
}

public sealed class ForgotPasswordViewModel
{
    public string Email { get; set; } = string.Empty;
}

public sealed class ResetPasswordViewModel
{
    public string Email { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class AccountViewModel
{
    public MeResponse? Me { get; set; }
    public IReadOnlyList<string> Permissions { get; set; } = [];
    public string QrDataUri { get; set; } = string.Empty;
    public string QrPayload { get; set; } = string.Empty;
}

public sealed class SetupTwoFactorViewModel
{
    public string SharedKey { get; set; } = string.Empty;
    public string AuthenticatorUri { get; set; } = string.Empty;
    public string QrDataUri { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
}

public sealed class RecoveryCodesViewModel
{
    public IReadOnlyList<string> Codes { get; set; } = [];
}

public sealed class TasksIndexViewModel
{
    public PagedResult<TaskResponse> Page { get; set; } = new([], 0, 20, 0);
    public string? Search { get; set; }
    public string? Status { get; set; }
    public int Offset => Page.Offset;
    public int PageSize => Page.PageSize;
    public int PageNumber => Pagination.PageNumber(Page.Offset, Page.PageSize);
    public int TotalPages => Pagination.TotalPages(Page.TotalCount, Page.PageSize);
    public bool HasPrevious => Pagination.HasPrevious(Page.Offset);
    public bool HasNext => Pagination.HasNext(Page.Offset, Page.PageSize, Page.TotalCount);
}

public sealed class ProjectsIndexViewModel
{
    public PagedResult<ProjectResponse> Page { get; set; } = new([], 0, 20, 0);
    public string? Search { get; set; }
    public int PageNumber => Pagination.PageNumber(Page.Offset, Page.PageSize);
    public int TotalPages => Pagination.TotalPages(Page.TotalCount, Page.PageSize);
    public bool HasPrevious => Pagination.HasPrevious(Page.Offset);
    public bool HasNext => Pagination.HasNext(Page.Offset, Page.PageSize, Page.TotalCount);
}

public sealed class ProjectFormViewModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? ETag { get; set; }
    public bool IsEdit => Id is not null;
}

public sealed class ProjectDetailViewModel
{
    public ProjectResponse Project { get; set; } = default!;
    public string ETag { get; set; } = string.Empty;
    public string Tab { get; set; } = "tasks";
    public PagedResult<TaskResponse>? Tasks { get; set; }
    public PagedResult<ProjectMemberResponse>? Members { get; set; }
    public string? TaskSearch { get; set; }
    public string? TaskStatus { get; set; }
    public int TasksOffset { get; set; }
    public int TasksPageSize { get; set; } = 20;
    public int MembersOffset { get; set; }
    public int MembersPageSize { get; set; } = 20;
    public bool? MembersActive { get; set; }
    public bool CanCreateTask { get; set; }
    public bool CanReadTasks { get; set; }
    public bool CanUpdateTasks { get; set; }
    public bool CanAssignTasks { get; set; }
    public bool CanManageMembers { get; set; }
    public bool CanUpdateProject { get; set; }
    public bool CanDeleteProject { get; set; }
    public string AddMemberUserId { get; set; } = string.Empty;
    public string AddMemberResponsibility { get; set; } = "Employee";
    public int TasksPageNumber => Pagination.PageNumber(TasksOffset, TasksPageSize);
    public int TasksTotalPages => Pagination.TotalPages(Tasks?.TotalCount ?? 0, TasksPageSize);
    public bool TasksHasPrevious => Pagination.HasPrevious(TasksOffset);
    public bool TasksHasNext => Pagination.HasNext(TasksOffset, TasksPageSize, Tasks?.TotalCount ?? 0);
    public int MembersPageNumber => Pagination.PageNumber(MembersOffset, MembersPageSize);
    public int MembersTotalPages => Pagination.TotalPages(Members?.TotalCount ?? 0, MembersPageSize);
    public bool MembersHasPrevious => Pagination.HasPrevious(MembersOffset);
    public bool MembersHasNext => Pagination.HasNext(MembersOffset, MembersPageSize, Members?.TotalCount ?? 0);
}

public sealed class TaskFormViewModel
{
    public Guid ProjectId { get; set; }
    public Guid? TaskId { get; set; }
    public string? ProjectName { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string AssigneeId { get; set; } = string.Empty;
    public string DueAtLocal { get; set; } = string.Empty;
    public string? ETag { get; set; }
    public bool IsEdit => TaskId is not null;
}

public sealed class TaskDetailViewModel
{
    public TaskResponse Task { get; set; } = default!;
    public string ETag { get; set; } = string.Empty;
    public string? ProjectName { get; set; }
    public string ReopenReason { get; set; } = string.Empty;
    public string AssigneeId { get; set; } = string.Empty;
    public bool CanUpdate { get; set; }
    public bool CanAssign { get; set; }
}

public sealed class AdminIndexViewModel
{
    public IReadOnlyList<RoleResponse> Roles { get; set; } = [];
    public IReadOnlyList<PermissionResponse> Permissions { get; set; } = [];
}

public sealed class AdminRoleViewModel
{
    public RoleResponse Role { get; set; } = default!;
    public IReadOnlyList<PermissionResponse> AllPermissions { get; set; } = [];
    public IReadOnlyList<string> AssignedPermissions { get; set; } = [];
    public string AddCode { get; set; } = string.Empty;
}

public sealed class AdminUserLookupViewModel
{
    public string UserId { get; set; } = string.Empty;
}

public sealed class AdminUserViewModel
{
    public Guid UserId { get; set; }
    public IReadOnlyList<RoleResponse> Roles { get; set; } = [];
    public IReadOnlyList<RoleResponse> AllRoles { get; set; } = [];
    public IReadOnlyList<string> Permissions { get; set; } = [];
    public IReadOnlyList<GrantResponse> Grants { get; set; } = [];
    public IReadOnlyList<PermissionResponse> AllPermissions { get; set; } = [];
    public string AssignRoleId { get; set; } = string.Empty;
    public string GrantPermissionCode { get; set; } = string.Empty;
    public string GrantReason { get; set; } = string.Empty;
    public string GrantExpiresAtLocal { get; set; } = string.Empty;
}

public sealed class PaginationModel
{
    public int Offset { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Controller { get; set; } = string.Empty;
    public IReadOnlyDictionary<string, string?> Route { get; set; } = new Dictionary<string, string?>();
    public string OffsetParameter { get; set; } = "offset";
}
