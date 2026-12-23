using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace K7.Clients.Shared.UI.Components;

/// <summary>Color picked in the window of the system, or typed as a hex code.</summary>
public partial class K7ColorPicker
{
    private readonly string _id = $"k7cp-{Guid.NewGuid():N}";
    private string? _code;
    private string? _shown;
    private bool _invalid;

    [Parameter] public string Value { get; set; } = "#FFFFFF";
    [Parameter] public EventCallback<string> ValueChanged { get; set; }
    [Parameter] public string Label { get; set; } = "";
    [Parameter] public string Class { get; set; } = "";

    private string ErrorId => $"{_id}-error";

    protected override void OnParametersSet()
    {
        // The parent draws again for other reasons: keep a code being corrected.
        if (_shown != Value)
            Show(Value);
    }

    private Task OnInput(ChangeEventArgs e) => ChangeAsync(e.Value?.ToString() ?? "#FFFFFF");

    private void OnCodeInput(ChangeEventArgs e) => _code = e.Value?.ToString();

    private Task OnCodeChangeAsync(ChangeEventArgs e)
    {
        _code = e.Value?.ToString();
        return CommitCodeAsync();
    }

    // navigation.js keeps the key down for itself: it ends the edit without leaving the field.
    private Task OnCodeKeyUpAsync(KeyboardEventArgs e) =>
        e.Key == "Enter" ? CommitCodeAsync() : Task.CompletedTask;

    private async Task CommitCodeAsync()
    {
        if (ToHex(_code) is not { } hex)
        {
            _invalid = true;
            return;
        }

        if (string.Equals(hex, Value, StringComparison.OrdinalIgnoreCase))
            Show(Value);
        else
            await ChangeAsync(hex);
    }

    private async Task ChangeAsync(string value)
    {
        Value = value;
        Show(value);
        await ValueChanged.InvokeAsync(value);
    }

    private void Show(string value)
    {
        _shown = value;
        _code = value;
        _invalid = false;
    }

    // With or without the hash, in the short form (#fa0) too.
    private static string? ToHex(string? code)
    {
        var digits = code?.Trim().TrimStart('#') ?? "";
        if (digits.Length == 3)
            digits = string.Concat(digits.Select(c => new string(c, 2)));

        var hex = $"#{digits}";
        return ThemeColorMath.IsHex(hex) ? ThemeColorMath.Normalize(hex) : null;
    }
}
