using Microsoft.AspNetCore.Razor.TagHelpers;

namespace TaskFlow.UI.TagHelpers;

[HtmlTargetElement("local-time", Attributes = "value")]
public sealed class LocalTimeTagHelper(TimeZoneInfo timeZone) : TagHelper
{
    public DateTimeOffset? Value { get; set; }

    private readonly TimeZoneInfo _timeZone = timeZone;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "time";
        output.TagMode = TagMode.StartTagAndEndTag;
        if (Value is null)
        {
            output.Content.SetContent("—");
            return;
        }

        output.Attributes.SetAttribute("datetime", UiText.UtcIso(Value));
        output.Attributes.SetAttribute("title", $"UTC: {UiText.UtcIso(Value)}");
        output.Content.SetContent(UiText.LocalTime(Value, _timeZone));
    }
}
