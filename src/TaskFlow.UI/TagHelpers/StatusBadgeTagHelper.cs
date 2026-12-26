using Microsoft.AspNetCore.Razor.TagHelpers;

namespace TaskFlow.UI.TagHelpers;

[HtmlTargetElement("status-badge", Attributes = "status")]
public sealed class StatusBadgeTagHelper : TagHelper
{
    public string? Status { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "span";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", UiText.TaskStatusClass(Status));
        output.Content.SetContent(UiText.TaskStatus(Status));
    }
}
