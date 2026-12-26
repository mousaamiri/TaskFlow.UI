# AGENTS.md — نگهداری TaskFlow.UI

راهنمای کوتاه برای هر تغییر در این مخزن UI.

## قواعد کلی

- این مخزن فقط **رابط** است. هیچ‌گاه کد Domain/Identity/دیتابیس بک‌اند را کپی نکنید، به Solution
  اضافه نکنید و `ProjectReference` به بک‌اند ندهید. UI فقط از طریق HTTP با API حرف می‌زند.
- `TaskFlow.UI.sln` ریشهٔ مخزن است؛ پوشهٔ تودرتوی اضافه نسازید. نام پروژه/namespace: `TaskFlow.UI`.
- `.deps/TaskFlow` فقط خواندنی است و از Git/build context خارج است. روی checkout کاربر
  reset/clean/checkout اجرا نکنید.
- build و تست UI نباید به سورس یا اجرای API وابسته باشد؛ در تست‌ها فقط handler آزمایشی HTTP مجاز است.

## معماری

- ASP.NET Core MVC روی `.NET 10`، Razor Views (`.cshtml`)، رندر سمت سرور. نه Razor Pages، نه Blazor، نه SPA.
- الگو: `Browser → MVC → Typed HttpClient → TaskFlow API`. View هرگز مستقیماً HTTP نمی‌زند.
- Controller نازک بماند؛ منطق اتصال در `Services/TaskFlowApi/*ApiClient` و `ApiTransport`.
- DTOهای wire (`Services/TaskFlowApi/Models`) را از ViewModel فرم‌ها (`ViewModels`) جدا نگه دارید.
- پراکسی عمومی با URL دلخواه، Repository یا CQRS اضافی نسازید.
- برای بخش‌های دارای رفتار/داده از ViewComponent (منو/حساب)، برای فرم/ردیف از Partial View و برای
  موارد تکراری مفید از Tag Helper استفاده کنید. هر عنصر کوچک را کلاس مستقل نکنید.

## امنیت (تغییرات را نشکنید)

- الگوی BFF: توکن‌ها/کوکی‌های API/CSRF API/challengeها فقط در `BffSession` سمت سرور. هیچ توکنی در
  localStorage/sessionStorage/URL/HTML فرم عادی نگذارید.
- `SocketsHttpHandler` باید `UseCookies=false` و `AllowAutoRedirect=false` بماند. هدر هر درخواست را
  مجزا بسازید؛ `CookieContainer` یا `DefaultRequestHeaders.Authorization` مشترک نسازید.
- دو لایه CSRF: MVC (`AutoValidateAntiforgeryTokenAttribute`) و API (`X-CSRF-TOKEN` + کوکی
  `__Secure-tf_csrf`). برای درخواست عادی CSRF دوباره نگیرید.
- refresh باید single-flight باشد (`BffSession.RefreshLock` + بازخوانی توکن پس از گرفتن قفل). روی
  ورود ناموفق/403/خطای 2FA refresh نکنید. درخواست تغییردهنده را کورکورانه تکرار نکنید.
- ETag: نسخه‌ای که کاربر هنگام بازکردن فرم دیده با نقل‌قول صحیح در `If-Match` برود. قبل از ثبت نسخهٔ
  تازه نگیرید (تعارض را پنهان می‌کند). در 412/428 ورودی غیرحساس را حفظ کنید و overwrite نکنید.
- 204 را JSON نخوانید. `application/problem+json` را به `ApiProblem` نرمال و با
  `ApiProblemMessages.Describe` به فارسی نگاشت کنید.
- رمز/کد/کلید/کوکی/بدنهٔ حساس/هدر Authorization را لاگ نکنید. کدهای بازیابی را فقط در صفحهٔ `no-store`
  و بدون ذخیرهٔ سرور نشان دهید.
- CSP و `Permissions-Policy` را در `Program.cs` حفظ کنید. QR فقط با کتابخانهٔ محلی (QRCoder/jsQR).
  محتوای مجاز QR فقط `taskflow:user:<guid>` است.

## UI/UX

- فارسی پیش‌فرض (`lang="fa" dir="rtl"`)، فونت محلی Vazirmatn، رنگ تأکیدی آبی، رنگ‌های وضعیت محدود.
  از گرادیان، شیشه‌ای‌کردن، انیمیشن نمایشی و نمودار/آمار ساختگی پرهیز کنید.
- «کارهای من» خانهٔ فرد مجاز است؛ منو بر اساس مجوزهای مؤثر (`UserContext.Has`) تنظیم شود، ولی تصمیم
  نهایی با API است.
- ایمیل/شناسه/کد/مقادیر فنی LTR و قابل کپی. GUID در فهرست کوتاه با امکان دیدن/کپی کامل.
- زمان‌ها با `DateTimeOffset` (UTC) منتقل و با منطقهٔ زمانی تنظیم‌شده نمایش/ورود داده شوند (`UiText`).
- خطا کنار فیلد + خلاصه؛ تفکیک «هنوز کاری ندارید»، «نتیجه‌ای پیدا نشد»، «اجازه ندارید»، «سرویس در
  دسترس نیست». فیلتر/صفحه هنگام بازگشت حفظ شود.
- JavaScript بهبوددهنده باشد؛ جریان اصلی بدون آن هم کار کند. از ارسال تکراری جلوگیری کنید.

## تست و اعتبارسنجی

- تغییر در کلاینت‌ها/جریان‌ها را با تست xUnit در `tests/TaskFlow.UI.Tests` پوشش دهید (handler آزمایشی
  HTTP یا `WebApplicationFactory`). دادهٔ ساختگی فقط در تست مجاز است.
- پیش از پایان: `dotnet build TaskFlow.UI.sln -c Release` و `dotnet test TaskFlow.UI.sln -c Release`.
- پوشش قرارداد را در `docs/api-coverage.md` به‌روز نگه دارید؛ هیچ دکمهٔ نمایشی/لینک مرده/TODO نداشته باشید.
- تغییرات Compose/Docker را با `docker compose config` (بدون چاپ secrets) بررسی کنید.
