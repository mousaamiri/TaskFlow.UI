using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.WebEncoders;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using TaskFlow.UI.Security;
using TaskFlow.UI.Services;
using TaskFlow.UI.Services.TaskFlowApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<TaskFlowApiOptions>()
    .Bind(builder.Configuration.GetSection(TaskFlowApiOptions.SectionName))
    .Validate(
        options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
        "TaskFlowApi:BaseUrl must be an absolute http(s) URL.")
    .Validate(options => options.TimeoutSeconds is >= 1 and <= 120, "TaskFlowApi:TimeoutSeconds must be between 1 and 120.")
    .Validate(options => options.SessionIdleMinutes is >= 5 and <= 10080, "TaskFlowApi:SessionIdleMinutes must be between 5 and 10080.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.TimeZoneId), "TaskFlowApi:TimeZoneId is required.")
    .ValidateOnStart();

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    // Optional form fields are declared as non-nullable strings and validated explicitly in the
    // controllers, so disable the implicit [Required] MVC adds for non-nullable reference types.
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});

builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.AddHttpClient(ApiTransport.HttpClientName, (services, client) =>
{
    var options = services.GetRequiredService<IOptions<TaskFlowApiOptions>>().Value;
    client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute);
    client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    UseCookies = false,
    AllowAutoRedirect = false,
    PooledConnectionLifetime = TimeSpan.FromMinutes(2),
});

var keysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("TaskFlow.UI");
if (!string.IsNullOrWhiteSpace(keysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<BffSessionStore>();
builder.Services.AddSingleton<SessionCookieService>();
builder.Services.AddScoped<ISessionAccessor, SessionAccessor>();
builder.Services.AddScoped<UserContext>();
builder.Services.AddScoped<ApiTransport>();
builder.Services.AddScoped<AuthApiClient>();
builder.Services.AddScoped<MeApiClient>();
builder.Services.AddScoped<ProjectsApiClient>();
builder.Services.AddScoped<TasksApiClient>();
builder.Services.AddScoped<MembersApiClient>();
builder.Services.AddScoped<AdminApiClient>();
builder.Services.AddSingleton<QrCodeService>();
builder.Services.AddSingleton(services =>
{
    var id = services.GetRequiredService<IOptions<TaskFlowApiOptions>>().Value.TimeZoneId;
    return TimeZoneInfo.FindSystemTimeZoneById(id);
});

var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseExceptionHandler("/error");
}

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    headers["X-Frame-Options"] = "DENY";
    headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";
    headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; "
        + "font-src 'self'; connect-src 'self'; media-src 'self' blob:; frame-ancestors 'none'; "
        + "base-uri 'self'; form-action 'self'; object-src 'none'";
    await next();
});

if (!app.Environment.IsEnvironment("Testing")
    && app.Configuration.GetValue("Ui:UseHttpsRedirection", true))
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseRouting();
app.MapControllers();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet(
    "/health/ready",
    async (ApiTransport transport, IOptions<TaskFlowApiOptions> options, CancellationToken cancellationToken) =>
    {
        var status = await transport.ProbeAsync(options.Value.ApiHealthProbePath, cancellationToken);
        var ready = status is (>= 200 and < 300) or 404;
        return ready
            ? Results.Ok(new { status = "ready", api = status })
            : Results.Json(new { status = "unavailable", api = status }, statusCode: StatusCodes.Status503ServiceUnavailable);
    });

app.Run();

public partial class Program;
