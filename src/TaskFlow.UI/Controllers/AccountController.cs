using Microsoft.AspNetCore.Mvc;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services;
using TaskFlow.UI.Services.TaskFlowApi;
using TaskFlow.UI.Services.TaskFlowApi.Models;
using TaskFlow.UI.ViewModels;

namespace TaskFlow.UI.Controllers;

[Route("account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController : AppControllerBase
{
    private readonly AuthApiClient _auth;
    private readonly MeApiClient _me;
    private readonly BffSessionStore _store;
    private readonly QrCodeService _qr;

    public AccountController(
        UserContext userContext,
        ISessionAccessor sessionAccessor,
        AuthApiClient auth,
        MeApiClient me,
        BffSessionStore store,
        QrCodeService qr)
        : base(userContext, sessionAccessor)
    {
        _auth = auth;
        _me = me;
        _store = store;
        _qr = qr;
    }

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (IsAuthenticated)
        {
            return RedirectToAction("Index", "Home");
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Email) || string.IsNullOrEmpty(model.Password))
        {
            ModelState.AddModelError(string.Empty, "ایمیل و رمز عبور را وارد کنید.");
            return View(model);
        }

        var outcome = await _auth.LoginAsync(model.Email.Trim(), model.Password, cancellationToken);
        switch (outcome.Kind)
        {
            case LoginOutcomeKind.Authenticated:
                return await CompleteSignInAsync(model.ReturnUrl, cancellationToken);
            case LoginOutcomeKind.RequiresTwoFactor:
                return RedirectToAction(nameof(TwoFactor));
            case LoginOutcomeKind.RequiresEnrollment:
                return RedirectToAction(nameof(Enroll));
            default:
                ModelState.AddModelError(string.Empty, DescribeLoginFailure(outcome.Problem!));
                model.Password = string.Empty;
                return View(model);
        }
    }

    [HttpGet("two-factor")]
    public IActionResult TwoFactor()
    {
        var pending = SessionAccessor.Current?.PendingChallenge;
        if (pending is null || pending.Kind != PendingChallengeKind.TwoFactor)
        {
            TempData["Error"] = "چالش ورود دومرحله‌ای معتبر نیست. دوباره وارد شوید.";
            return RedirectToAction(nameof(Login));
        }

        if (pending.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            SessionAccessor.Current!.ClearPendingChallenge();
            TempData["Error"] = "مهلت چالش ورود دومرحله‌ای تمام شده است. دوباره وارد شوید.";
            return RedirectToAction(nameof(Login));
        }

        return View(new TwoFactorViewModel { ExpiresAtUtc = pending.ExpiresAtUtc });
    }

    [HttpPost("two-factor")]
    public async Task<IActionResult> TwoFactor(TwoFactorViewModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Code))
        {
            ModelState.AddModelError(nameof(model.Code), "کد Authenticator یا کد بازیابی را وارد کنید.");
            model.ExpiresAtUtc = SessionAccessor.Current?.PendingChallenge?.ExpiresAtUtc;
            return View(model);
        }

        var outcome = await _auth.CompleteTwoFactorAsync(model.Code.Trim(), cancellationToken);
        if (outcome.Kind == LoginOutcomeKind.Authenticated)
        {
            return await CompleteSignInAsync(null, cancellationToken);
        }

        if (outcome.Problem?.Code is "challenge.expired" or "challenge.missing")
        {
            TempData["Error"] = "مهلت چالش ورود دومرحله‌ای تمام شده است. دوباره وارد شوید.";
            return RedirectToAction(nameof(Login));
        }

        ModelState.AddModelError(
            string.Empty,
            outcome.Problem?.Status == 401
                ? "کد واردشده نادرست یا منقضی است. دوباره تلاش کنید."
                : ApiProblemMessages.Describe(outcome.Problem!));
        model.Code = string.Empty;
        model.ExpiresAtUtc = SessionAccessor.Current?.PendingChallenge?.ExpiresAtUtc;
        return View(model);
    }

    [HttpGet("enroll")]
    public IActionResult Enroll()
    {
        var pending = SessionAccessor.Current?.PendingChallenge;
        if (pending is null || pending.Kind != PendingChallengeKind.Enrollment)
        {
            TempData["Error"] = "چالش ثبت اجباری ورود دومرحله‌ای معتبر نیست. دوباره وارد شوید.";
            return RedirectToAction(nameof(Login));
        }

        if (pending.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            SessionAccessor.Current!.ClearPendingChallenge();
            TempData["Error"] = "مهلت ثبت ورود دومرحله‌ای تمام شده است. دوباره وارد شوید.";
            return RedirectToAction(nameof(Login));
        }

        return View(new EnrollViewModel { ExpiresAtUtc = pending.ExpiresAtUtc });
    }

    [HttpPost("enroll/begin")]
    public async Task<IActionResult> EnrollBegin(EnrollViewModel model, CancellationToken cancellationToken)
    {
        var authorization = string.IsNullOrWhiteSpace(model.RecoveryAuthorization)
            ? null
            : model.RecoveryAuthorization.Trim();
        var result = await _auth.BeginEnrollmentAsync(authorization, cancellationToken);
        if (!result.IsSuccess)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Problem?.Code == "auth.denied"
                    ? "شروع ثبت انجام نشد. اگر کد مجوز بازیابی لازم است آن را وارد کنید یا دوباره وارد شوید."
                    : ApiProblemMessages.Describe(result.Problem!));
            model.ExpiresAtUtc = SessionAccessor.Current?.PendingChallenge?.ExpiresAtUtc;
            return View("Enroll", model);
        }

        return RedirectToAction(nameof(EnrollConfirm));
    }

    [HttpGet("enroll/confirm")]
    public IActionResult EnrollConfirm()
    {
        var session = SessionAccessor.Current;
        var setup = session?.PendingEnrollment;
        if (setup is null)
        {
            TempData["Error"] = "ابتدا مرحلهٔ شروع ثبت را انجام دهید.";
            return RedirectToAction(nameof(Enroll));
        }

        return View(new EnrollConfirmViewModel
        {
            SharedKey = setup.SharedKey,
            AuthenticatorUri = setup.AuthenticatorUri,
            QrDataUri = _qr.ToPngDataUri(setup.AuthenticatorUri),
            ExpiresAtUtc = session!.PendingChallenge?.ExpiresAtUtc,
        });
    }

    [HttpPost("enroll/confirm")]
    public async Task<IActionResult> EnrollConfirm(EnrollConfirmViewModel model, CancellationToken cancellationToken)
    {
        var session = SessionAccessor.Current;
        var setup = session?.PendingEnrollment;
        if (setup is null)
        {
            TempData["Error"] = "ابتدا مرحلهٔ شروع ثبت را انجام دهید.";
            return RedirectToAction(nameof(Enroll));
        }

        if (string.IsNullOrWhiteSpace(model.Code))
        {
            ModelState.AddModelError(nameof(model.Code), "کد ۶ رقمی Authenticator را وارد کنید.");
            return View(RebuildEnrollConfirm(setup, model.Code));
        }

        var result = await _auth.ConfirmEnrollmentAsync(model.Code.Trim(), cancellationToken);
        if (!result.IsSuccess)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Problem?.Status == 401
                    ? "کد واردشده نادرست است. کد تازهٔ برنامهٔ Authenticator را وارد کنید."
                    : ApiProblemMessages.Describe(result.Problem!));
            return View(RebuildEnrollConfirm(setup, string.Empty));
        }

        return await CompleteSignInAsync(null, cancellationToken, showRecoveryCodes: true);
    }

    [HttpGet("register")]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken cancellationToken)
    {
        var errors = ValidateRegistration(model);
        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(model);
        }

        var result = await _auth.RegisterAsync(
            model.Email.Trim(),
            model.DisplayName.Trim(),
            string.IsNullOrWhiteSpace(model.Department) ? null : model.Department.Trim(),
            model.Password,
            cancellationToken);

        if (!result.IsSuccess)
        {
            ModelState.AddModelError(string.Empty, DescribeRegistrationFailure(result.Problem!));
            model.Password = string.Empty;
            return View(model);
        }

        TempData["Success"] = "درخواست ثبت‌نام دریافت شد. اگر اطلاعات معتبر باشد، پیام تأیید ایمیل ارسال می‌شود.";
        return RedirectToAction(nameof(ConfirmEmail), new { email = model.Email.Trim() });
    }

    [HttpGet("confirm-email")]
    public IActionResult ConfirmEmail(string? email = null, string? token = null) =>
        View(new ConfirmEmailViewModel { Email = email ?? string.Empty, Token = token ?? string.Empty });

    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailViewModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Email) || string.IsNullOrWhiteSpace(model.Token))
        {
            ModelState.AddModelError(string.Empty, "ایمیل و توکن تأیید را وارد کنید.");
            return View(model);
        }

        var result = await _auth.ConfirmEmailAsync(model.Email.Trim(), model.Token.Trim(), cancellationToken);
        if (!result.IsSuccess)
        {
            ModelState.AddModelError(string.Empty, "ایمیل یا توکن تأیید معتبر نیست.");
            return View(model);
        }

        TempData["Success"] = "ایمیل تأیید شد. اکنون می‌توانید وارد شوید.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmation(string email, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["Error"] = "ایمیل را وارد کنید.";
            return RedirectToAction(nameof(ConfirmEmail));
        }

        await _auth.ResendConfirmationAsync(email.Trim(), cancellationToken);
        TempData["Success"] = "اگر حسابی با این ایمیل وجود داشته باشد، پیام تأیید دوباره ارسال می‌شود.";
        return RedirectToAction(nameof(ConfirmEmail), new { email = email.Trim() });
    }

    [HttpGet("forgot-password")]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Email))
        {
            ModelState.AddModelError(nameof(model.Email), "ایمیل را وارد کنید.");
            return View(model);
        }

        await _auth.ForgotPasswordAsync(model.Email.Trim(), cancellationToken);
        TempData["Success"] = "اگر حسابی با این ایمیل وجود داشته باشد، پیام بازنشانی رمز ارسال می‌شود.";
        return RedirectToAction(nameof(ResetPassword), new { email = model.Email.Trim() });
    }

    [HttpGet("reset-password")]
    public IActionResult ResetPassword(string? email = null, string? token = null) =>
        View(new ResetPasswordViewModel { Email = email ?? string.Empty, Token = token ?? string.Empty });

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Email) || string.IsNullOrWhiteSpace(model.Token))
        {
            ModelState.AddModelError(string.Empty, "ایمیل و توکن بازنشانی را وارد کنید.");
            return View(model);
        }

        if (model.NewPassword.Length is < 12 or > 256)
        {
            ModelState.AddModelError(nameof(model.NewPassword), "رمز عبور جدید باید بین ۱۲ تا ۲۵۶ نویسه باشد.");
            return View(model);
        }

        var result = await _auth.ResetPasswordAsync(
            model.Email.Trim(), model.Token.Trim(), model.NewPassword, cancellationToken);
        if (!result.IsSuccess)
        {
            ModelState.AddModelError(string.Empty, "ایمیل، توکن یا رمز عبور جدید معتبر نیست.");
            return View(model);
        }

        TempData["Success"] = "رمز عبور بازنشانی شد. با رمز جدید وارد شوید.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet("")]
    public async Task<IActionResult> Profile(CancellationToken cancellationToken)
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

        var session = SessionAccessor.Current!;
        var userId = session.UserId ?? Guid.Empty;
        var payload = QrPayload.ForUser(userId);
        var me = new MeResponse(userId, session.UserName, true, session.Roles, session.Claims);
        return View(new AccountViewModel
        {
            Me = me,
            Permissions = session.Permissions,
            QrPayload = payload,
            QrDataUri = _qr.ToPngDataUri(payload),
        });
    }

    [HttpPost("security/setup")]
    public async Task<IActionResult> BeginSetup(string password, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        if (string.IsNullOrEmpty(password))
        {
            return BackWithError("برای شروع ثبت ورود دومرحله‌ای، رمز عبور فعلی را وارد کنید.", nameof(Profile), "Account");
        }

        var result = await _auth.BeginSetupAsync(password, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleApiProblem(result.Problem!, nameof(Profile), "Account");
        }

        return RedirectToAction(nameof(SetupTwoFactor));
    }

    [HttpGet("security/setup")]
    public IActionResult SetupTwoFactor()
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        var setup = SessionAccessor.Current?.PendingSetup;
        if (setup is null)
        {
            TempData["Error"] = "ابتدا مرحلهٔ شروع ثبت را انجام دهید.";
            return RedirectToAction(nameof(Profile));
        }

        return View(BuildSetupViewModel(setup));
    }

    [HttpPost("security/setup/confirm")]
    public async Task<IActionResult> ConfirmSetup(SetupTwoFactorViewModel model, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        var setup = SessionAccessor.Current?.PendingSetup;
        if (setup is null)
        {
            TempData["Error"] = "ابتدا مرحلهٔ شروع ثبت را انجام دهید.";
            return RedirectToAction(nameof(Profile));
        }

        if (string.IsNullOrEmpty(model.Password) || string.IsNullOrWhiteSpace(model.Code))
        {
            ModelState.AddModelError(string.Empty, "رمز عبور و کد Authenticator را وارد کنید.");
            return View("SetupTwoFactor", RebuildSetup(setup, model));
        }

        var result = await _auth.ConfirmSetupAsync(model.Password, model.Code.Trim(), cancellationToken);
        if (!result.IsSuccess)
        {
            ModelState.AddModelError(
                string.Empty,
                result.Problem?.Status == 401
                    ? "رمز عبور یا کد واردشده نادرست است."
                    : ApiProblemMessages.Describe(result.Problem!));
            model.Code = string.Empty;
            model.Password = string.Empty;
            return View("SetupTwoFactor", RebuildSetup(setup, model));
        }

        return RedirectToAction(nameof(RecoveryCodes));
    }

    [HttpPost("security/recovery-codes/regenerate")]
    public async Task<IActionResult> RegenerateRecoveryCodes(string password, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        if (string.IsNullOrEmpty(password))
        {
            return BackWithError("برای بازتولید کدهای بازیابی، رمز عبور فعلی را وارد کنید.", nameof(Profile), "Account");
        }

        var result = await _auth.RegenerateRecoveryCodesAsync(password, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleApiProblem(result.Problem!, nameof(Profile), "Account");
        }

        return RedirectToAction(nameof(RecoveryCodes));
    }

    [HttpPost("security/disable")]
    public async Task<IActionResult> DisableTwoFactor(string password, string code, CancellationToken cancellationToken)
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(code))
        {
            return BackWithError("برای خاموش‌کردن ورود دومرحله‌ای، رمز عبور و کد Authenticator را وارد کنید.", nameof(Profile), "Account");
        }

        var result = await _auth.DisableTwoFactorAsync(password, code.Trim(), cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleApiProblem(result.Problem!, nameof(Profile), "Account");
        }

        return BackWithSuccess("ورود دومرحله‌ای خاموش شد.", nameof(Profile), "Account");
    }

    [HttpGet("recovery-codes")]
    public IActionResult RecoveryCodes()
    {
        if (!IsAuthenticated)
        {
            return RequireAuth();
        }

        var codes = SessionAccessor.Current?.TakePendingRecoveryCodes();
        if (codes is null || codes.Count == 0)
        {
            TempData["Error"] = "کد بازیابی برای نمایش وجود ندارد.";
            return RedirectToAction(nameof(Profile));
        }

        Response.Headers.CacheControl = "no-store";
        return View(new RecoveryCodesViewModel { Codes = codes });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var result = await _auth.LogoutAsync(cancellationToken);
        SessionAccessor.SignOut();
        if (result.IsSuccess)
        {
            TempData["Success"] = "از حساب خارج شدید.";
        }
        else
        {
            TempData["Error"] = "خروج محلی انجام شد، اما لغو نشست در سرور تأیید نشد: "
                + ApiProblemMessages.Describe(result.Problem!);
        }

        return RedirectToAction(nameof(Login));
    }

    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        var result = await _auth.LogoutAllAsync(cancellationToken);
        SessionAccessor.SignOut();
        if (result.IsSuccess)
        {
            TempData["Success"] = "از همهٔ نشست‌ها خارج شدید.";
        }
        else
        {
            TempData["Error"] = "خروج محلی انجام شد، اما لغو همهٔ نشست‌ها در سرور تأیید نشد: "
                + ApiProblemMessages.Describe(result.Problem!);
        }

        return RedirectToAction(nameof(Login));
    }

    private async Task<IActionResult> CompleteSignInAsync(
        string? returnUrl, CancellationToken cancellationToken, bool showRecoveryCodes = false)
    {
        var rotated = _store.Rotate(SessionAccessor.Current?.Id);
        SessionAccessor.SignIn(rotated);
        await _me.RefreshProfileAsync(cancellationToken);
        if (string.IsNullOrEmpty(rotated.AccessToken))
        {
            SessionAccessor.SignOut();
            TempData["Error"] = "ورود کامل نشد. دوباره تلاش کنید.";
            return RedirectToAction(nameof(Login));
        }

        if (showRecoveryCodes)
        {
            return RedirectToAction(nameof(RecoveryCodes));
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Home");
    }

    private EnrollConfirmViewModel RebuildEnrollConfirm(TwoFactorSetupState setup, string code) => new()
    {
        SharedKey = setup.SharedKey,
        AuthenticatorUri = setup.AuthenticatorUri,
        QrDataUri = _qr.ToPngDataUri(setup.AuthenticatorUri),
        Code = code,
        ExpiresAtUtc = SessionAccessor.Current?.PendingChallenge?.ExpiresAtUtc,
    };

    private SetupTwoFactorViewModel BuildSetupViewModel(TwoFactorSetupState setup) => new()
    {
        SharedKey = setup.SharedKey,
        AuthenticatorUri = setup.AuthenticatorUri,
        QrDataUri = _qr.ToPngDataUri(setup.AuthenticatorUri),
    };

    private SetupTwoFactorViewModel RebuildSetup(TwoFactorSetupState setup, SetupTwoFactorViewModel model) => new()
    {
        SharedKey = setup.SharedKey,
        AuthenticatorUri = setup.AuthenticatorUri,
        QrDataUri = _qr.ToPngDataUri(setup.AuthenticatorUri),
        Password = model.Password,
        Code = model.Code,
    };

    private static List<string> ValidateRegistration(RegisterViewModel model)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(model.Email) || !model.Email.Contains('@') || model.Email.Length > 256)
        {
            errors.Add("ایمیل معتبر وارد کنید (حداکثر ۲۵۶ نویسه).");
        }

        if (string.IsNullOrWhiteSpace(model.DisplayName) || model.DisplayName.Trim().Length > 100)
        {
            errors.Add("نام نمایشی الزامی است و حداکثر ۱۰۰ نویسه است.");
        }

        if ((model.Department ?? string.Empty).Trim().Length > 100)
        {
            errors.Add("واحد سازمانی حداکثر ۱۰۰ نویسه است.");
        }

        if (model.Password.Length is < 12 or > 256)
        {
            errors.Add("رمز عبور باید بین ۱۲ تا ۲۵۶ نویسه باشد.");
        }

        return errors;
    }

    private static string DescribeLoginFailure(ApiProblem problem) => problem.Status switch
    {
        401 => "ایمیل یا رمز عبور نادرست است.",
        429 => ApiProblemMessages.Describe(problem),
        400 => "ایمیل یا رمز عبور با قوانین فرم سازگار نیست.",
        _ => ApiProblemMessages.Describe(problem),
    };

    private static string DescribeRegistrationFailure(ApiProblem problem) => problem.Status switch
    {
        429 => ApiProblemMessages.Describe(problem),
        _ => "ثبت‌نام انجام نشد. اطلاعات واردشده را بررسی کنید.",
    };
}
