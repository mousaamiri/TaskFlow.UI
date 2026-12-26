using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;

namespace TaskFlow.UI.ViewComponents;

public sealed record AccountMenuModel(string DisplayName, string? UserId, bool IsAuthenticated);

public sealed class AccountMenuViewComponent(UserContext userContext) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        await userContext.EnsureLoadedAsync(HttpContext.RequestAborted);
        var model = new AccountMenuModel(
            string.IsNullOrWhiteSpace(userContext.UserName) ? "کاربر" : userContext.UserName!,
            userContext.UserId?.ToString("D"),
            userContext.IsAuthenticated);
        return View(model);
    }
}
