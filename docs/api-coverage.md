# پوشش قرارداد TaskFlow API در TaskFlow.UI

این سند هر عملیات کنترلری نسخهٔ مرجع بک‌اند را به صفحه/جریان رابط، کلاینت نوع‌دار، مدل‌ها،
مجوز، CSRF، ETag، خطا و شاهد تست نگاشت می‌کند.

## مبنای مقایسه

- مخزن مرجع: `https://github.com/mousaamiri/TaskFlow.git`
- کامیت مبنا: `4719b4bbe6a1cfff28fbd4e00d8bd1a8e9fb0df2` (در `.deps/TaskFlow` و خارج از Git/build رابط)
- شمارش خط مبنا: **۵۰ عملیات کنترلری** = Auth 17، Me 3، Projects 5، ProjectMembers 4، ProjectTasks 7، Admin 14
- نتیجهٔ تطبیق: **۵۰ از ۵۰ عملیات در UI پوشش داده شده‌اند؛ اختلافی با خط مبنا وجود ندارد.**
- مسیرهای زیرساختی (خارج از شمارش کنترلری): `GET /openapi/v1.json` (فقط Development؛ probe آمادگی UI)،
  و در خود UI: `GET /health/live` و `GET /health/ready`. در این کامیت بک‌اند مسیر `/health/live` یا
  `/health/ready` وجود ندارد، بنابراین آمادگی API با probe غیرمخرب `GET /openapi/v1.json` سنجیده می‌شود.

## قراردادهای مشترک

- **لایهٔ BFF:** مرورگر فقط با MVC هم‌مبدأ حرف می‌زند. توکن‌ها، کوکی‌های API، CSRF API و challengeها
  در `BffSession` سمت سرور می‌مانند. هیچ توکنی در localStorage/sessionStorage/URL/HTML فرم عادی نیست.
- **CSRF دو لایه:**
  - لایهٔ MVC: `AutoValidateAntiforgeryTokenAttribute` روی همهٔ POSTهای MVC (`__RequestVerificationToken`).
  - لایهٔ API: `GET /api/auth/csrf` جفت `csrfToken` + کوکی `__Secure-tf_csrf` را در نشست نگه می‌دارد؛
    هدر `X-CSRF-TOKEN` فقط برای `login`, `login/2fa`, `2fa/enroll/begin`, `2fa/enroll/confirm`,
    `refresh`, `logout` فرستاده می‌شود. برای درخواست‌های عادی CSRF دوباره گرفته نمی‌شود.
- **refresh:** داخلی و single-flight؛ در `refresh` و `logout` کوکی `__Secure-tf_refresh` نیز ارسال می‌شود.
  `logout-all` با Bearer است.
- **ETag:** از هدر `ETag` پاسخ GET (پروژه) یا فیلد `etag` ردیف (کار/عضو) گرفته می‌شود و با نقل‌قول در
  `If-Match` ارسال می‌شود: ویرایش/حذف پروژه، تغییرات کار (ویرایش/وضعیت/مسئول/بازگشایی)، تغییر
  مسئولیت/غیرفعال‌سازی/فعال‌سازی مجدد عضو، و فعال‌سازی مجدد عضو از طریق `POST members` با `If-Match`.
- **خطا:** `application/problem+json` (`code, traceId, errors, detail`) در `ApiProblem` نرمال و با
  `ApiProblemMessages.Describe` به پیام فارسی نگاشت می‌شود. 400/401/403/404/409/412/428/429/5xx/قطعی/تایم‌اوت
  تفکیک شده‌اند؛ 204 بدون خواندن JSON؛ 429 به `Retry-After` احترام می‌گذارد.
- **مجوز:** منو و کنترل‌ها با مجوزهای مؤثر (`/api/me/permissions`) و قواعد شناخته‌شده تنظیم می‌شوند؛
  تصمیم نهایی با API است و رد دسترسی/404 درست مدیریت می‌شود.

## Auth — ۱۷ عملیات

| # | متد و مسیر | جریان/صفحه | کلاینت | ورودی → خروجی | مجوز | CSRF | ETag | خطا | شاهد تست |
|---|---|---|---|---|---|---|---|---|---|
| 1 | `GET /api/auth/csrf` | همهٔ جریان‌های محافظت‌شده با CSRF (ورود، 2FA، ثبت اجباری، refresh، logout) | `ApiTransport.FetchCsrfAsync` | — → `CsrfTokenResponse{csrfToken}` + کوکی `__Secure-tf_csrf` | Anonymous | صادرکننده | — | 5xx/قطعی | `ApiTransportTests.Login_Authenticated_SendsCsrf_AndStoresTokens`, `ConcurrentRefresh_IsSingleFlight...` |
| 2 | `POST /api/auth/register` | `/account/register` | `AuthApiClient.RegisterAsync` | `RegisterRequest{email,displayName,department,password}` → 202 | Anonymous | — | — | 400/429/5xx | `ClientContractTests.Auth_AnonymousAccountEndpoints_Contract` |
| 3 | `POST /api/auth/login` | `/account/login` | `AuthApiClient.LoginAsync` | `{email,password}` → 200 یکی از `authenticated` / `requiresTwoFactor` / `requiresEnrollment` | Anonymous | ✔ | — | 400/401/403/429 | `ApiTransportTests.Login_Authenticated...`, `Login_RequiresTwoFactor...`, `Login_RequiresEnrollment...`, `Login_Forbidden_DoesNotAttemptRefresh`, `UiIntegrationTests.Login_*` |
| 4 | `POST /api/auth/login/2fa` | `/account/two-factor` | `AuthApiClient.CompleteTwoFactorAsync` | `{challengeToken,code}` → 200 `LoginResponse` | Anonymous | ✔ | — | 400/401 (کد اشتباه/انقضا) | `ApiTransportTests.Login_RequiresTwoFactor...`, `ClientContractTests.Auth_Enrollment...` |
| 5 | `POST /api/auth/2fa/enroll/begin` | `/account/enroll` → `/account/enroll/confirm` | `AuthApiClient.BeginEnrollmentAsync` | `{challengeToken,recoveryAuthorization?}` → `TwoFactorSetupResponse{sharedKey,authenticatorUri}` | Anonymous (challenge) | ✔ | — | 400/401 | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` |
| 6 | `POST /api/auth/2fa/enroll/confirm` | `/account/enroll/confirm` | `AuthApiClient.ConfirmEnrollmentAsync` | `{challengeToken,code}` → `TwoFactorEnrollmentResponse{accessToken,...,recoveryCodes}` | Anonymous (challenge) | ✔ | — | 400/401 | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` |
| 7 | `POST /api/auth/2fa/setup` | `/account` → `/account/security/setup` | `AuthApiClient.BeginSetupAsync` | `{password}` → `TwoFactorSetupResponse` | Bearer | — | — | 400/401/409 | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` |
| 8 | `POST /api/auth/2fa/confirm` | `/account/security/setup/confirm` | `AuthApiClient.ConfirmSetupAsync` | `{password,code}` → `RecoveryCodesResponse` | Bearer | — | — | 400/401/409 | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` |
| 9 | `POST /api/auth/2fa/recovery-codes/regenerate` | `/account` → `/account/recovery-codes` | `AuthApiClient.RegenerateRecoveryCodesAsync` | `{password}` → `RecoveryCodesResponse` | Bearer | — | — | 400/401/409 | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` |
| 10 | `POST /api/auth/2fa/disable` | `/account` (فرم خاموش‌کردن) | `AuthApiClient.DisableTwoFactorAsync` | `{password,code}` → 204 | Bearer | — | — | 400/401/403/409 | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` |
| 11 | `POST /api/auth/refresh` | داخلی (پیش از انقضا / 401 قابل تمدید) | `ApiTransport.TryRefreshAsync` | کوکی `__Secure-tf_refresh` → `LoginResponse` + چرخش کوکی | Anonymous + refresh cookie | ✔ | — | 400/401 | `ApiTransportTests.ConcurrentRefresh_IsSingleFlight_AndRotatesTokenOnce` |
| 12 | `POST /api/auth/logout` | `/account/logout` | `AuthApiClient.LogoutAsync` | کوکی refresh → 204 | Anonymous + refresh cookie | ✔ | — | 400 | `ApiTransportTests.Logout_SendsCsrfAndRefreshCookie_AndRevokesSession`, `UiIntegrationTests.PostLogout_WithoutAntiforgery_IsRejected` |
| 13 | `POST /api/auth/logout-all` | `/account` (خروج از همهٔ نشست‌ها) | `AuthApiClient.LogoutAllAsync` | — → 204 | Bearer | — | — | 401 | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` |
| 14 | `POST /api/auth/confirm-email` | `/account/confirm-email` | `AuthApiClient.ConfirmEmailAsync` | `{email,token}` → 204 | Anonymous | — | — | 400 | `ClientContractTests.Auth_AnonymousAccountEndpoints_Contract` |
| 15 | `POST /api/auth/resend-confirmation` | `/account/confirm-email` (ارسال مجدد) | `AuthApiClient.ResendConfirmationAsync` | `{email}` → 202 (پیام عمومی) | Anonymous | — | — | 429/5xx | `ClientContractTests.Auth_AnonymousAccountEndpoints_Contract` |
| 16 | `POST /api/auth/forgot-password` | `/account/forgot-password` | `AuthApiClient.ForgotPasswordAsync` | `{email}` → 202 (پیام عمومی) | Anonymous | — | — | 429/5xx | `ClientContractTests.Auth_AnonymousAccountEndpoints_Contract` |
| 17 | `POST /api/auth/reset-password` | `/account/reset-password` | `AuthApiClient.ResetPasswordAsync` | `{email,token,newPassword}` → 204 | Anonymous | — | — | 400 | `ClientContractTests.Auth_AnonymousAccountEndpoints_Contract` |

## Me — ۳ عملیات

| # | متد و مسیر | جریان/صفحه | کلاینت | ورودی → خروجی | مجوز | CSRF | ETag | خطا | شاهد تست |
|---|---|---|---|---|---|---|---|---|---|
| 18 | `GET /api/me` | پوسته (`UserContext`)، `/account` | `MeApiClient.GetMeAsync` | — → `MeResponse{userId,userName,isAuthenticated,roles,claims}` | Bearer | — | — | 401 | `ClientContractTests.Me_Endpoints_Contract`, `UiIntegrationTests.Login_Authenticated...` |
| 19 | `GET /api/me/permissions` | پوسته (`UserContext`)، منو/کنترل‌ها | `MeApiClient.GetPermissionsAsync` | — → `MePermissionsResponse{permissions}` | Bearer | — | — | 401 | `ClientContractTests.Me_Endpoints_Contract` |
| 20 | `GET /api/me/tasks` | `/tasks` («کارهای من») | `MeApiClient.GetMyTasksAsync` | `offset,pageSize,search,status` → `PagedResult<TaskResponse>` | `Tasks.Read` | — | — | 401/403/400 | `ClientContractTests.Me_Endpoints_Contract`, `UiIntegrationTests.Login_Authenticated...`, `TwoClients_HaveIsolatedSessionsAndTokens` |

## Projects — ۵ عملیات

| # | متد و مسیر | جریان/صفحه | کلاینت | ورودی → خروجی | مجوز | CSRF | ETag | خطا | شاهد تست |
|---|---|---|---|---|---|---|---|---|---|
| 21 | `GET /api/projects` | `/projects` | `ProjectsApiClient.ListAsync` | `offset,pageSize,search` → `PagedResult<ProjectResponse>` | `Projects.Read` | — | — | 401/403 | `ClientContractTests.Projects_Endpoints_Contract` |
| 22 | `POST /api/projects` | `/projects/new` | `ProjectsApiClient.CreateAsync` | `{name,description}` → 201 `{id}` | `Projects.Create` | — | — | 400/403 | `ClientContractTests.Projects_Endpoints_Contract` |
| 23 | `GET /api/projects/{id}` | `/projects/{id}` | `ProjectsApiClient.GetAsync` | — → `ProjectResponse` + هدر `ETag` | `Projects.Read` | — | مبدأ ETag | 401/403/404 | `ClientContractTests.Projects_Endpoints_Contract` |
| 24 | `PUT /api/projects/{id}` | `/projects/{id}/edit` | `ProjectsApiClient.UpdateAsync` | `{name,description}` + `If-Match` → 204 | `Projects.Update` | — | ✔ | 400/403/404/412/428 | `ApiTransportTests.UpdateProject_SendsQuotedIfMatch_AndMaps412`, `ClientContractTests.Projects_Endpoints_Contract` |
| 25 | `DELETE /api/projects/{id}` | `/projects/{id}` (تأیید حذف) | `ProjectsApiClient.DeleteAsync` | `If-Match` → 204 | `Projects.Delete` | — | ✔ | 403/404/412/428 | `ClientContractTests.Projects_Endpoints_Contract` |

## ProjectMembers — ۴ عملیات

| # | متد و مسیر | جریان/صفحه | کلاینت | ورودی → خروجی | مجوز | CSRF | ETag | خطا | شاهد تست |
|---|---|---|---|---|---|---|---|---|---|
| 26 | `GET /api/projects/{projectId}/members` | تب «اعضا» در `/projects/{id}` | `MembersApiClient.ListAsync` | `offset,pageSize,isActive` → `PagedResult<ProjectMemberResponse>` | `Members.Manage` | — | — | 401/403/404 | `ClientContractTests.Members_Endpoints_Contract` |
| 27 | `POST /api/projects/{projectId}/members` | افزودن عضو / فعال‌سازی مجدد | `MembersApiClient.AddAsync` | `{userId,responsibility}` (+ `If-Match` در فعال‌سازی مجدد) → `{userId}` | `Members.Manage` | — | ✔ (فعال‌سازی مجدد) | 400/403/404/409/412 | `ClientContractTests.Members_Endpoints_Contract` |
| 28 | `PUT /api/projects/{projectId}/members/{userId}/role` | تغییر مسئولیت عضو | `MembersApiClient.ChangeRoleAsync` | `{responsibility}` + `If-Match` (etag عضویت) → 204 | `Members.Manage` | — | ✔ | 400/403/404/412/428 | `ClientContractTests.Members_Endpoints_Contract` |
| 29 | `DELETE /api/projects/{projectId}/members/{userId}` | غیرفعال‌سازی عضو | `MembersApiClient.DeactivateAsync` | `If-Match` (etag عضویت) → 204 | `Members.Manage` | — | ✔ | 403/404/412/428 | `ClientContractTests.Members_Endpoints_Contract` |

## ProjectTasks — ۷ عملیات

| # | متد و مسیر | جریان/صفحه | کلاینت | ورودی → خروجی | مجوز | CSRF | ETag | خطا | شاهد تست |
|---|---|---|---|---|---|---|---|---|---|
| 30 | `GET /api/projects/{projectId}/tasks` | تب «کارها» در `/projects/{id}` | `TasksApiClient.ListByProjectAsync` | `offset,pageSize,search,status` → `PagedResult<TaskResponse>` | `Tasks.Read` | — | — | 401/403/404 | `ClientContractTests.Tasks_Endpoints_Contract` |
| 31 | `POST /api/projects/{projectId}/tasks` | `/projects/{id}/tasks/new` | `TasksApiClient.CreateAsync` | `{title,description,assigneeId,dueAtUtc}` → 201 `{id}` | `Tasks.Create` | — | — | 400/403/404 | `ClientContractTests.Tasks_Endpoints_Contract` |
| 32 | `GET /api/projects/{projectId}/tasks/{taskId}` | `/projects/{id}/tasks/{taskId}` | `TasksApiClient.GetAsync` | — → `TaskResponse` (شامل `etag`) | `Tasks.Read` | — | مبدأ ETag | 401/403/404 | `ClientContractTests.Tasks_Endpoints_Contract` |
| 33 | `PUT /api/projects/{projectId}/tasks/{taskId}` | `/projects/{id}/tasks/{taskId}/edit` | `TasksApiClient.UpdateAsync` | `{title,description,dueAtUtc}` + `If-Match` → 204 | `Tasks.Update` | — | ✔ | 400/403/404/409/412/428 | `ClientContractTests.Tasks_Endpoints_Contract` |
| 34 | `PUT /api/projects/{projectId}/tasks/{taskId}/status` | دکمهٔ «شروع کار»/«تکمیل» در جزئیات کار | `TasksApiClient.ChangeStatusAsync` | `{status}` + `If-Match` → 204 | `Tasks.Update` | — | ✔ | 400/403/404/409/412/428 | `ApiTransportTests.TaskStatusChange_SendsIfMatch_AndMapsPreconditionFailed`, `UiIntegrationTests.TaskStatusChange_Conflict_ShowsPersianMessage`, `ClientContractTests.Tasks_Endpoints_Contract` |
| 35 | `PUT /api/projects/{projectId}/tasks/{taskId}/assignee` | تعیین/برداشتن مسئول در جزئیات کار | `TasksApiClient.AssignAsync` | `{assigneeId}` (یا `null`) + `If-Match` → 204 | `Tasks.Assign` | — | ✔ | 400/403/404/409/412/428 | `ClientContractTests.Tasks_Endpoints_Contract` |
| 36 | `POST /api/projects/{projectId}/tasks/{taskId}/reopen` | بازگشایی کار انجام‌شده با دلیل | `TasksApiClient.ReopenAsync` | `{reason}` + `If-Match` → 204 | `Tasks.Update` | — | ✔ | 400/403/404/409/412/428 | `ClientContractTests.Tasks_Endpoints_Contract` |

## Admin — ۱۴ عملیات

| # | متد و مسیر | جریان/صفحه | کلاینت | ورودی → خروجی | مجوز | CSRF | ETag | خطا | شاهد تست |
|---|---|---|---|---|---|---|---|---|---|
| 37 | `GET /api/admin/roles` | `/admin` | `AdminApiClient.ListRolesAsync` | — → `RoleResponse[]` | `Rbac.Read` | — | — | 401/403 | `ClientContractTests.Admin_Endpoints_Contract` |
| 38 | `GET /api/admin/permissions` | `/admin` | `AdminApiClient.ListPermissionsAsync` | — → `PermissionResponse[]` | `Rbac.Read` | — | — | 401/403 | `ClientContractTests.Admin_Endpoints_Contract` |
| 39 | `GET /api/admin/roles/{roleId}/permissions` | `/admin/roles/{roleId}` | `AdminApiClient.GetRolePermissionsAsync` | — → `RolePermissionsResponse` | `Rbac.Read` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 40 | `PUT /api/admin/roles/{roleId}/permissions/{code}` | `/admin/roles/{roleId}` (افزودن) | `AdminApiClient.AddRolePermissionAsync` | — → 204 | `RolePermissions.Manage` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 41 | `DELETE /api/admin/roles/{roleId}/permissions/{code}` | `/admin/roles/{roleId}` (برداشتن) | `AdminApiClient.RemoveRolePermissionAsync` | — → 204 | `RolePermissions.Manage` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 42 | `GET /api/admin/users/{userId}/roles` | `/admin/users/{userId}` | `AdminApiClient.GetUserRolesAsync` | — → `UserRolesResponse` | `Rbac.Read` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 43 | `GET /api/admin/users/{userId}/permissions` | `/admin/users/{userId}` | `AdminApiClient.GetUserPermissionsAsync` | — → `UserPermissionsResponse` | `Rbac.Read` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 44 | `PUT /api/admin/users/{userId}/roles/{roleId}` | `/admin/users/{userId}` (تخصیص نقش) | `AdminApiClient.AssignRoleAsync` | — → 204 | `Roles.Assign` / `Roles.AssignPrivileged` | — | — | 401/403/404/409 | `ClientContractTests.Admin_Endpoints_Contract` |
| 45 | `DELETE /api/admin/users/{userId}/roles/{roleId}` | `/admin/users/{userId}` (حذف نقش) | `AdminApiClient.RemoveRoleAsync` | — → 204 | `Roles.Assign` / `Roles.AssignPrivileged` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 46 | `GET /api/admin/users/{userId}/grants` | `/admin/users/{userId}` | `AdminApiClient.ListGrantsAsync` | — → `UserGrantsResponse` | `Rbac.Read` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 47 | `POST /api/admin/users/{userId}/grants` | `/admin/users/{userId}` (Grant موقت) | `AdminApiClient.CreateGrantAsync` | `{permissionCode,reason,expiresAtUtc}` → `GrantResponse` | `Grants.Manage` | — | — | 400/401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 48 | `DELETE /api/admin/users/{userId}/grants/{grantId}` | `/admin/users/{userId}` (لغو Grant) | `AdminApiClient.RevokeGrantAsync` | — → 204 | `Grants.Manage` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 49 | `POST /api/admin/users/{userId}/deactivate` | `/admin/users/{userId}` (غیرفعال‌سازی) | `AdminApiClient.DeactivateUserAsync` | — → 204 | `Users.Manage` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |
| 50 | `POST /api/admin/users/{userId}/reactivate` | `/admin/users/{userId}` (فعال‌سازی مجدد) | `AdminApiClient.ReactivateUserAsync` | — → 204 | `Users.Manage` | — | — | 401/403/404 | `ClientContractTests.Admin_Endpoints_Contract` |

## QR (دو کاربرد مشخص)

| کاربرد | صفحه | پیاده‌سازی | شاهد تست |
|---|---|---|---|
| QR راه‌اندازی Authenticator | `/account/enroll/confirm` و `/account/security/setup` | `QrCodeService.ToPngDataUri(authenticatorUri)` با QRCoder محلی (بدون سرویس آنلاین)؛ `sharedKey` نمایش کنترل‌شده برای ورود دستی | `ClientContractTests.Auth_EnrollmentAndTwoFactorSetup_Contract` (قرارداد `authenticatorUri`) |
| QR شناسهٔ من | `/account` («نمایش QR شناسهٔ من») | محتوا فقط `taskflow:user:<guid>` (`QrPayload.ForUser`) | `QrPayloadTests.ForUser_ProducesExactPayload` |
| اسکن QR شناسه | افزودن عضو، انتخاب مسئول، مدیریت کاربر (`data-qr-scan`) | `wwwroot/js/qr-scanner.js`: `getUserMedia` فقط پس از کلیک، دوربین پشت، `BarcodeDetector` + fallback محلی `jsQR`، توقف همهٔ trackها | `QrPayloadTests.TryParse_*`, `QrScannerAssetTests.*` |

## یادداشت‌های پوشش

- هیچ عملیات پشتیبانی‌شده‌ای دکمهٔ نمایشی، لینک مرده، TODO یا دادهٔ هاردکد ندارد.
- فهرست/جست‌وجوی عمومی کاربران در نسخهٔ مبنا وجود ندارد؛ ورودی «شناسهٔ کاربر» با paste و اسکن QR است.
- «کارهای من» برای مسیر جزئیات از هر دو شناسهٔ `projectId` و `taskId` استفاده می‌کند و برای هر ردیف
  درخواست جداگانه نمی‌زند.
- مسئولیت محلی عضو (`ProjectManager, TeamLeader, Employee, Viewer`) با نقش سراسری یکسان نیست.
