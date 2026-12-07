using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class K7Icon
{
    /// <summary>The classes of the icon, as the constants of <c>Phosphor</c> give them.</summary>
    [Parameter] public string Icon { get; set; } = "";

    /// <summary>
    /// The icon by its name ("vinyl-record"), drawn in the regular weight, for a caller that
    /// has no constant at hand. The classes of an icon are taken as they are. <see cref="Icon"/>
    /// wins when both are given.
    /// </summary>
    [Parameter] public string Name { get; set; } = "";
    [Parameter] public K7IconSize IconSize { get; set; } = K7IconSize.Md;
    [Parameter] public string Color { get; set; } = "";
    [Parameter] public string Class { get; set; } = "";
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? AdditionalAttributes { get; set; }

    private string CssClass
    {
        get
        {
            var sizeClass = IconSize.ToCssClass();
            var colorStyle = string.IsNullOrEmpty(Color) ? "" : $"color-{Color}";
            return string.Join(" ", new[] { IconClass, "k7-icon", sizeClass, colorStyle, Class }.Where(s => !string.IsNullOrEmpty(s)));
        }
    }

    private string IconClass
    {
        get
        {
            if (!string.IsNullOrEmpty(Icon) || string.IsNullOrWhiteSpace(Name))
                return Icon;

            var name = Name.Trim();
            return name.Contains(' ') ? name : $"ph ph-{name}";
        }
    }
}
