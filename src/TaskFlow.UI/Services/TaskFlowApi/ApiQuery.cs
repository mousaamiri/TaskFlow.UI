namespace TaskFlow.UI.Services.TaskFlowApi;

internal static class ApiQuery
{
    public static string Build(string path, params (string Key, string? Value)[] parameters)
    {
        var parts = new List<string>(parameters.Length);
        foreach (var (key, value) in parameters)
        {
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
        }

        return parts.Count == 0 ? path : $"{path}?{string.Join("&", parts)}";
    }
}
