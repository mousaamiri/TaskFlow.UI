# TaskFlow UI

رابط وب فارسی (RTL) برای TaskFlow API. کاربر بدون دانش HTTP/Swagger/JSON از طریق صفحه‌ها و
فرم‌های ساده همهٔ عملیات مجاز API را انجام می‌دهد. معماری ساده و کامپوننت‌محور است:

```
مرورگر → ASP.NET Core MVC (Razor Views) → Typed HttpClient → TaskFlow API
```

- `.NET 10` (SDK `10.0.405`)، C#، Razor Views با رندر سمت سرور، بدون Node/CDN در زمان اجرا.
- الگوی **BFF**: مرورگر فقط کوکی نشست تصادفی و HttpOnly خود MVC را دارد؛ access/refresh token،
  کوکی‌های API، CSRF API و challengeها سمت سرور و جدا برای هر نشست نگه داشته می‌شوند.
- پوشش کامل **۵۰ عملیات کنترلری** نسخهٔ مرجع بک‌اند (Auth 17، Me 3، Projects 5، ProjectMembers 4،
  ProjectTasks 7، Admin 14). جزئیات: [`docs/api-coverage.md`](docs/api-coverage.md).

## ساختار پروژه

```
TaskFlow.UI.sln
src/TaskFlow.UI/            پروژهٔ وب MVC
  Controllers/              کنترلرهای نازک (Account, Tasks, Projects, ProjectTasks, Admin, Home)
  Views/                    Razor Views + Shared + ViewComponents
  ViewModels/               ViewModel فرم‌ها (جدا از DTOهای wire)
  ViewComponents/           منوی کناری و منوی حساب
  Services/TaskFlowApi/     ApiTransport + کلاینت‌های نوع‌دار (Auth, Me, Projects, Tasks, Members, Admin)
  Security/                 BffSession, BffSessionStore, SessionCookieService, UserContext, QrPayload
  TagHelpers/               StatusBadge, LocalTime
  wwwroot/                  CSS، JS ماژولار، jsQR محلی، فونت Vazirmatn
tests/TaskFlow.UI.Tests/    xUnit (قرارداد کلاینت‌ها، جریان‌ها، CSRF، ETag، QR)
scripts/                    fetch-backend و start-local (PowerShell و bash)
docs/api-coverage.md        نگاشت ۵۰ عملیات به رابط و تست
compose.yaml                حالت «API موجود» (فقط UI)
compose.full.yaml           حالت «محیط محلی کامل» (SQL + Mailpit + API + UI)
```

## پیش‌نیازها

- برای اجرای مستقیم: .NET SDK `10.0.405` (باند `10.0.4xx`).
- برای اجرای کانتینری: Docker با Compose v2.
- برای محیط محلی کامل: `git`، Docker Compose v2 و `openssl` (Git for Windows نسخهٔ خود را دارد).
- برای حالت «API موجود»: یک TaskFlow API در دسترس. **SQL Server، کلید JWT یا کلون بک‌اند برای UI لازم نیست.**

---

## الف) اتصال به TaskFlow API موجود

### ۱) اجرای مستقیم با `dotnet run`

```powershell
$env:TaskFlowApi__BaseUrl = "http://localhost:5025"   # یا https://localhost:7039
dotnet run --project src/TaskFlow.UI -c Release
```

سپس `https://localhost:xxxx` (پروفایل پیش‌فرض) را باز کنید. در این حالت `Ui__UseHttpsRedirection`
پیش‌فرض `true` است.

### ۲) اجرای کانتینری UI

```powershell
# در .env یا محیط:
#   TASKFLOW_API_BASE_URL=http://host.docker.internal:5025
docker compose --env-file .env up -d --build
```

رابط روی `http://127.0.0.1:5080` بالا می‌آید (فقط loopback).

> **تفاوت `localhost` در میزبان و کانتینر:** داخل کانتینر، `localhost` خودِ کانتینر است، نه میزبان.
> اگر API روی میزبان اجرا می‌شود، از `host.docker.internal` استفاده کنید (در `compose.yaml` با
> `extra_hosts` برای Linux هم تنظیم شده است). اگر API هم داخل Docker روی همان شبکه است، نام سرویس
> (مثلاً `http://api:8080`) را بدهید.

---

## ب) محیط محلی کامل با Git و Docker Compose

در Windows/PowerShell:

```powershell
pwsh -File scripts/start-local.ps1
```

در Linux/macOS:

```bash
bash scripts/start-local.sh
```

این اسکریپت:

1. بک‌اند TaskFlow را در کامیت مبنا (`4719b4b…`) در `.deps/TaskFlow` می‌گیرد (خارج از Git و build context).
   برای تغییر صریح نسخه: `TASKFLOW_REF=<commit>`؛ برای خواندن از checkout خودتان: `TASKFLOW_SOURCE=<path>`
   (فقط خواندنی؛ هیچ reset/clean/checkout روی آن انجام نمی‌شود).
2. در **اولین اجرا** رازها و گواهی‌ها را در `.secrets/` و `.env` (هر دو git-ignored) تولید می‌کند:
   رمز تصادفی SQL، جفت‌کلید RS256 برای JWT، CA محلی و گواهی‌های `api`/`ui`/`mailpit`. این رازها چاپ
   نمی‌شوند و در اجراهای بعدی بازتولید نمی‌شوند.
3. `compose.full.yaml` را بالا می‌آورد: SQL Server 2022، Mailpit (با STARTTLS)، TaskFlow API (از
   `Dockerfile` مخزن بک‌اند) و UI.

### آدرس‌ها

| سرویس | آدرس |
|---|---|
| رابط UI (HTTPS) | `https://localhost:8443` |
| Mailpit (مشاهدهٔ ایمیل) | `http://localhost:8025` |
| API | فقط در شبکهٔ داخلی (`https://api:8443`)؛ روی میزبان منتشر نشده |
| SQL Server | فقط در شبکهٔ داخلی (`sqlserver:1433`) |

### گواهی TLS و اعتماد به CA

- UI و API با گواهی‌های امضاشده توسط CA محلی `.secrets/certs/ca.crt` اجرا می‌شوند و UI با
  `SSL_CERT_FILE=/certs/ca.crt` به API اعتماد می‌کند (اعتبارسنجی TLS خاموش نیست).
- اسکریپت‌ها **CA را به سیستم شما اضافه نمی‌کنند**. برای نشست HTTPS تمیز، `.secrets/certs/ca.crt` را
  خودتان به trust store سیستم/مرورگر اضافه کنید، یا در مرورگر هشدار گواهی را بپذیرید (عملیات دستی).

### توقف و راه‌اندازی مجدد بدون حذف داده

```powershell
docker compose -f compose.full.yaml --env-file .env stop      # توقف
docker compose -f compose.full.yaml --env-file .env start     # ادامه
docker compose -f compose.full.yaml --env-file .env down      # حذف کانتینرها، حفظ volumeها
```

داده‌های SQL در volume `sql-data` و کلیدهای DataProtection هر برنامه در `api-keys`/`ui-keys` پایدار
می‌مانند. از `down -v` استفاده نکنید مگر بخواهید داده‌ها را پاک کنید.

### راهنمای اولین استفاده (بدون حساب از پیش‌ساخته)

1. رابط را باز کنید و از «ساخت حساب» ثبت‌نام کنید (`email, displayName, department, password`).
2. ایمیل تأیید را در Mailpit (`http://localhost:8025`) ببینید و توکن را در صفحهٔ «تأیید ایمیل» وارد کنید.
3. برای ساخت نخستین مدیر، **یک‌بار و آگاهانه** CLI بک‌اند را اجرا کنید:

   ```powershell
   docker compose -f compose.full.yaml exec api dotnet TaskFlow.API.dll --bootstrap-superadmin <verified-email>
   ```

4. دوباره وارد شوید؛ برای حساب‌های ممتاز، ثبت اجباری 2FA (`requiresEnrollment`) اجرا می‌شود: QR را با
   اپ Authenticator اسکن کنید و کد را وارد کنید.
5. مجوزهای لازم را از بخش «مدیریت» به نقش‌ها/کاربران بدهید.

> UI هیچ حساب مدیر، رمز ثابت، دورزدن تأیید ایمیل یا bootstrap خودکار نمی‌سازد. بازیابی اضطراری 2FA
> فقط در CLI عملیاتی بک‌اند (`--emergency-recovery-2fa`) است.

---

## اجرای تست‌ها و build

```powershell
dotnet restore TaskFlow.UI.sln
dotnet build TaskFlow.UI.sln -c Release
dotnet test TaskFlow.UI.sln -c Release
```

build و تست UI به سورس یا اجرای TaskFlow API نیاز ندارند (از handler آزمایشی HTTP استفاده می‌شود).

پوشش تست‌ها:

- قرارداد هر ۵۰ عملیات کلاینت (متد/مسیر/هدر/بدنه، CSRF، `If-Match`).
- سه شاخهٔ ورود (`authenticated`, `requiresTwoFactor`, `requiresEnrollment`) و نبود refresh روی خطا.
- CSRF هر دو لایه (MVC antiforgery و CSRF API) و رد POST بدون توکن.
- جداسازی دو نشست هم‌زمان (توکن/کوکی جدا).
- چرخش single-flight توکن refresh.
- logout، خطاها (problem+json، 429 با `Retry-After`، قطعی)، ETag و تعارض 412.
- اعتبارسنجی QR (`taskflow:user:<guid>`) و توقف دوربین/پاک‌سازی trackها در `qr-scanner.js`.
- جریان‌های MVC با `WebApplicationFactory` و API آزمایشی.

## خطایابی

| نشانه | علت احتمالی | راه‌حل |
|---|---|---|
| `/health/ready` مقدار `503` با `api:0` | API در دسترس نیست یا `TaskFlowApi__BaseUrl` غلط است | آدرس/پورت API را بررسی کنید؛ در کانتینر از `host.docker.internal` یا نام سرویس استفاده کنید |
| خطای TLS `UntrustedRoot`/`PartialChain` | CA محلی در trust store نیست | `.secrets/certs/ca.crt` را دستی trust کنید؛ اعتبارسنجی TLS را خاموش نکنید |
| API هنگام شروع خطای `JwtOptionsValidator` می‌دهد | نبود/نامعتبر بودن جفت‌کلید RS256 یا `ActiveKeyId` | `.env` را با `scripts/start-local` بسازید؛ `Jwt__SigningKeys__0__*` باید RS256 و ≥۲۰۴۸ بیت باشد |
| خطای اتصال SQL / `migration` | SQL Server هنوز آماده نیست | صبر کنید تا `healthcheck` سبز شود؛ در Development مهاجرت‌ها خودکار اعمال می‌شوند |
| ایمیل تأیید نمی‌رسد | SMTP یا STARTTLS | Mailpit در `http://localhost:8025`؛ `Smtp__Port=587` و `EnableSsl=true` (STARTTLS) مورد انتظار `AccountMail` است |
| پاسخ `429` | محدودیت نرخ مبتنی بر IP (۳۰ درخواست/دقیقه روی auth) | `Retry-After` را رعایت کنید؛ در BFF همهٔ کاربران یک IP دارند |
| `412`/`428` هنگام ویرایش | منبع پس از بازکردن فرم تغییر کرده | صفحه را تازه کنید؛ اطلاعات فرم حفظ می‌شود و بدون تأیید overwrite نمی‌شود |

## محدودیت‌های محیط توسعه

- **BFF تک‌نمونه‌ای:** `BffSessionStore` حافظه‌ای است. با restart برنامه نشست‌ها از دست می‌روند و بین
  چند replica به اشتراک گذاشته نمی‌شوند. برای تولید چندنمونه‌ای باید store توزیع‌شده (مثلاً Redis) و
  کلیدهای DataProtection مشترک استفاده شود.
- **کلیدهای DataProtection:** در حالت محلی در volume `ui-keys`/`api-keys` پایدار می‌شوند؛ بدون آن‌ها
  پس از restart کوکی‌های قبلی نامعتبر می‌شوند.
- **HTTPS/CA:** محیط Docker محلی از CA محلی استفاده می‌کند و trust دستی لازم است.
- **کامپوننت‌های محلی:** QRCoder 1.6.0 (مجوز MIT)، jsQR (Apache-2.0)، Vazirmatn (OFL) — همه محلی و
  بدون CDN.

## امنیت (خلاصه)

- کوکی نشست `HttpOnly, Secure (در HTTPS), SameSite=Lax`؛ شناسهٔ نشست پس از ورود می‌چرخد.
- هیچ توکنی در localStorage/sessionStorage/URL/HTML فرم عادی نیست.
- `SocketsHttpHandler` با `UseCookies=false` و `AllowAutoRedirect=false`؛ کوکی‌های API فقط در نشست
  همان کاربر و با تطبیق path/expiry نگه داشته می‌شوند؛ `Set-Cookie` API به مرورگر پاس داده نمی‌شود.
- refresh single-flight با قفل هر نشست؛ logout با refresh مسابقه نمی‌دهد.
- کدهای بازیابی فقط هنگام صدور در صفحهٔ `no-store` نمایش داده می‌شوند و در سرور ذخیره نمی‌شوند.
- CSP سخت‌گیرانه، `Permissions-Policy: camera=(self)`، `X-Frame-Options: DENY`، `no-store` برای
  صفحات حساس، Razor encoding و جلوگیری از open redirect.
- رمز/کد/کلید/کوکی/هدر Authorization لاگ نمی‌شود.
