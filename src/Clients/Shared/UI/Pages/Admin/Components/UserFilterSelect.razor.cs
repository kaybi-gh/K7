using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>Filter of an administration list on one account.</summary>
public partial class UserFilterSelect
{
    /// <summary>The accounts, from <see cref="K7.Clients.Shared.UI.Helpers.UserNames"/>.</summary>
    [Parameter, EditorRequired] public IReadOnlyDictionary<Guid, string> Names { get; set; } = default!;

    [Parameter] public Guid? Value { get; set; }
    [Parameter] public EventCallback<Guid?> ValueChanged { get; set; }

    /// <summary>What the account is to the list. "User" by default.</summary>
    [Parameter] public string? Label { get; set; }

    private Task OnChangedAsync(string? value) =>
        ValueChanged.InvokeAsync(Guid.TryParse(value, out var id) ? id : null);
}
