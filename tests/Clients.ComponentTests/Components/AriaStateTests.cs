using System.Text.RegularExpressions;
using K7.Clients.Shared.UI.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

/// <summary>Blazor writes a bool as an empty attribute, or drops it: a screen reader hears no state.</summary>
[TestFixture]
public partial class AriaStateTests
{
    [Test]
    public void Tabs_ShouldSayWhichOneIsSelected()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7Tabs<string>>(p => p
            .Add(x => x.Tabs, [new("a", "A"), new("b", "B")])
            .Add(x => x.Value, "b"));

        cut.FindAll("[role=tab]").Select(tab => tab.GetAttribute("aria-selected")).Should().Equal("false", "true");
    }

    [TestCase(false, "false")]
    [TestCase(true, "true")]
    public void MenuButton_ShouldAnnounceItsMenu(bool open, string expected)
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(Substitute.For<K7.Clients.Shared.Interfaces.ISpatialNavService>());

        var cut = ctx.Render<K7Menu>(p => p
            .Add(x => x.Open, open)
            .Add(x => x.ActivatorContent, Button("opener"))
            .Add(x => x.ChildContent, Button("inside")));

        var opener = cut.Find(".opener");
        opener.GetAttribute("aria-haspopup").Should().Be("menu");
        opener.GetAttribute("aria-expanded").Should().Be(expected);
        cut.Find(".inside").HasAttribute("aria-haspopup").Should().BeFalse();
    }

    [Test]
    public void States_ShouldNeverBeWrittenAsABool()
    {
        var root = new DirectoryInfo(NUnit.Framework.TestContext.CurrentContext.TestDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "K7.slnx")))
            root = root.Parent;
        root.Should().NotBeNull();

        var bare = Directory.EnumerateFiles(Path.Combine(root!.FullName, "src", "Clients"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => BareState().Matches(File.ReadAllText(file)).Select(match => $"{Path.GetFileName(file)}: {match.Value}"));

        bare.Should().BeEmpty();
    }

    // A state holding only a name, or a negation: aria-expanded="@_open", aria-hidden="@(!Shown)".
    [GeneratedRegex("""aria-(expanded|selected|pressed|checked|hidden|disabled|busy)="@(\w+|\(![^"?]*\))" """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex BareState();

    private static RenderFragment Button(string name) => builder =>
    {
        builder.OpenComponent<K7Button>(0);
        builder.AddAttribute(1, nameof(K7Button.Class), name);
        builder.CloseComponent();
    };
}
