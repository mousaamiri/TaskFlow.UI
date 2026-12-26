using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;
using TaskFlow.UI.ViewModels;

namespace TaskFlow.UI.Controllers;

[Route("tasks")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TasksController : AppControllerBase
{
    private readonly MeApiClient _me;

    public TasksController(UserContext userContext, ISessionAccessor sessionAccessor, MeApiClient me)
        : base(userContext, sessionAccessor)
    {
        _me = me;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(
        int offset = 0,
        int pageSize = 20,
        string? search = null,
        string? status = null,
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

        if (!UserContext.Has(PermissionCodes.TasksRead))
        {
            return BackWithError("به فهرست کارها دسترسی ندارید.", "Index", "Home");
        }

        offset = Math.Max(0, offset);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var normalizedStatus = UiText.TaskStatuses.Any(item => item.Value == status) ? status : null;
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var result = await _me.GetMyTasksAsync(offset, pageSize, normalizedSearch, normalizedStatus, cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Problem!.IsSessionExpired)
            {
                return SessionExpired();
            }

            TempData["Error"] = ApiProblemMessages.Describe(result.Problem);
            return View(new TasksIndexViewModel { Search = normalizedSearch, Status = normalizedStatus });
        }

        return View(new TasksIndexViewModel
        {
            Page = result.Value!,
            Search = normalizedSearch,
            Status = normalizedStatus,
        });
    }
}
