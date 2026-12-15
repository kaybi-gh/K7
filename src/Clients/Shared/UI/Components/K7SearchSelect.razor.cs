using K7.Shared.Dtos.Rules;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public partial class K7SearchSelect : ComponentBase, IAsyncDisposable
{
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [Parameter] public string? Value { get; set; }
    [Parameter] public EventCallback<string?> ValueChanged { get; set; }
    [Parameter] public string Placeholder { get; set; } = "";
    [Parameter] public string Variant { get; set; } = "outlined";
    [Parameter] public string Class { get; set; } = "";
    [Parameter] public string Style { get; set; } = "";
    [Parameter] public int DebounceInterval { get; set; } = 300;
    [Parameter] public int MinSearchLength { get; set; }
    [Parameter] public bool CommitOnSelectOnly { get; set; }
    [Parameter] public EventCallback<string?> OnDebouncedCommit { get; set; }
    [Parameter] public Func<string, CancellationToken, Task<IReadOnlyList<string>>>? SearchAsync { get; set; }
    /// <summary>
    /// When set, suggestions show <see cref="RuleFieldOptionDto.Label"/> and commit
    /// <see cref="RuleFieldOptionDto.Value"/> (e.g. library name hint, stored id).
    /// </summary>
    [Parameter] public Func<string, CancellationToken, Task<IReadOnlyList<RuleFieldOptionDto>>>? SearchOptionsAsync { get; set; }
    [Parameter] public Func<string, CancellationToken, Task<string?>>? ResolveDisplayAsync { get; set; }
    /// <summary>
    /// Shows the suggestions as a list under the field, loaded when the field appears and
    /// filtered while typing, instead of a dropdown that only opens in edit mode. For menus
    /// driven by a remote: the hints stay put while focus moves between field and list.
    /// </summary>
    [Parameter] public bool Inline { get; set; }
    /// <summary>Inline only: marks a suggestion value as picked (multi-select filters).</summary>
    [Parameter] public Func<string, bool>? IsSelected { get; set; }
    /// <summary>Inline only: empties the field after a pick and shows the full list again.</summary>
    [Parameter] public bool ClearOnSelect { get; set; }

    private bool _open;
    private bool _loading;
    private bool _editing;
    private bool _disposed;
    private bool _scrollToHighlighted;
    private bool _scrollIntoMenuView;
    private bool _positionDropdown;
    private bool _editingListenerBound;
    private int _highlightedIndex = -1;
    private IReadOnlyList<RuleFieldOptionDto> _suggestions = [];
    private CancellationTokenSource? _searchCts;
    private ElementReference _root;
    private ElementReference _dropdown;
    private DotNetObjectReference<K7SearchSelect>? _dotNetRef;
    private string _displayText = "";
    private string? _resolvedForValue;
    private CancellationTokenSource? _resolveCts;

    private bool UsesLabeledValues => SearchOptionsAsync is not null || ResolveDisplayAsync is not null;

    private string InputText => UsesLabeledValues ? _displayText : (Value ?? "");

    protected override async Task OnParametersSetAsync()
    {
        if (!UsesLabeledValues)
            return;

        if (string.Equals(Value, _resolvedForValue, StringComparison.Ordinal))
            return;

        if (_editing)
            return;

        _resolvedForValue = Value;
        if (string.IsNullOrWhiteSpace(Value))
        {
            _displayText = "";
            return;
        }

        if (ResolveDisplayAsync is null)
        {
            _displayText = Value;
            return;
        }

        _resolveCts?.Cancel();
        _resolveCts?.Dispose();
        _resolveCts = new CancellationTokenSource();
        var token = _resolveCts.Token;
        try
        {
            var label = await ResolveDisplayAsync(Value, token);
            if (_disposed || token.IsCancellationRequested)
                return;

            _displayText = string.IsNullOrWhiteSpace(label) ? Value : label;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task OnInputChanged(string? value)
    {
        if (!_editing)
            return;

        if (UsesLabeledValues)
        {
            _displayText = value ?? "";
            if (!CommitOnSelectOnly)
            {
                Value = value;
                await ValueChanged.InvokeAsync(value);
            }

            return;
        }

        Value = value;
        if (!CommitOnSelectOnly)
            await ValueChanged.InvokeAsync(value);
    }

    private async Task OnDebouncedSearch(string? value)
    {
        if (_disposed || !_editing)
            return;

        if (UsesLabeledValues)
            _displayText = value ?? "";
        else
            Value = value;

        if (!CommitOnSelectOnly)
            await ValueChanged.InvokeAsync(value);

        _highlightedIndex = -1;

        if (SearchOptionsAsync is null && SearchAsync is null)
        {
            _suggestions = [];
            _open = false;
            if (!CommitOnSelectOnly && OnDebouncedCommit.HasDelegate)
                await OnDebouncedCommit.InvokeAsync(null);
            if (!_disposed)
                StateHasChanged();
            return;
        }

        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length < MinSearchLength)
        {
            _suggestions = [];
            _open = false;
            _searchCts?.Cancel();
            if (!_disposed)
                StateHasChanged();
            return;
        }

        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        _loading = true;
        _open = !Inline;
        _positionDropdown = !Inline;
        if (!_disposed)
            StateHasChanged();

        try
        {
            _suggestions = await LoadSuggestionsAsync(trimmed, token);
            if (_disposed || token.IsCancellationRequested)
                return;

            _open = !Inline && _suggestions.Count > 0;
            _highlightedIndex = _open ? 0 : -1;
            _scrollToHighlighted = _open;
            _scrollIntoMenuView = _open;
            _positionDropdown = _open;

            if (!CommitOnSelectOnly)
            {
                if (OnDebouncedCommit.HasDelegate)
                    await OnDebouncedCommit.InvokeAsync(trimmed);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (!_disposed && !token.IsCancellationRequested)
            {
                _loading = false;
            }
        }
    }

    private async Task LoadInlineAsync(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length < MinSearchLength)
            return;

        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        _loading = true;
        StateHasChanged();
        try
        {
            var suggestions = await LoadSuggestionsAsync(trimmed, token);
            if (_disposed || token.IsCancellationRequested)
                return;

            _suggestions = suggestions;
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (!_disposed && !token.IsCancellationRequested)
            {
                _loading = false;
                StateHasChanged();
            }
        }
    }

    private async Task<IReadOnlyList<RuleFieldOptionDto>> LoadSuggestionsAsync(
        string text,
        CancellationToken cancellationToken)
    {
        if (SearchOptionsAsync is not null)
            return await SearchOptionsAsync(text, cancellationToken);

        if (SearchAsync is null)
            return [];

        var strings = await SearchAsync(text, cancellationToken);
        return strings
            .Select(s => new RuleFieldOptionDto { Value = s, Label = s })
            .ToList();
    }

    private async Task SelectSuggestionAsync(RuleFieldOptionDto suggestion)
    {
        if (_disposed)
            return;

        // Cancel in-flight suggestion search so a late response cannot reopen the dropdown.
        _searchCts?.Cancel();
        _loading = false;

        Value = suggestion.Value;
        _displayText = suggestion.Label;
        _resolvedForValue = suggestion.Value;
        await ValueChanged.InvokeAsync(suggestion.Value);

        // Close the dropdown before the (often slow) parent filter refresh so Enter/click feel instant.
        if (!Inline)
            await EndEditingAsync();

        if (OnDebouncedCommit.HasDelegate)
            await OnDebouncedCommit.InvokeAsync(suggestion.Value);

        if (Inline && ClearOnSelect && !_disposed)
        {
            Value = "";
            _displayText = "";
            await LoadInlineAsync("");
        }
    }

    private async Task OnSuggestionKeyDown(KeyboardEventArgs e, RuleFieldOptionDto suggestion)
    {
        if (e.Key is "Enter" or " ")
            await SelectSuggestionAsync(suggestion);
    }

    private async Task OnInputKeyDown(KeyboardEventArgs e)
    {
        if (e.Key is "Enter" && !_editing && !_open)
        {
            await BeginEditingAsync();
            return;
        }

        if (Inline || (!_editing && !_open))
            return;

        if (!_open || _loading || _suggestions.Count == 0)
        {
            if (e.Key is "Escape" && _open)
            {
                await CloseDropdownAndResumeAsync();
            }

            return;
        }

        switch (e.Key)
        {
            case "ArrowDown":
                _highlightedIndex = Math.Min(_highlightedIndex + 1, _suggestions.Count - 1);
                if (_highlightedIndex < 0)
                    _highlightedIndex = 0;
                _scrollToHighlighted = true;
                if (!_disposed)
                    StateHasChanged();
                break;
            case "ArrowUp":
                _highlightedIndex = Math.Max(_highlightedIndex - 1, 0);
                _scrollToHighlighted = true;
                if (!_disposed)
                    StateHasChanged();
                break;
            case "Enter":
                if (_highlightedIndex >= 0 && _highlightedIndex < _suggestions.Count)
                    await SelectSuggestionAsync(_suggestions[_highlightedIndex]);
                break;
            case "Escape":
                await CloseDropdownAndResumeAsync();
                break;
        }
    }

    private void OnFocus(FocusEventArgs _)
    {
        if ((_editing || _open) && _suggestions.Count > 0)
            _open = true;
    }

    private Task OnInputClick(MouseEventArgs _) =>
        !_editing ? BeginEditingAsync() : Task.CompletedTask;

    private Task OnFocusOut(FocusEventArgs _) => CloseDropdownIfFocusLeftAsync();

    private async Task CloseDropdownIfFocusLeftAsync()
    {
        await Task.Yield();
        if (_disposed)
            return;

        try
        {
            if (await JS.InvokeAsync<bool>("K7.isSpatialEditingIn", _root))
                return;

            if (await JS.InvokeAsync<bool>("K7.isFocusWithin", _root))
                return;
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }

        await EndEditingAsync();
    }

    private async Task BeginEditingAsync()
    {
        if (_editing)
            return;

        _editing = true;
        if (!_disposed)
            StateHasChanged();

        await OnDebouncedSearch(InputText);
    }

    private async Task ExitSpatialEditAsync()
    {
        _editing = false;

        if (Inline)
        {
            if (!_disposed)
                await InvokeAsync(StateHasChanged);
            return;
        }

        // Keep suggestions open after IME dismiss so TV can D-pad + OK a hint.
        if (_open && _suggestions.Count > 0)
        {
            if (!_disposed)
                await InvokeAsync(StateHasChanged);
            return;
        }

        await EndEditingAsync();
    }

    private async Task EndEditingAsync()
    {
        _editing = false;
        if (!Inline)
            _suggestions = [];
        await CloseDropdownAsync();
        try
        {
            await JS.InvokeVoidAsync("K7.unbindSearchSelectMenuDismiss", _root);
            await JS.InvokeVoidAsync("K7.resumeSpatialNavIfIdle");
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }

        if (!_disposed)
            await InvokeAsync(StateHasChanged);
    }

    private async Task CloseDropdownAndResumeAsync()
    {
        await CloseDropdownAsync();
        try
        {
            await JS.InvokeVoidAsync("K7.unbindSearchSelectMenuDismiss", _root);
            await JS.InvokeVoidAsync("K7.resumeSpatialNavIfIdle");
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }

        if (!_disposed)
            StateHasChanged();
    }

    [JSInvokable]
    public Task OnSpatialEditStarted() => BeginEditingAsync();

    [JSInvokable]
    public Task OnSpatialEditEnded() => ExitSpatialEditAsync();

    private async Task CloseDropdownAsync()
    {
        if (_open)
        {
            try
            {
                await JS.InvokeVoidAsync("K7.detachSearchSelectPortal", _root, _dropdown);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        _open = false;
        _highlightedIndex = -1;
        _scrollToHighlighted = false;
        _positionDropdown = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The field may be prefilled with the current pick: the list starts unfiltered.
        if (firstRender && Inline && !_disposed)
            await LoadInlineAsync("");

        if (!_editingListenerBound)
        {
            _dotNetRef ??= DotNetObjectReference.Create(this);
            try
            {
                await JS.InvokeVoidAsync("K7.bindSearchSelectEditing", _root, _dotNetRef);
                _editingListenerBound = true;
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        if (_scrollIntoMenuView && _open && !_disposed)
        {
            _scrollIntoMenuView = false;
            try
            {
                await JS.InvokeVoidAsync("K7.scrollSearchSelectIntoMenuView", _root);
                await JS.InvokeVoidAsync("K7.bindSearchSelectMenuDismiss", _root);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        if (_positionDropdown && _open && !_disposed)
        {
            _positionDropdown = false;
            try
            {
                await JS.InvokeVoidAsync("K7.positionSearchSelectDropdown", _root, _dropdown);
            }
            catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
            {
            }
        }

        if (!_scrollToHighlighted || _highlightedIndex < 0 || _disposed)
            return;

        _scrollToHighlighted = false;

        try
        {
            await JS.InvokeVoidAsync("K7.scrollSearchSelectOptionIntoView", _dropdown, _highlightedIndex);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        try
        {
            await JS.InvokeVoidAsync("K7.detachSearchSelectPortal", _root, _dropdown);
            await JS.InvokeVoidAsync("K7.unbindSearchSelectMenuDismiss", _root);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }

        _dotNetRef?.Dispose();
        _resolveCts?.Cancel();
        _resolveCts?.Dispose();
    }
}
