using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7SearchSelectTests
{
    [Test]
    public void Options_ShouldNotBeSpatialNavFocusable()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Alpha", "Beta"])));

        cut.FindAll(".k7-search-select-option").Count.Should().Be(0);

        // Readonly until edit mode; ForceSpatialActivatable keeps data-sn-activatable.
        cut.Find("input").HasAttribute("data-sn-activatable").Should().BeTrue();
        cut.Find("input").HasAttribute("readonly").Should().BeTrue();
    }

    [Test]
    public void Inline_ShouldListSuggestions_WhenRendered()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.Inline, true)
            .Add(x => x.IsSelected, v => v == "Beta")
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Alpha", "Beta"])));

        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-inline__option").Count.Should().Be(2));
        cut.FindAll(".k7-search-select-inline__option--selected").Single().TextContent.Should().Contain("Beta");
        cut.FindAll(".k7-search-select-dropdown").Should().BeEmpty();
    }

    [Test]
    public async Task Inline_ShouldKeepList_WhenSuggestionIsPicked()
    {
        string? committed = null;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.Inline, true)
            .Add(x => x.ClearOnSelect, true)
            .Add(x => x.CommitOnSelectOnly, true)
            .Add(x => x.OnDebouncedCommit, v => committed = v)
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Alpha", "Beta"])));

        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-inline__option").Count.Should().Be(2));
        await cut.FindAll(".k7-search-select-inline__option")[0].ClickAsync(new MouseEventArgs());

        committed.Should().Be("Alpha");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-inline__option").Count.Should().Be(2));
    }

    [Test]
    public async Task FocusWithoutEnter_ShouldNotSearch()
    {
        var searchCount = 0;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.MinSearchLength, 0)
            .Add(x => x.SearchAsync, (_, _) =>
            {
                searchCount++;
                return Task.FromResult<IReadOnlyList<string>>(["Actor A"]);
            }));

        await cut.Find("input").FocusAsync();
        await Task.Delay(100);

        searchCount.Should().Be(0);
        cut.FindAll(".k7-search-select-option").Count.Should().Be(0);
    }

    [Test]
    public async Task Click_ShouldBeginEditingAndSearch()
    {
        var searchCount = 0;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.MinSearchLength, 0)
            .Add(x => x.SearchAsync, (_, _) =>
            {
                searchCount++;
                return Task.FromResult<IReadOnlyList<string>>(["Actor A"]);
            }));

        await cut.Find("input").ClickAsync(new MouseEventArgs());
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(1));

        searchCount.Should().Be(1);
    }

    [Test]
    public async Task CommitOnSelectOnly_ShouldNotInvokeCommitOnDebouncedSearch()
    {
        var commitCount = 0;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.CommitOnSelectOnly, true)
            .Add(x => x.OnDebouncedCommit, EventCallback.Factory.Create<string?>(this, _ => commitCount++))
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Actor A"])));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        await input.InputAsync("tom");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(1));

        commitCount.Should().Be(0);

        await cut.InvokeAsync(() => cut.Find(".k7-search-select-option").Click());
        commitCount.Should().Be(1);
    }

    [Test]
    public async Task MinSearchLengthZero_ShouldSearchOnEnter()
    {
        var searchCount = 0;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 0)
            .Add(x => x.SearchAsync, (_, _) =>
            {
                searchCount++;
                return Task.FromResult<IReadOnlyList<string>>(["Actor A", "Actor B"]);
            }));

        var input = cut.Find("input");
        await input.FocusAsync();
        searchCount.Should().Be(0);

        await BeginEditingAsync(cut);
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(2));

        searchCount.Should().Be(1);
    }

    [Test]
    public async Task MinSearchLength_ShouldNotSearchBelowThreshold()
    {
        var searchCount = 0;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.SearchAsync, (_, _) =>
            {
                searchCount++;
                return Task.FromResult<IReadOnlyList<string>>(["Actor A"]);
            }));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        searchCount.Should().Be(0);

        await input.InputAsync("t");
        await Task.Delay(150);

        searchCount.Should().Be(0);
        cut.FindAll(".k7-search-select-option").Count.Should().Be(0);
    }

    [Test]
    public async Task ArrowDown_ShouldHighlightNextOption()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Alpha", "Beta"])));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        await input.InputAsync("ab");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(2));

        cut.Find(".k7-search-select-option--active").TextContent.Should().Be("Alpha");

        await input.KeyDownAsync("ArrowDown");
        cut.Find(".k7-search-select-option--active").TextContent.Should().Be("Beta");
    }

    [Test]
    public async Task Escape_ShouldCloseDropdownWithoutCommit()
    {
        var commitCount = 0;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.CommitOnSelectOnly, true)
            .Add(x => x.OnDebouncedCommit, EventCallback.Factory.Create<string?>(this, _ => commitCount++))
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Actor A"])));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        await input.InputAsync("tom");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(1));

        await input.KeyDownAsync("Escape");
        cut.FindAll(".k7-search-select-option").Count.Should().Be(0);
        commitCount.Should().Be(0);
    }

    [Test]
    public async Task SpatialEditEnded_ShouldKeepSuggestionsOpen()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Actor A", "Actor B"])));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        await input.InputAsync("to");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(2));

        await cut.InvokeAsync(() => cut.Instance.OnSpatialEditEnded());

        cut.FindAll(".k7-search-select-option").Count.Should().Be(2);
        cut.Find(".k7-search-select").ClassList.Should().Contain("k7-search-select--open");
        cut.Find(".k7-search-select").ClassList.Should().NotContain("k7-search-select--editing");
    }

    [Test]
    public async Task AfterSpatialEditEnded_ArrowAndEnter_ShouldSelectSuggestion()
    {
        string? committed = null;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.CommitOnSelectOnly, true)
            .Add(x => x.OnDebouncedCommit, EventCallback.Factory.Create<string?>(this, v => committed = v))
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Alpha", "Beta"])));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        await input.InputAsync("ab");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(2));

        await cut.InvokeAsync(() => cut.Instance.OnSpatialEditEnded());

        await input.KeyDownAsync("ArrowDown");
        cut.Find(".k7-search-select-option--active").TextContent.Should().Be("Beta");

        await input.KeyDownAsync("Enter");
        committed.Should().Be("Beta");
        cut.FindAll(".k7-search-select-option").Count.Should().Be(0);
    }

    [Test]
    public async Task EnterOnHint_ShouldCloseDropdownBeforeSlowCommitCompletes()
    {
        var commitStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCommit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.CommitOnSelectOnly, true)
            .Add(x => x.OnDebouncedCommit, EventCallback.Factory.Create<string?>(this, async _ =>
            {
                commitStarted.TrySetResult();
                await releaseCommit.Task;
            }))
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Actor A"])));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        await input.InputAsync("ac");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(1));

        var enterTask = cut.InvokeAsync(() => input.KeyDownAsync("Enter"));
        await commitStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Dropdown must already be closed while the parent commit is still awaited.
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".k7-search-select-option").Count.Should().Be(0);
            cut.Find(".k7-search-select").ClassList.Should().NotContain("k7-search-select--open");
        });

        releaseCommit.TrySetResult();
        await enterTask;
    }

    [Test]
    public async Task AfterSpatialEditEnded_Escape_ShouldCloseDropdownWithoutCommit()
    {
        var commitCount = 0;
        using var ctx = CreateContext();

        var cut = ctx.Render<K7SearchSelect>(p => p
            .Add(x => x.DebounceInterval, 50)
            .Add(x => x.MinSearchLength, 2)
            .Add(x => x.CommitOnSelectOnly, true)
            .Add(x => x.OnDebouncedCommit, EventCallback.Factory.Create<string?>(this, _ => commitCount++))
            .Add(x => x.SearchAsync, (_, _) => Task.FromResult<IReadOnlyList<string>>(["Actor A"])));

        var input = cut.Find("input");
        await BeginEditingAsync(cut);
        await input.InputAsync("tom");
        cut.WaitForAssertion(() => cut.FindAll(".k7-search-select-option").Count.Should().Be(1));

        await cut.InvokeAsync(() => cut.Instance.OnSpatialEditEnded());
        cut.FindAll(".k7-search-select-option").Count.Should().Be(1);

        await input.KeyDownAsync("Escape");
        cut.FindAll(".k7-search-select-option").Count.Should().Be(0);
        commitCount.Should().Be(0);
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        return ctx;
    }

    private static Task BeginEditingAsync(IRenderedComponent<K7SearchSelect> cut) =>
        cut.Find("input").KeyDownAsync("Enter");
}
