using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services.TaskFlowApi;

namespace TaskFlow.UI.Controllers;

public abstract class AppControllerBase(UserContext userContext, ISessionAccessor sessionAccessor) : Controller
{
    protected UserContext UserContext { get; } = userContext;

    protected ISessionAccessor SessionAccessor { get; } = sessionAccessor;

    protected bool IsAuthenticated => UserContext.IsAuthenticated;

    protected IActionResult RequireAuth(string? returnUrl = null)
    {
        TempData["Error"] = "برای مشاهدهٔ این صفحه ابتدا وارد شوید.";
        return RedirectToAction("Login", "Account", new { returnUrl = returnUrl ?? (Request.Path + Request.QueryString) });
    }

    protected IActionResult SessionExpired(string? returnUrl = null)
    {
        SessionAccessor.SignOut();
        TempData["Error"] = "نشست شما منقضی شده است. دوباره وارد شوید.";
        return RedirectToAction("Login", "Account", new { returnUrl = returnUrl ?? (Request.Path + Request.QueryString) });
    }

    protected IActionResult BackWithError(string message, string action, string controller, object? routeValues = null)
    {
        TempData["Error"] = message;
        return RedirectToAction(action, controller, routeValues);
    }

    protected IActionResult BackWithSuccess(string message, string action, string controller, object? routeValues = null)
    {
        TempData["Success"] = message;
        return RedirectToAction(action, controller, routeValues);
    }

    protected IActionResult NotFoundPage(string message)
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        ViewData["NotFoundMessage"] = message;
        return View("NotFound");
    }

    protected IActionResult HandleApiProblem(ApiProblem problem, string action, string controller, object? routeValues = null)
    {
        if (problem.IsSessionExpired || problem.Code is "auth.unauthorized")
        {
            return SessionExpired();
        }

        return BackWithError(ApiProblemMessages.Describe(problem), action, controller, routeValues);
    }
}
