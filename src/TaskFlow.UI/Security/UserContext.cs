using Microsoft.Extensions.Options;
using TaskFlow.UI.Services.TaskFlowApi;

namespace TaskFlow.UI.Security;

/// <summary>Scoped view of the signed-in user's cached profile and effective permissions.</summary>
public sealed class UserContext(
    ISessionAccessor sessionAccessor,
    MeApiClient meApiClient,
    IOptions<TaskFlowApiOptions> options)
{
    private readonly TimeSpan _cacheWindow = TimeSpan.FromSeconds(Math.Max(0, options.Value.ProfileCacheSeconds));

    public BffSession? Session => sessionAccessor.Current;

    public bool IsAuthenticated => Session is { AccessToken: { Length: > 0 } };

    public Guid? UserId => Session?.UserId;

    public string? UserName => Session?.UserName;

    public IReadOnlyList<string> Roles => Session?.Roles ?? [];

    public IReadOnlyList<string> Permissions => Session?.Permissions ?? [];

    public IReadOnlyList<Services.TaskFlowApi.Models.MeClaimResponse> Claims => Session?.Claims ?? [];

    public bool Has(string permission) =>
        Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase);

    public bool CanAccessAdmin =>
        Has(PermissionCodes.RbacRead)
        || Has(PermissionCodes.UsersManage)
        || Has(PermissionCodes.RolesAssign)
        || Has(PermissionCodes.RolesAssignPrivileged)
        || Has(PermissionCodes.RolePermissionsManage)
        || Has(PermissionCodes.GrantsManage);

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return;
        }

        var session = Session!;
        if (session.ProfileFetchedAtUtc is { } fetchedAt
            && DateTimeOffset.UtcNow - fetchedAt < _cacheWindow
            && session.UserId is not null)
        {
            return;
        }

        await meApiClient.RefreshProfileAsync(cancellationToken);
    }
}

public static class PermissionCodes
{
    public const string RbacRead = "Rbac.Read";
    public const string UsersManage = "Users.Manage";
    public const string RolesAssign = "Roles.Assign";
    public const string RolesAssignPrivileged = "Roles.AssignPrivileged";
    public const string RolePermissionsManage = "RolePermissions.Manage";
    public const string GrantsManage = "Grants.Manage";
    public const string ProjectsCreate = "Projects.Create";
    public const string ProjectsRead = "Projects.Read";
    public const string ProjectsUpdate = "Projects.Update";
    public const string ProjectsDelete = "Projects.Delete";
    public const string MembersManage = "Members.Manage";
    public const string TasksCreate = "Tasks.Create";
    public const string TasksRead = "Tasks.Read";
    public const string TasksAssign = "Tasks.Assign";
    public const string TasksUpdate = "Tasks.Update";

    public static readonly IReadOnlyDictionary<string, string> PersianLabels =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [RbacRead] = "مشاهدهٔ مدیریت نقش‌ها و مجوزها",
            [UsersManage] = "مدیریت حساب‌های کاربری",
            [RolesAssign] = "تخصیص و حذف نقش عادی",
            [RolesAssignPrivileged] = "تخصیص و حذف نقش ویژه",
            [RolePermissionsManage] = "مدیریت مجوزهای نقش",
            [GrantsManage] = "مدیریت Grant موقت",
            [ProjectsCreate] = "ایجاد پروژه",
            [ProjectsRead] = "مشاهدهٔ پروژه‌ها",
            [ProjectsUpdate] = "ویرایش پروژه",
            [ProjectsDelete] = "حذف پروژه",
            [MembersManage] = "مدیریت اعضای پروژه",
            [TasksCreate] = "ایجاد کار",
            [TasksRead] = "مشاهدهٔ کارها",
            [TasksAssign] = "تخصیص کار",
            [TasksUpdate] = "به‌روزرسانی کار",
        };

    public static string Label(string code) =>
        PersianLabels.TryGetValue(code, out var label) ? label : code;
}
