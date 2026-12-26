using System.Globalization;

namespace TaskFlow.UI;

/// <summary>Persian labels and time-zone conversion shared by views and controllers.</summary>
public static class UiText
{
    public static readonly IReadOnlyList<(string Value, string Label)> TaskStatuses =
    [
        ("Todo", "برای انجام"),
        ("InProgress", "در حال انجام"),
        ("Done", "انجام‌شده"),
    ];

    public static readonly IReadOnlyList<(string Value, string Label)> Responsibilities =
    [
        ("ProjectManager", "مدیر پروژه"),
        ("TeamLeader", "سرگروه"),
        ("Employee", "کارمند"),
        ("Viewer", "بیننده"),
    ];

    public static string TaskStatus(string? status) => status switch
    {
        "Todo" => "برای انجام",
        "InProgress" => "در حال انجام",
        "Done" => "انجام‌شده",
        _ => status ?? "—",
    };

    public static string TaskStatusClass(string? status) => status switch
    {
        "Todo" => "badge badge-todo",
        "InProgress" => "badge badge-progress",
        "Done" => "badge badge-done",
        _ => "badge",
    };

    public static string Responsibility(string? value) => value switch
    {
        "ProjectManager" => "مدیر پروژه",
        "TeamLeader" => "سرگروه",
        "Employee" => "کارمند",
        "Viewer" => "بیننده",
        _ => value ?? "—",
    };

    public static string Role(string? value) => value switch
    {
        "SuperAdmin" => "مدیر ارشد",
        "Admin" => "مدیر",
        "ProjectManager" => "مدیر پروژه",
        "TeamLeader" => "سرگروه",
        "Employee" => "کارمند",
        "Viewer" => "بیننده",
        _ => value ?? "—",
    };

    public static string ShortId(Guid? id) =>
        id is null ? "—" : id.Value.ToString("D")[..8];

    private static readonly CultureInfo DisplayCulture = CultureInfo.InvariantCulture;

    public static string LocalTime(DateTimeOffset? utc, TimeZoneInfo timeZone)
    {
        if (utc is null)
        {
            return "—";
        }

        var local = TimeZoneInfo.ConvertTime(utc.Value, timeZone);
        return local.ToString("yyyy/MM/dd HH:mm", DisplayCulture);
    }

    public static string LocalTimeInput(DateTimeOffset? utc, TimeZoneInfo timeZone)
    {
        if (utc is null)
        {
            return string.Empty;
        }

        var local = TimeZoneInfo.ConvertTime(utc.Value, timeZone);
        return local.ToString("yyyy-MM-ddTHH:mm", DisplayCulture);
    }

    public static DateTimeOffset? ParseLocalInput(string? value, TimeZoneInfo timeZone)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!DateTime.TryParse(
                value,
                DisplayCulture,
                DateTimeStyles.None | DateTimeStyles.AllowWhiteSpaces,
                out var local))
        {
            return null;
        }

        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        var offset = timeZone.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset).ToUniversalTime();
    }

    public static string UtcIso(DateTimeOffset? utc) =>
        utc?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", DisplayCulture) ?? string.Empty;
}
