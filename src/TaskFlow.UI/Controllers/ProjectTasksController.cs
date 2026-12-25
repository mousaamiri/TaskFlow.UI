using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;
using TaskFlow.UI.ViewModels;

namespace TaskFlow.UI.Controllers;

[Route("projects/{projectId:guid}/tasks")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProjectTasksController : AppControllerBase
{
    private readonly ProjectsApiClient _projects;
    private readonly TasksApiClient _tasks;
    private readonly TimeZoneInfo _timeZone;

    public ProjectTasksController(
        UserContext userContext,
        ISessionAccessor sessionAccessor,
        ProjectsApiClient projects,
        TasksApiClient tasks,
        TimeZoneInfo timeZone)
        : base(userContext, sessionAccessor)
    {
        _projects = projects;
        _tasks = tasks;
        _timeZone = timeZone;
    }

    [HttpGet("new")]
    public async Task<IActionResult> New(Guid projectId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.TasksCreate))
        {
            return BackWithError("اجازهٔ ایجاد کار را ندارید.", "Detail", "Projects", new { id = projectId });
        }

        var project = await _projects.GetAsync(projectId, cancellationToken);
        if (!project.IsSuccess)
        {
            return project.Problem!.IsNotFound
                ? NotFoundPage("این پروژه پیدا نشد یا به آن دسترسی ندارید.")
                : HandleApiProblem(project.Problem, "Index", "Projects");
        }

        return View(new TaskFormViewModel { ProjectId = projectId, ProjectName = project.Value!.Name });
    }

    [HttpPost("new")]
    public async Task<IActionResult> New(Guid projectId, TaskFormViewModel model, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.TasksCreate))
        {
            return BackWithError("اجازهٔ ایجاد کار را ندارید.", "Detail", "Projects", new { id = projectId });
        }

        model.ProjectId = projectId;
        if (!TryReadTaskFields(model, out var assigneeId, out var dueAtUtc))
        {
            return View(model);
        }

        var result = await _tasks.CreateAsync(
            projectId,
            model.Title.Trim(),
            string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            assigneeId,
            dueAtUtc,
            cancellationToken);

        if (result.IsSuccess)
        {
            TempData["Success"] = "کار ساخته شد.";
            return RedirectToAction(nameof(Detail), new { projectId, taskId = result.Value!.Id });
        }

        if (result.Problem!.IsSessionExpired)
        {
            return SessionExpired();
        }

        ModelState.AddModelError(string.Empty, ApiProblemMessages.Describe(result.Problem));
        return View(model);
    }

    [HttpGet("{taskId:guid}")]
    public async Task<IActionResult> Detail(Guid projectId, Guid taskId, CancellationToken cancellationToken)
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

        var task = await _tasks.GetAsync(projectId, taskId, cancellationToken);
        if (!task.IsSuccess)
        {
            if (task.Problem!.IsNotFound)
            {
                return NotFoundPage("این کار پیدا نشد یا به آن دسترسی ندارید.");
            }

            return HandleApiProblem(task.Problem, "Detail", "Projects", new { id = projectId });
        }

        var project = await _projects.GetAsync(projectId, cancellationToken);
        return View(new TaskDetailViewModel
        {
            Task = task.Value!,
            ETag = task.ETag ?? task.Value!.ETag,
            ProjectName = project.IsSuccess ? project.Value!.Name : null,
            CanUpdate = UserContext.Has(PermissionCodes.TasksUpdate),
            CanAssign = UserContext.Has(PermissionCodes.TasksAssign),
        });
    }

    [HttpGet("{taskId:guid}/edit")]
    public async Task<IActionResult> Edit(Guid projectId, Guid taskId, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.TasksUpdate))
        {
            return BackWithError("اجازهٔ ویرایش کار را ندارید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        var task = await _tasks.GetAsync(projectId, taskId, cancellationToken);
        if (!task.IsSuccess)
        {
            return task.Problem!.IsNotFound
                ? NotFoundPage("این کار پیدا نشد یا به آن دسترسی ندارید.")
                : HandleApiProblem(task.Problem, nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (task.Value!.Status == "Done")
        {
            return BackWithError("کار انجام‌شده قابل ویرایش نیست؛ ابتدا آن را بازگشایی کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        return View(BuildEditModel(task.Value, task.ETag ?? task.Value.ETag));
    }

    [HttpPost("{taskId:guid}/edit")]
    public async Task<IActionResult> Edit(
        Guid projectId, Guid taskId, TaskFormViewModel model, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.TasksUpdate))
        {
            return BackWithError("اجازهٔ ویرایش کار را ندارید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        model.ProjectId = projectId;
        model.TaskId = taskId;
        if (!TryReadTaskFields(model, out _, out var dueAtUtc))
        {
            return View(model);
        }

        if (string.IsNullOrEmpty(model.ETag))
        {
            ModelState.AddModelError(string.Empty, "نسخهٔ کار در فرم موجود نیست. صفحه را تازه کنید.");
            return View(model);
        }

        var result = await _tasks.UpdateAsync(
            projectId,
            taskId,
            model.Title.Trim(),
            string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            dueAtUtc,
            model.ETag,
            cancellationToken);

        if (result.IsSuccess)
        {
            return BackWithSuccess("کار به‌روزرسانی شد.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (result.Problem!.IsPreconditionFailed || result.Problem.IsPreconditionRequired)
        {
            var latest = await _tasks.GetAsync(projectId, taskId, cancellationToken);
            ModelState.AddModelError(
                string.Empty,
                "این کار پس از بازکردن فرم تغییر کرده است. اطلاعات واردشدهٔ شما حفظ شده است؛ برای اعمال روی نسخهٔ تازه تأیید کنید یا صفحه را تازه کنید.");
            if (latest.IsSuccess)
            {
                ViewData["LatestETag"] = latest.ETag ?? latest.Value!.ETag;
                ViewData["LatestTitle"] = latest.Value!.Title;
                ViewData["LatestDescription"] = latest.Value.Description ?? string.Empty;
                ViewData["LatestDueAtLocal"] = UiText.LocalTimeInput(latest.Value.DueAtUtc, _timeZone);
            }

            return View(model);
        }

        if (result.Problem.IsSessionExpired)
        {
            return SessionExpired();
        }

        ModelState.AddModelError(string.Empty, ApiProblemMessages.Describe(result.Problem));
        return View(model);
    }

    [HttpPost("{taskId:guid}/status")]
    public async Task<IActionResult> ChangeStatus(
        Guid projectId, Guid taskId, string status, string etag, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.TasksUpdate))
        {
            return BackWithError("اجازهٔ تغییر وضعیت کار را ندارید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (status is not ("InProgress" or "Done"))
        {
            return BackWithError("این تغییر وضعیت پشتیبانی نمی‌شود.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (string.IsNullOrWhiteSpace(etag))
        {
            return BackWithError("نسخهٔ کار در فرم موجود نیست. صفحه را تازه کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        var result = await _tasks.ChangeStatusAsync(projectId, taskId, status, etag, cancellationToken);
        if (result.IsSuccess)
        {
            var label = status == "Done" ? "کار تکمیل شد." : "کار شروع شد.";
            return BackWithSuccess(label, nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (result.Problem!.IsPreconditionFailed)
        {
            return BackWithError("کار پس از بازکردن صفحه تغییر کرده است. صفحه را تازه کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "ProjectTasks", new { projectId, taskId });
    }

    [HttpPost("{taskId:guid}/assign")]
    public async Task<IActionResult> Assign(
        Guid projectId, Guid taskId, string? assigneeId, string etag, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.TasksAssign))
        {
            return BackWithError("اجازهٔ تخصیص کار را ندارید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        Guid? parsedAssignee = null;
        if (!string.IsNullOrWhiteSpace(assigneeId))
        {
            if (!Guid.TryParse(assigneeId.Trim(), out var parsed) || parsed == Guid.Empty)
            {
                return BackWithError("شناسهٔ مسئول معتبر نیست. شناسه را وارد کنید یا QR شناسه را اسکن کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
            }

            parsedAssignee = parsed;
        }

        if (string.IsNullOrWhiteSpace(etag))
        {
            return BackWithError("نسخهٔ کار در فرم موجود نیست. صفحه را تازه کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        var result = await _tasks.AssignAsync(projectId, taskId, parsedAssignee, etag, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess(
                parsedAssignee is null ? "مسئول کار برداشته شد." : "مسئول کار تعیین شد.",
                nameof(Detail),
                "ProjectTasks",
                new { projectId, taskId });
        }

        if (result.Problem!.IsPreconditionFailed)
        {
            return BackWithError("کار پس از بازکردن صفحه تغییر کرده است. صفحه را تازه کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "ProjectTasks", new { projectId, taskId });
    }

    [HttpPost("{taskId:guid}/reopen")]
    public async Task<IActionResult> Reopen(
        Guid projectId, Guid taskId, string? reason, string etag, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!UserContext.Has(PermissionCodes.TasksUpdate))
        {
            return BackWithError("اجازهٔ بازگشایی کار را ندارید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return BackWithError("برای بازگشایی، دلیل الزامی است.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (reason.Trim().Length > 500)
        {
            return BackWithError("دلیل بازگشایی حداکثر ۵۰۰ نویسه است.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (string.IsNullOrWhiteSpace(etag))
        {
            return BackWithError("نسخهٔ کار در فرم موجود نیست. صفحه را تازه کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        var result = await _tasks.ReopenAsync(projectId, taskId, reason.Trim(), etag, cancellationToken);
        if (result.IsSuccess)
        {
            return BackWithSuccess("کار بازگشایی شد و به وضعیت «برای انجام» برگشت.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        if (result.Problem!.IsPreconditionFailed)
        {
            return BackWithError("کار پس از بازکردن صفحه تغییر کرده است. صفحه را تازه کنید.", nameof(Detail), "ProjectTasks", new { projectId, taskId });
        }

        return HandleApiProblem(result.Problem, nameof(Detail), "ProjectTasks", new { projectId, taskId });
    }

    private bool TryReadTaskFields(TaskFormViewModel model, out Guid? assigneeId, out DateTimeOffset? dueAtUtc)
    {
        assigneeId = null;
        dueAtUtc = null;

        if (string.IsNullOrWhiteSpace(model.Title))
        {
            ModelState.AddModelError(nameof(model.Title), "عنوان کار الزامی است.");
        }
        else if (model.Title.Trim().Length > 200)
        {
            ModelState.AddModelError(nameof(model.Title), "عنوان کار حداکثر ۲۰۰ نویسه است.");
        }

        if ((model.Description ?? string.Empty).Trim().Length > 4000)
        {
            ModelState.AddModelError(nameof(model.Description), "توضیح کار حداکثر ۴۰۰۰ نویسه است.");
        }

        if (!string.IsNullOrWhiteSpace(model.AssigneeId))
        {
            if (Guid.TryParse(model.AssigneeId.Trim(), out var parsed) && parsed != Guid.Empty)
            {
                assigneeId = parsed;
            }
            else
            {
                ModelState.AddModelError(nameof(model.AssigneeId), "شناسهٔ مسئول معتبر نیست.");
            }
        }

        if (!string.IsNullOrWhiteSpace(model.DueAtLocal))
        {
            var parsedDue = UiText.ParseLocalInput(model.DueAtLocal, _timeZone);
            if (parsedDue is null)
            {
                ModelState.AddModelError(nameof(model.DueAtLocal), "زمان سررسید نامعتبر است.");
            }
            else
            {
                dueAtUtc = parsedDue;
            }
        }

        return ModelState.IsValid;
    }

    private TaskFormViewModel BuildEditModel(Services.TaskFlowApi.Models.TaskResponse task, string etag) => new()
    {
        ProjectId = task.ProjectId,
        TaskId = task.Id,
        Title = task.Title,
        Description = task.Description ?? string.Empty,
        DueAtLocal = UiText.LocalTimeInput(task.DueAtUtc, _timeZone),
        ETag = etag,
    };
}
