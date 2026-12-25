using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;
using TaskFlow.UI.Services.TaskFlowApi.Models;
using TaskFlow.UI.ViewModels;

namespace TaskFlow.UI.Controllers;

[Route("admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminController : AppControllerBase
{
    private readonly AdminApiClient _admin;
    private readonly TimeZoneInfo _timeZone;

    public AdminController(
        UserContext userContext,
        ISessionAccessor sessionAccessor,
        AdminApiClient admin,
        TimeZoneInfo timeZone)
        : base(userContext, sessionAccessor)
    {
        _admin = admin;
        _timeZone = timeZone;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.CanAccessAdmin)
        {
            return BackWithError("به بخش مدیریت دسترسی ندارید.", "Index", "Home");
        }

        var roles = await _admin.ListRolesAsync(cancellationToken);
        var permissions = await _admin.ListPermissionsAsync(cancellationToken);
        if (!roles.IsSuccess || !permissions.IsSuccess)
        {
            var problem = roles.Problem ?? permissions.Problem!;
            if (problem.IsSessionExpired)
            {
                return SessionExpired();
            }

            TempData["Error"] = ApiProblemMessages.Describe(problem);
        }

        return View(new AdminIndexViewModel
        {
            Roles = roles.Value ?? [],
            Permissions = permissions.Value ?? [],
        });
    }

    [HttpGet("roles/{roleId:guid}")]
    public async Task<IActionResult> Role(Guid roleId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.RbacRead))
        {
            return BackWithError("برای مشاهدهٔ مجوزهای نقش به مجوز Rbac.Read نیاز دارید.", "Index", "Admin");
        }

        var rolePermissions = await _admin.GetRolePermissionsAsync(roleId, cancellationToken);
        if (!rolePermissions.IsSuccess)
        {
            return rolePermissions.Problem!.IsNotFound
                ? NotFoundPage("این نقش پیدا نشد.")
                : HandleApiProblem(rolePermissions.Problem, "Index", "Admin");
        }

        var allPermissions = await _admin.ListPermissionsAsync(cancellationToken);
        return View(new AdminRoleViewModel
        {
            Role = new RoleResponse(roleId, rolePermissions.Value!.RoleName, false),
            AssignedPermissions = rolePermissions.Value.Permissions,
            AllPermissions = allPermissions.Value ?? [],
        });
    }

    [HttpPost("roles/{roleId:guid}/permissions/add")]
    public async Task<IActionResult> AddRolePermission(
        Guid roleId, string code, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.RolePermissionsManage))
        {
            return BackWithError("برای تغییر مجوزهای نقش به مجوز RolePermissions.Manage نیاز دارید.", nameof(Role), "Admin", new { roleId });
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return BackWithError("کد مجوز را انتخاب کنید.", nameof(Role), "Admin", new { roleId });
        }

        var result = await _admin.AddRolePermissionAsync(roleId, code.Trim(), cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("مجوز به نقش افزوده شد.", nameof(Role), "Admin", new { roleId });
        }

        return HandleApiProblem(result.Problem!, nameof(Role), "Admin", new { roleId });
    }

    [HttpPost("roles/{roleId:guid}/permissions/remove")]
    public async Task<IActionResult> RemoveRolePermission(
        Guid roleId, string code, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.RolePermissionsManage))
        {
            return BackWithError("برای تغییر مجوزهای نقش به مجوز RolePermissions.Manage نیاز دارید.", nameof(Role), "Admin", new { roleId });
        }

        var result = await _admin.RemoveRolePermissionAsync(roleId, code, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("مجوز از نقش برداشته شد.", nameof(Role), "Admin", new { roleId });
        }

        return HandleApiProblem(result.Problem!, nameof(Role), "Admin", new { roleId });
    }

    [HttpGet("users")]
    public IActionResult UserLookup() => View(new AdminUserLookupViewModel());

    [HttpPost("users/lookup")]
    public IActionResult UserLookup(AdminUserLookupViewModel model)
    {
        if (!Guid.TryParse(model.UserId?.Trim(), out var userId) || userId == Guid.Empty)
        {
            ModelState.AddModelError(nameof(model.UserId), "شناسهٔ کاربر معتبر نیست. شناسه را وارد کنید یا QR شناسه را اسکن کنید.");
            return View("UserLookup", model);
        }

        return RedirectToAction(nameof(UserDetail), new { userId });
    }

    [HttpGet("users/{userId:guid}")]
    public async Task<IActionResult> UserDetail(Guid userId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.CanAccessAdmin)
        {
            return BackWithError("به بخش مدیریت دسترسی ندارید.", "Index", "Home");
        }

        var roles = await _admin.GetUserRolesAsync(userId, cancellationToken);
        if (!roles.IsSuccess)
        {
            return roles.Problem!.IsNotFound
                ? NotFoundPage("این کاربر پیدا نشد.")
                : HandleApiProblem(roles.Problem, "Index", "Admin");
        }

        var permissions = await _admin.GetUserPermissionsAsync(userId, cancellationToken);
        var grants = await _admin.ListGrantsAsync(userId, cancellationToken);
        var allRoles = await _admin.ListRolesAsync(cancellationToken);
        var allPermissions = await _admin.ListPermissionsAsync(cancellationToken);

        return View(new AdminUserViewModel
        {
            UserId = userId,
            Roles = roles.Value!.Roles,
            Permissions = permissions.Value?.Permissions ?? [],
            Grants = grants.Value?.Grants ?? [],
            AllRoles = allRoles.Value ?? [],
            AllPermissions = allPermissions.Value ?? [],
        });
    }

    [HttpPost("users/{userId:guid}/roles/assign")]
    public async Task<IActionResult> AssignRole(Guid userId, string roleId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.RolesAssign) && !UserContext.Has(PermissionCodes.RolesAssignPrivileged))
        {
            return BackWithError("برای تخصیص نقش مجوز لازم را ندارید.", nameof(UserDetail), "Admin", new { userId });
        }

        if (!Guid.TryParse(roleId, out var parsedRoleId) || parsedRoleId == Guid.Empty)
        {
            return BackWithError("نقش انتخاب‌شده معتبر نیست.", nameof(UserDetail), "Admin", new { userId });
        }

        var result = await _admin.AssignRoleAsync(userId, parsedRoleId, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("نقش به کاربر تخصیص داده شد.", nameof(UserDetail), "Admin", new { userId });
        }

        return HandleApiProblem(result.Problem!, nameof(UserDetail), "Admin", new { userId });
    }

    [HttpPost("users/{userId:guid}/roles/remove")]
    public async Task<IActionResult> RemoveRole(Guid userId, string roleId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.RolesAssign) && !UserContext.Has(PermissionCodes.RolesAssignPrivileged))
        {
            return BackWithError("برای حذف نقش مجوز لازم را ندارید.", nameof(UserDetail), "Admin", new { userId });
        }

        if (!Guid.TryParse(roleId, out var parsedRoleId) || parsedRoleId == Guid.Empty)
        {
            return BackWithError("نقش انتخاب‌شده معتبر نیست.", nameof(UserDetail), "Admin", new { userId });
        }

        var result = await _admin.RemoveRoleAsync(userId, parsedRoleId, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("نقش از کاربر حذف شد.", nameof(UserDetail), "Admin", new { userId });
        }

        return HandleApiProblem(result.Problem!, nameof(UserDetail), "Admin", new { userId });
    }

    [HttpPost("users/{userId:guid}/grants/create")]
    public async Task<IActionResult> CreateGrant(
        Guid userId,
        string permissionCode,
        string reason,
        string expiresAtLocal,
        CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.GrantsManage))
        {
            return BackWithError("برای ایجاد Grant موقت به مجوز Grants.Manage نیاز دارید.", nameof(UserDetail), "Admin", new { userId });
        }

        if (string.IsNullOrWhiteSpace(permissionCode) || string.IsNullOrWhiteSpace(reason))
        {
            return BackWithError("کد مجوز و دلیل اعطا الزامی است.", nameof(UserDetail), "Admin", new { userId });
        }

        var expiresAtUtc = UiText.ParseLocalInput(expiresAtLocal, _timeZone);
        if (expiresAtUtc is null)
        {
            return BackWithError("زمان انقضای Grant را به‌صورت معتبر وارد کنید.", nameof(UserDetail), "Admin", new { userId });
        }

        var result = await _admin.CreateGrantAsync(
            userId, permissionCode.Trim(), reason.Trim(), expiresAtUtc, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("Grant موقت ایجاد شد.", nameof(UserDetail), "Admin", new { userId });
        }

        return HandleApiProblem(result.Problem!, nameof(UserDetail), "Admin", new { userId });
    }

    [HttpPost("users/{userId:guid}/grants/{grantId:guid}/revoke")]
    public async Task<IActionResult> RevokeGrant(Guid userId, Guid grantId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.GrantsManage))
        {
            return BackWithError("برای لغو Grant به مجوز Grants.Manage نیاز دارید.", nameof(UserDetail), "Admin", new { userId });
        }

        var result = await _admin.RevokeGrantAsync(userId, grantId, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("Grant لغو شد.", nameof(UserDetail), "Admin", new { userId });
        }

        return HandleApiProblem(result.Problem!, nameof(UserDetail), "Admin", new { userId });
    }

    [HttpPost("users/{userId:guid}/deactivate")]
    public async Task<IActionResult> DeactivateUser(Guid userId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.UsersManage))
        {
            return BackWithError("برای غیرفعال‌سازی حساب به مجوز Users.Manage نیاز دارید.", nameof(UserDetail), "Admin", new { userId });
        }

        var result = await _admin.DeactivateUserAsync(userId, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("حساب کاربر غیرفعال شد.", nameof(UserDetail), "Admin", new { userId });
        }

        return HandleApiProblem(result.Problem!, nameof(UserDetail), "Admin", new { userId });
    }

    [HttpPost("users/{userId:guid}/reactivate")]
    public async Task<IActionResult> ReactivateUser(Guid userId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.UsersManage))
        {
            return BackWithError("برای فعال‌سازی دوبارهٔ حساب به مجوز Users.Manage نیاز دارید.", nameof(UserDetail), "Admin", new { userId });
        }

        var result = await _admin.ReactivateUserAsync(userId, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("حساب کاربر دوباره فعال شد.", nameof(UserDetail), "Admin", new { userId });
        }

        return HandleApiProblem(result.Problem!, nameof(UserDetail), "Admin", new { userId });
    }
}
