using Microsoft.AspNetCore.Razor.TagHelpers;

namespace HeritageTrail.Web.Hosting.Mvc;

// Keep the original disabled state of individual buttons (e.g. a programme not yet open).
[HtmlTargetElement("form", Attributes = "data-confirm")]
public sealed class ConfirmationTagHelper : TagHelper
{
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.PreContent.AppendHtml("<fieldset disabled class='confirmation-guard'>");
        output.PostContent.AppendHtml("</fieldset>");
    }
}
