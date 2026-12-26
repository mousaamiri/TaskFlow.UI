using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;

namespace TaskFlow.UI.ViewComponents;

public sealed record NavItem(string Label, string Href, string Key, bool Active);

public sealed class SidebarViewComponent(UserContext userContext, IHttpContextAccessor httpContextAccessor) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        await userContext.EnsureLoadedAsync(HttpContext.RequestAborted);
        var path = httpContextAccessor.HttpContext?.Request.Path.Value ?? "/";
        var items = new List<NavItem>();

        if (userContext.Has(PermissionCodes.TasksRead))
        {
            items.Add(new NavItem("کارهای من", "/tasks", "tasks", path.StartsWith("/tasks", StringComparison.OrdinalIgnoreCase)));
        }

        if (userContext.Has(PermissionCodes.ProjectsRead))
        {
            items.Add(new NavItem("پروژه‌ها", "/projects", "projects", path.StartsWith("/projects", StringComparison.OrdinalIgnoreCase)));
        }

        if (userContext.CanAccessAdmin)
        {
            items.Add(new NavItem("مدیریت", "/admin", "admin", path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)));
        }

        return View(items);
    }
}
