using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace K7.Demo.Site;

/// <summary>One page of the app, signed in, ready for its picture.</summary>
internal sealed class Stage(IPage page, string language)
{
    private const int LoadTimeoutMs = 60_000;

    public IPage Page { get; } = page;

    public bool IsFrench => language == "fr";

    public string In(string french, string english) => IsFrench ? french : english;

    public Task WaitAsync(int milliseconds) => Page.WaitForTimeoutAsync(milliseconds);

    public async Task GoAsync(string path, int settle = 3000)
    {
        await Page.GotoAsync(path, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = LoadTimeoutMs });
        await WaitForAppAsync();
        await WaitAsync(settle);
    }

    public Task WaitForAppAsync() =>
        Page.Locator("a[href='/explore']").First.WaitForAsync(new() { Timeout = LoadTimeoutMs, State = WaitForSelectorState.Attached });

    public async Task ClickAsync(ILocator target, int settle = 800)
    {
        await target.ClickAsync();
        await WaitAsync(settle);
    }

    public Task ClickTextAsync(string french, string english, int settle = 800) =>
        ClickAsync(Page.GetByText(In(french, english), new() { Exact = true }).First, settle);

    public Task ClickButtonAsync(string french, string english, int settle = 800) =>
        ClickAsync(Page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex($"^{In(french, english)}") }).First, settle);

    /// <summary>Opens the page of a media of the server, whose name the made-up library then replaces.</summary>
    public async Task GoToMediaAsync(string type, string search, string route)
    {
        var response = await Page.APIRequest.GetAsync($"/api/medias?PageNumber=1&PageSize=5&MediaTypes={type}&SearchText={Uri.EscapeDataString(search)}");
        var items = (await response.JsonAsync())!.Value.GetProperty("items");
        if (items.GetArrayLength() == 0)
            throw new DemoException($"No {type} found for \"{search}\".");
        await GoAsync(route + items[0].GetProperty("id").GetString(), 4000);
    }

    /// <summary>Replaces a text of the page, for a real title the server composes itself.</summary>
    public Task ReplaceTextAsync(string from, string to) => Page.EvaluateAsync("""
        ([from, to]) => {
          const texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
          while (texts.nextNode()) texts.currentNode.data = texts.currentNode.data.replace(from, to);
        }
        """, new[] { from, to });

    /// <summary>Takes menu entries out, such as the ones only an administrator has.</summary>
    public Task RemoveEntriesAsync(params string[] labels) => Page.EvaluateAsync("""
        labels => {
          for (const e of document.querySelectorAll('span, div'))
            if (!e.children.length && labels.includes(e.textContent.trim()))
              (e.closest('button, a, li, [role=menuitem]') ?? e.parentElement).remove();
        }
        """, labels);
}
