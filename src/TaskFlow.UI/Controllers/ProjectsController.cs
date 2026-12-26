using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;
using TaskFlow.UI.Services.TaskFlowApi.Models;
using TaskFlow.UI.ViewModels;

namespace TaskFlow.UI.Controllers;

[Route("projects")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectsController : AppControllerBase
{
    private readonly ProjectsApiClient _projects;
    private readonly TasksApiClient _tasks;
    private readonly MembersApiClient _members;

    public ProjectsController(
        UserContext userContext,
        ISessionAccessor sessionAccessor,
        ProjectsApiClient projects,
        TasksApiClient tasks,
        MembersApiClient members)
        : base(userContext, sessionAccessor)
    {
        _projects = projects;
        _tasks = tasks;
        _members = members;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(
        int offset = 0,
        int pageSize = 20,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!IsAuthenticated)
        {
            return SessionExpired();
        }

        if (!UserContext.Has(PermissionCodes.ProjectsRead))
        {
            return BackWithError("به فهرست پروژه‌ها دسترسی ندارید.", "Index", "Home");
        }

        offset = Math.Max(0, offset);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var result = await _projects.ListAsync(offset, pageSize, normalizedSearch, cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Problem!.IsSessionExpired)
            {
                return SessionExpired();
            }

            TempData["Error"] = ApiProblemMessages.Describe(result.Problem);
            return View(new ProjectsIndexViewModel { Search = normalizedSearch });
        }

        return View(new ProjectsIndexViewModel { Page = result.Value!, Search = normalizedSearch });
    }

    [HttpGet("new")]
    public async Task<IActionResult> New(CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.ProjectsCreate))
        {
            return BackWithError("اجازهٔ ایجاد پروژه را ندارید.", "Index", "Projects");
        }

        return View(new ProjectFormViewModel());
    }

    [HttpPost("new")]
    public async Task<IActionResult> New(ProjectFormViewModel model, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.ProjectsCreate))
        {
            return BackWithError("اجازهٔ ایجاد پروژه را ندارید.", "Index", "Projects");
        }

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), "نام پروژه الزامی است.");
            return View(model);
        }

        if (model.Name.Trim().Length > 150)
        {
            ModelState.AddModelError(nameof(model.Name), "نام پروژه حداکثر ۱۵۰ نویسه است.");
            return View(model);
        }

        if ((model.Description ?? string.Empty).Trim().Length > 2000)
        {
            ModelState.AddModelError(nameof(model.Description), "توضیح پروژه حداکثر ۲۰۰۰ نویسه است.");
            return View(model);
        }

        var result = await _projects.CreateAsync(
            model.Name.Trim(),
            string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            cancellationToken);

        if (!result.IsSuccess)
        {
            ModelState.AddModelError(string.Empty, ApiProblemMessages.Describe(result.Problem!));
            return View(model);
        }

        TempData["Success"] = "پروژه ساخته شد.";
        return RedirectToAction(nameof(Detail), new { id = result.Value!.Id });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(
        Guid id,
        string tab = "tasks",
        int tasksOffset = 0,
        int tasksPageSize = 20,
        string? taskSearch = null,
        string? taskStatus = null,
        int membersOffset = 0,
        int membersPageSize = 20,
        bool? membersActive = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!IsAuthenticated)
        {
            return SessionExpired();
        }

        var project = await _projects.GetAsync(id, cancellationToken);
        if (!project.IsSuccess)
        {
            if (project.Problem!.IsNotFound)
            {
                return NotFoundPage("این پروژه پیدا نشد یا به آن دسترسی ندارید.");
            }

            if (project.Problem.IsSessionExpired)
            {
                return SessionExpired();
            }

            return BackWithError(ApiProblemMessages.Describe(project.Problem), "Index", "Projects");
        }

        tab = string.Equals(tab, "members", StringComparison.OrdinalIgnoreCase) ? "members" : "tasks";
        tasksOffset = Math.Max(0, tasksOffset);
        tasksPageSize = Math.Clamp(tasksPageSize, 1, 100);
        membersOffset = Math.Max(0, membersOffset);
        membersPageSize = Math.Clamp(membersPageSize, 1, 100);
        var normalizedStatus = UiText.TaskStatuses.Any(item => item.Value == taskStatus) ? taskStatus : null;
        var normalizedSearch = string.IsNullOrWhiteSpace(taskSearch) ? null : taskSearch.Trim();

        var model = new ProjectDetailViewModel
        {
            Project = project.Value!,
            ETag = project.ETag ?? string.Empty,
            Tab = tab,
            TaskSearch = normalizedSearch,
            TaskStatus = normalizedStatus,
            TasksOffset = tasksOffset,
            TasksPageSize = tasksPageSize,
            MembersOffset = membersOffset,
            MembersPageSize = membersPageSize,
            MembersActive = membersActive,
            CanCreateTask = UserContext.Has(PermissionCodes.TasksCreate),
            CanReadTasks = UserContext.Has(PermissionCodes.TasksRead),
            CanUpdateTasks = UserContext.Has(PermissionCodes.TasksUpdate),
            CanAssignTasks = UserContext.Has(PermissionCodes.TasksAssign),
            CanManageMembers = UserContext.Has(PermissionCodes.MembersManage),
            CanUpdateProject = UserContext.Has(PermissionCodes.ProjectsUpdate),
            CanDeleteProject = UserContext.Has(PermissionCodes.ProjectsDelete),
        };

        if (tab == "tasks" && model.CanReadTasks)
        {
            var tasks = await _tasks.ListByProjectAsync(
                id, tasksOffset, tasksPageSize, normalizedSearch, normalizedStatus, cancellationToken);
            if (tasks.IsSuccess)
            {
                model.Tasks = tasks.Value;
            }
            else if (tasks.Problem!.IsSessionExpired)
            {
                return SessionExpired();
            }
            else
            {
                TempData["Error"] = ApiProblemMessages.Describe(tasks.Problem);
            }
        }

        if (tab == "members" && model.CanManageMembers)
        {
            var members = await _members.ListAsync(id, membersOffset, membersPageSize, membersActive, cancellationToken);
            if (members.IsSuccess)
            {
                model.Members = members.Value;
            }
            else if (members.Problem!.IsSessionExpired)
            {
                return SessionExpired();
            }
            else
            {
                TempData["Error"] = ApiProblemMessages.Describe(members.Problem);
            }
        }

        return View(model);
    }

    [HttpGet("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.ProjectsUpdate))
        {
            return BackWithError("اجازهٔ ویرایش پروژه را ندارید.", nameof(Detail), "Projects", new { id });
        }

        var project = await _projects.GetAsync(id, cancellationToken);
        if (!project.IsSuccess)
        {
            if (project.Problem!.IsNotFound)
            {
                return NotFoundPage("این پروژه پیدا نشد یا به آن دسترسی ندارید.");
            }

            return HandleApiProblem(project.Problem, nameof(Detail), "Projects", new { id });
        }

        return View(new ProjectFormViewModel
        {
            Id = id,
            Name = project.Value!.Name,
            Description = project.Value.Description ?? string.Empty,
            ETag = project.ETag,
        });
    }

    [HttpPost("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, ProjectFormViewModel model, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.ProjectsUpdate))
        {
            return BackWithError("اجازهٔ ویرایش پروژه را ندارید.", nameof(Detail), "Projects", new { id });
        }

        model.Id = id;
        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), "نام پروژه الزامی است.");
            return View(model);
        }

        if (model.Name.Trim().Length > 150)
        {
            ModelState.AddModelError(nameof(model.Name), "نام پروژه حداکثر ۱۵۰ نویسه است.");
            return View(model);
        }

        if ((model.Description ?? string.Empty).Trim().Length > 2000)
        {
            ModelState.AddModelError(nameof(model.Description), "توضیح پروژه حداکثر ۲۰۰۰ نویسه است.");
            return View(model);
        }

        if (string.IsNullOrEmpty(model.ETag))
        {
            ModelState.AddModelError(string.Empty, "نسخهٔ پروژه در فرم موجود نیست. صفحه را تازه کنید.");
            return View(model);
        }

        var result = await _projects.UpdateAsync(
            id,
            model.Name.Trim(),
            string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            model.ETag,
            cancellationToken);

        if (result.IsSuccess)
        {
            return BackWithSuccess("پروژه به‌روزرسانی شد.", nameof(Detail), "Projects", new { id });
        }

        if (result.Problem!.IsPreconditionFailed || result.Problem.IsPreconditionRequired)
        {
            return await ConflictViewAsync(id, model, cancellationToken);
        }

        if (result.Problem.IsSessionExpired)
        {
            return SessionExpired();
        }

        ModelState.AddModelError(string.Empty, ApiProblemMessages.Describe(result.Problem));
        return View(model);
    }

    [HttpPost("{id:guid}/delete")]
    public async Task<IActionResult> Delete(Guid id, string etag, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.ProjectsDelete))
        {
            return BackWithError("اجازهٔ حذف پروژه را ندارید.", nameof(Detail), "Projects", new { id });
        }

        if (string.IsNullOrWhiteSpace(etag))
        {
            return BackWithError("برای حذف، نسخهٔ پروژه لازم است. صفحه را تازه کنید.", nameof(Detail), "Projects", new { id });
        }

        var result = await _projects.DeleteAsync(id, etag, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("پروژه حذف شد.", nameof(Index), "Projects");
        }

        if (result.Problem!.IsPreconditionFailed)
        {
            return BackWithError(
                "پروژه پس از بازکردن صفحه تغییر کرده است. صفحه را تازه کنید و دوباره تصمیم بگیرید.",
                nameof(Detail),
                "Projects",
                new { id });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "Projects", new { id });
    }

    [HttpPost("{id:guid}/members/add")]
    public async Task<IActionResult> AddMember(
        Guid id, string userId, string responsibility, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.MembersManage))
        {
            return BackWithError("اجازهٔ مدیریت اعضا را ندارید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (!Guid.TryParse(userId, out var parsedUserId) || parsedUserId == Guid.Empty)
        {
            return BackWithError("شناسهٔ کاربر معتبر نیست. شناسه را وارد کنید یا QR شناسه را اسکن کنید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (!UiText.Responsibilities.Any(item => item.Value == responsibility))
        {
            return BackWithError("مسئولیت انتخاب‌شده معتبر نیست.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        var result = await _members.AddAsync(id, parsedUserId, responsibility, string.Empty, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("عضو به پروژه افزوده شد.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (result.Problem!.IsConflict)
        {
            return BackWithError("این کاربر از قبل عضو فعال این پروژه است.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "Projects", new { id, tab = "members" });
    }

    [HttpPost("{id:guid}/members/{userId:guid}/role")]
    public async Task<IActionResult> ChangeMemberRole(
        Guid id, Guid userId, string responsibility, string etag, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.MembersManage))
        {
            return BackWithError("اجازهٔ مدیریت اعضا را ندارید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (!UiText.Responsibilities.Any(item => item.Value == responsibility))
        {
            return BackWithError("مسئولیت انتخاب‌شده معتبر نیست.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (string.IsNullOrWhiteSpace(etag))
        {
            return BackWithError("نسخهٔ عضویت در فرم موجود نیست. صفحه را تازه کنید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        var result = await _members.ChangeRoleAsync(id, userId, responsibility, etag, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("مسئولیت عضو تغییر کرد.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (result.Problem!.IsPreconditionFailed)
        {
            return BackWithError("عضویت پس از بازکردن صفحه تغییر کرده است. صفحه را تازه کنید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "Projects", new { id, tab = "members" });
    }

    [HttpPost("{id:guid}/members/{userId:guid}/deactivate")]
    public async Task<IActionResult> DeactivateMember(
        Guid id, Guid userId, string etag, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.MembersManage))
        {
            return BackWithError("اجازهٔ مدیریت اعضا را ندارید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (string.IsNullOrWhiteSpace(etag))
        {
            return BackWithError("نسخهٔ عضویت در فرم موجود نیست. صفحه را تازه کنید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        var result = await _members.DeactivateAsync(id, userId, etag, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("عضویت غیرفعال شد.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (result.Problem!.IsPreconditionFailed)
        {
            return BackWithError("عضویت پس از بازکردن صفحه تغییر کرده است. صفحه را تازه کنید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "Projects", new { id, tab = "members" });
    }

    [HttpPost("{id:guid}/members/{userId:guid}/reactivate")]
    public async Task<IActionResult> ReactivateMember(
        Guid id, Guid userId, string responsibility, string etag, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.MembersManage))
        {
            return BackWithError("اجازهٔ مدیریت اعضا را ندارید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (!UiText.Responsibilities.Any(item => item.Value == responsibility))
        {
            return BackWithError("مسئولیت انتخاب‌شده معتبر نیست.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (string.IsNullOrWhiteSpace(etag))
        {
            return BackWithError("نسخهٔ عضویت در فرم موجود نیست. صفحه را تازه کنید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        var result = await _members.AddAsync(id, userId, responsibility, etag, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("عضویت دوباره فعال شد.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        if (result.Problem!.IsPreconditionFailed)
        {
            return BackWithError("عضویت پس از بازکردن صفحه تغییر کرده است. صفحه را تازه کنید.", nameof(Detail), "Projects", new { id, tab = "members" });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "Projects", new { id, tab = "members" });
    }

    private async Task<IActionResult> ConflictViewAsync(
        Guid id, ProjectFormViewModel model, CancellationToken cancellationToken)
    {
        var latest = await _projects.GetAsync(id, cancellationToken);
        ModelState.AddModelError(
            string.Empty,
            "این پروژه پس از بازکردن فرم تغییر کرده است. اطلاعات واردشدهٔ شما حفظ شده است؛ برای اعمال روی نسخهٔ تازه تأیید کنید یا صفحه را تازه کنید.");
        if (latest.IsSuccess)
        {
            ViewData["LatestETag"] = latest.ETag;
            ViewData["LatestName"] = latest.Value!.Name;
            ViewData["LatestDescription"] = latest.Value.Description ?? string.Empty;
        }

        return View(model);
    }
}
