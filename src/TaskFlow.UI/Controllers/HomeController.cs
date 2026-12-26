using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;

namespace TaskFlow.UI.Controllers;

public sealed class HomeController(UserContext userContext, ISessionAccessor sessionAccessor)
    : AppControllerBase(userContext, sessionAccessor)
{
    [HttpGet("/")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RedirectToAction("Login", "Account");
        }

        await UserContext.EnsureLoadedAsync(cancellationToken);
        if (!IsAuthenticated)
        {
            return SessionExpired();
        }

        if (UserContext.Has(PermissionCodes.TasksRead))
        {
            return RedirectToAction("Index", "Tasks");
        }

        if (UserContext.Has(PermissionCodes.ProjectsRead))
        {
            return RedirectToAction("Index", "Projects");
        }

        if (UserContext.CanAccessAdmin)
        {
            return RedirectToAction("Index", "Admin");
        }

        return View();
    }

    [HttpGet("/error")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Error() => View();
}
