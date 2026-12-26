namespace TaskFlow.UI.Services.TaskFlowApi;

/// <summary>Normalized, UI-safe description of a failed TaskFlow API call.</summary>
public sealed record ApiProblem(
    int Status,
    string? Code,
    string? Detail,
    string? TraceId,
    IReadOnlyDictionary<string, string[]> Errors,
    TimeSpan? RetryAfter)
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

    public bool IsTransportFailure => Status == 0;
    public bool IsUnauthorized => Status == 401;
    public bool IsForbidden => Status == 403;
    public bool IsNotFound => Status == 404;
    public bool IsConflict => Status == 409;
    public bool IsPreconditionFailed => Status == 412;
    public bool IsPreconditionRequired => Status == 428;
    public bool IsRateLimited => Status == 429;
    public bool IsSessionExpired => Status == 401 && Code is "auth.unauthorized" or "session.expired";

    public static ApiProblem Transport() => new(0, "transport.error", null, null, NoErrors, null);

    public static ApiProblem SessionExpired() =>
        new(401, "session.expired", "The UI session has expired.", null, NoErrors, null);
}

/// <summary>Maps stable API codes and HTTP statuses to short Persian messages shown to end users.</summary>
public static class ApiProblemMessages
{
    public static string Describe(ApiProblem problem)
    {
        if (problem.IsTransportFailure)
        {
            return "سرویس TaskFlow در دسترس نیست یا پاسخ نداد. کمی بعد دوباره تلاش کنید.";
        }

        if (problem.IsRateLimited)
        {
            return problem.RetryAfter is { TotalSeconds: > 0 } wait
                ? $"تعداد درخواست‌ها زیاد است. حدود {Math.Ceiling(wait.TotalSeconds)} ثانیه صبر کنید و دوباره تلاش کنید."
                : "تعداد درخواست‌ها زیاد است. کمی بعد دوباره تلاش کنید.";
        }

        if (problem.Code is not null && TryCode(problem.Code, out var byCode))
        {
            return byCode;
        }

        return problem.Status switch
        {
            400 => "اطلاعات واردشده معتبر نیست. فیلدها را بررسی کنید.",
            401 => "نشست شما معتبر نیست یا منقضی شده است. دوباره وارد شوید.",
            403 => "اجازهٔ انجام این عملیات را ندارید.",
            404 => "مورد درخواستی پیدا نشد یا به آن دسترسی ندارید.",
            409 => "این عملیات با وضعیت فعلی منبع تعارض دارد.",
            412 => "منبع پس از بازکردن فرم توسط کاربر دیگری تغییر کرده است.",
            428 => "نسخهٔ منبع برای این ویرایش ارسال نشده است. صفحه را تازه کنید.",
            429 => "تعداد درخواست‌ها زیاد است. کمی بعد دوباره تلاش کنید.",
            >= 500 => "خطای داخلی سرویس رخ داد. کمی بعد دوباره تلاش کنید.",
            _ => "درخواست ناموفق بود.",
        };
    }

    private static bool TryCode(string code, out string message)
    {
        message = code switch
        {
            "auth.invalid_request" => "اطلاعات واردشده معتبر نیست. فیلدها را بررسی کنید.",
            "auth.denied" => "اطلاعات یا کد واردشده نادرست است.",
            "auth.unauthorized" => "نشست شما معتبر نیست یا منقضی شده است. دوباره وارد شوید.",
            "twofactor.mandatory" => "برای این حساب ورود دومرحله‌ای اجباری است و قابل خاموش‌کردن نیست.",
            "twofactor.already_enabled" => "ورود دومرحله‌ای از قبل فعال است.",
            "twofactor.not_enabled" => "ورود دومرحله‌ای برای این حساب فعال نیست.",
            "privileged.step_up_required" => "این عملیات نیازمند نشستی است که با ورود دومرحله‌ای تأیید شده باشد.",
            "resource.forbidden" => "برای این منبع اجازهٔ لازم را ندارید.",
            "project.not_found" => "پروژه پیدا نشد یا به آن دسترسی ندارید.",
            "task.not_found" => "کار پیدا نشد یا به آن دسترسی ندارید.",
            "member.not_found" => "عضویت پیدا نشد.",
            "project.name.empty" => "نام پروژه نمی‌تواند خالی باشد.",
            "project.name.too_long" => "نام پروژه حداکثر ۱۵۰ نویسه است.",
            "task.title.empty" => "عنوان کار نمی‌تواند خالی باشد.",
            "task.title.too_long" => "عنوان کار حداکثر ۲۰۰ نویسه است.",
            "task.description.too_long" => "توضیح کار حداکثر ۴۰۰۰ نویسه است.",
            "task.update.done" => "کار انجام‌شده قابل ویرایش نیست؛ ابتدا آن را بازگشایی کنید.",
            "task.assign.done" => "کار انجام‌شده قابل تخصیص نیست؛ ابتدا آن را بازگشایی کنید.",
            "task.status.transition_invalid" => "این تغییر وضعیت مجاز نیست. مسیر عادی: برای انجام ← در حال انجام ← انجام‌شده.",
            "task.status.reopen_required" => "برای برگرداندن کار انجام‌شده به «برای انجام» از بازگشایی با دلیل استفاده کنید.",
            "task.reopen.not_done" => "فقط کار انجام‌شده قابل بازگشایی است.",
            "task.reopen.reason_required" => "دلیل بازگشایی الزامی است.",
            "task.reopen.reason_too_long" => "دلیل بازگشایی حداکثر ۵۰۰ نویسه است.",
            "task.due_at.not_utc" => "زمان سررسید باید به UTC ارسال شود.",
            "task.assignee.empty" => "شناسهٔ مسئول نامعتبر است.",
            "grant.permission.required" => "کد مجوز الزامی است.",
            "grant.reason.required" => "دلیل اعطای موقت الزامی است.",
            "grant.reason.too_long" => "دلیل اعطا حداکثر ۵۰۰ نویسه است.",
            "grant.expiry.required" => "زمان انقضای Grant الزامی است.",
            "request.if_match.invalid" => "هدر نسخه (If-Match) نامعتبر است. صفحه را تازه کنید.",
            "paging.offset.invalid" => "شمارهٔ صفحه نامعتبر است.",
            "paging.page_size.invalid" => "اندازهٔ صفحه نامعتبر است.",
            _ => string.Empty,
        };

        return message.Length > 0;
    }
}
