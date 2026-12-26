#:sdk Microsoft.NET.Sdk.Web
#:package Markdig@0.41.3
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

// Builds the K7 website (landing page and documentation) into site/dist.
// Run it with: dotnet run site/build.cs
// To see it on http://localhost:4177, built again at each change: dotnet run site/build.cs -- --serve

using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Extensions.FileProviders;

const string Repository = "https://github.com/kaybi-gh/K7";

// The documentation is read where it lives. Only the order and the short names are set here.
(string Group, (string Source, string Slug, string Name)[] Pages)[] groups =
[
    ("Use K7",
    [
        ("docs/user/guide.md", "guide", "Using K7")
    ]),
    ("Run a server",
    [
        ("docs/admin/install.md", "install", "Install"),
        ("docs/admin/configuration.md", "configuration", "Configuration"),
        ("docs/admin/operating.md", "operating", "Operating"),
        ("docs/admin/backup-and-troubleshooting.md", "backup-and-troubleshooting", "Backup and fixes"),
        ("tools/K7.Import/README.md", "import", "Import tool")
    ]),
    ("Develop",
    [
        ("CONTRIBUTING.md", "contributing", "Contributing"),
        ("docs/dev/architecture.md", "architecture", "Architecture"),
        ("docs/dev/developing.md", "developing", "Developing"),
        ("docs/dev/design.md", "design", "Design"),
        ("docs/dev/video-playback.md", "video-playback", "Video playback"),
        ("docs/dev/playback-bookmarks.md", "playback-bookmarks", "Playback bookmarks"),
        ("docs/dev/recommendations.md", "recommendations", "Recommendations"),
        ("docs/dev/discovery.md", "discovery", "Discovery"),
        ("docs/dev/public-shares.md", "public-shares", "Public shares"),
        ("docs/dev/retrospective.md", "retrospective", "Retrospective"),
        ("docs/dev/releasing.md", "releasing", "Releasing")
    ])
];

var site = Path.GetDirectoryName(ScriptPath())!;
var root = Path.GetDirectoryName(site)!;
var source = Path.Combine(site, "src");
var output = Path.Combine(site, "dist");
var errors = new List<string>();

var version = "";

if (args.Contains("--serve"))
{
    Serve();
    return 0;
}

return Build(clean: true) ? 0 : 1;

bool Build(bool clean)
{
    errors.Clear();
    if (clean && Directory.Exists(output))
        Directory.Delete(output, recursive: true);

    version = Regex.Match(Read("Directory.Build.props"), "<Version>(.*?)</Version>").Groups[1].Value;
    CopyAssets();
    BuildLanding();
    BuildDocs();

    foreach (var error in errors)
        Console.Error.WriteLine($"error: {error}");
    if (errors.Count == 0)
        Console.WriteLine($"Site built in {output}");
    return errors.Count == 0;
}

// The site on this computer, built again when a text, a picture or a style changes. Online, nginx serves the same files.
void Serve()
{
    var changed = new AutoResetEvent(true);
    var watchers = new[] { "site/src", "docs", "src/Clients/Shared/UI/wwwroot/css" }.Select(folder => Watch(folder, "*", true))
        .Append(Watch("", "CONTRIBUTING.md", false)).ToList();

    var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = site });
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
    builder.WebHost.UseUrls($"http://localhost:{Environment.GetEnvironmentVariable("PORT") ?? "4177"}");
    var app = builder.Build();

    Rebuild(clean: true);
    var files = new PhysicalFileProvider(output);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = files,
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
    });
    app.Start();
    Console.WriteLine($"Site on {app.Urls.First()}");

    new Thread(() => { while (true) Rebuild(clean: false); }) { IsBackground = true }.Start();
    app.WaitForShutdown();
    watchers.ForEach(w => w.Dispose());

    // Waits for a change, then for the editor to finish writing. The pages stay in place while they are built again.
    void Rebuild(bool clean)
    {
        changed.WaitOne();
        while (changed.WaitOne(200))
        {
        }

        try
        {
            Build(clean);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"error: {exception.Message}");
        }
    }

    FileSystemWatcher Watch(string folder, string filter, bool deep)
    {
        var watcher = new FileSystemWatcher(Path.Combine(root, folder), filter) { IncludeSubdirectories = deep };
        watcher.Changed += (_, _) => changed.Set();
        watcher.Created += (_, _) => changed.Set();
        watcher.Deleted += (_, _) => changed.Set();
        watcher.Renamed += (_, _) => changed.Set();
        watcher.EnableRaisingEvents = true;
        return watcher;
    }
}

string Read(string path) => File.ReadAllText(Path.Combine(root, path));

void Write(string path, string content)
{
    var full = Path.Combine(output, path);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    File.WriteAllText(full, path.EndsWith(".html") ? Stamp(content) : content);
}

// The address of a script or a style changes with its content: a browser never mixes a new page with an old script.
string Stamp(string text) => Regex.Replace(text, @"(assets/)(\w+\.(?:css|js))""", m =>
{
    var file = Path.Combine(output, "assets", m.Groups[2].Value);
    return File.Exists(file)
        ? $"{m.Groups[1].Value}{m.Groups[2].Value}?v={Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)))[..8]}\""
        : m.Value;
});

void Copy(string from, string to)
{
    var full = Path.Combine(output, to);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    File.Copy(from, full, overwrite: true);
}

void CopyAssets()
{
    foreach (var file in new[] { "img", "captures" }.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(source, folder))))
        Copy(file, $"assets/img/{Path.GetFileName(file)}");

    foreach (var name in new[] { "site.css", "docs.css", "site.js", "scene.js", "docs.js", "top.js" })
        Copy(Path.Combine(source, name), $"assets/{name}");

    var ui = Path.Combine(root, "src/Clients/Shared/UI/wwwroot");
    foreach (var font in new[] { "epilogue-latin-700", "epilogue-latin-900", "manrope-latin-400", "manrope-latin-500", "manrope-latin-700" })
        Copy(Path.Combine(ui, "lib/fonts", font.Split('-')[0], "files", $"{font}-normal.woff2"), $"assets/fonts/{font}.woff2");

    // The tokens of the app itself: the mock-ups and the docs follow the product.
    var css = new[] { "tokens.css", "themes/default-dark.css", "themes/default-light.css" }
        .Select(name => File.ReadAllText(Path.Combine(ui, "css", name)));
    Write("assets/k7.css", string.Join('\n', css) + File.ReadAllText(Path.Combine(source, "top.css")));

    // The same icons as the app, in the tab and on a home screen.
    Copy(Path.Combine(ui, "assets/favicon.svg"), "assets/img/favicon.svg");
    Copy(Path.Combine(ui, "assets/icon.png"), "assets/img/icon.png");
}

void BuildLanding()
{
    BuildPage("index.html", [("fr", "", ""), ("en", "en/", "../")]);
}

void BuildPage(string name, (string Language, string Folder, string Prefix)[] languages)
{
    var template = File.ReadAllText(Path.Combine(source, name))
        .Replace("{{request}}", File.ReadAllText(Path.Combine(source, "scenes/request.svg")))
        .Replace("{{town}}", File.ReadAllText(Path.Combine(source, "scenes/town.svg")))
        .Replace("{{house-you}}", File.ReadAllText(Path.Combine(source, "scenes/house-you.svg")))
        .Replace("{{house-friends}}", File.ReadAllText(Path.Combine(source, "scenes/house-friends.svg")))
        .Replace("{{banner}}", File.ReadAllText(Path.Combine(source, "banner.html")))
        .Replace("{{scene}}", File.ReadAllText(Path.Combine(source, "scenes/salon.svg")).Replace("{{tapes}}", Tapes()))
        .Replace("{{themes}}", Themes())
        .Replace("{{github}}", File.ReadAllText(Path.Combine(source, "github.html")).Trim())
        .Replace("{{version}}", version)
        .Replace("{{repository}}", Repository);

    // Both languages sit side by side in the template: [[francais||english]].
    foreach (var (language, folder, prefix) in languages)
    {
        var html = Regex.Replace(template, @"\[\[(.*?)\|\|(.*?)\]\]", m => language == "fr" ? Regex.Replace(m.Groups[1].Value, " ([:?!])", "\u00a0$1") : m.Groups[2].Value, RegexOptions.Singleline)
            .Replace("{{lang}}", language)
            .Replace("{{root}}", prefix)
            .Replace("{{other}}", language == "fr" ? "en/" : "../");
        Write($"{folder}{name}", html);
    }
}

// The palettes come from the C# source, so a theme added to K7 shows up on the site.
string Themes()
{
    var code = Read("src/Shared/K7.Shared/Theming/BuiltInThemes.cs");
    var ids = Regex.Matches(code, "const string (\\w+) = \"([^\"]+)\"").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
    var names = new[] { "", ".en" }.Select(suffix => Regex
        .Matches(Read($"src/Clients/Shared/UI/Resources/Components/K7ThemePicker{suffix}.resx"), "name=\"ThemeName_([^\"]+)\"[^>]*>\\s*<value>(.*?)</value>")
        .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value)).ToArray();

    var themes = Regex.Matches(code, @"new\((\w+|""[^""]+""), new ThemePaletteDto\s*\{(.*?)\}\)", RegexOptions.Singleline).Select(m =>
    {
        var id = m.Groups[1].Value.Trim('"');
        id = ids.GetValueOrDefault(id, id);
        var colors = Regex.Matches(m.Groups[2].Value, "(\\w+) = \"(#[0-9a-fA-F]{6})\"")
            .ToDictionary(c => JsonNamingPolicy.CamelCase.ConvertName(c.Groups[1].Value), c => c.Groups[2].Value);
        return new { id, name = $"[[{names[0].GetValueOrDefault(id, id)}||{names[1].GetValueOrDefault(id, id)}]]", dark = m.Groups[2].Value.Contains("IsDark = true"), colors };
    }).ToList();

    if (themes.Count == 0)
        errors.Add("no theme found in BuiltInThemes.cs");

    return JsonSerializer.Serialize(themes, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}

// The shelf: five rows of cassettes, always the same ones since the seed is fixed.
static string Tapes()
{
    string[] shells = ["#1d1b1a", "#26211f", "#1d1b1a", "#2b2523", "#7a2f22", "#234a52", "#c98a2b"];
    string[] labels = ["#efe3c8", "#e8a33b", "#d5512f", "#7fb0a6", "#efe3c8", "#f3cf7a"];
    var random = new Random(7);
    var svg = new StringBuilder();
    for (var row = 0; row < 5; row++)
    {
        var floor = 250 + row * 128;
        var x = 146.0;
        while (x < 696)
        {
            // The gap left by the cassette the child is taking.
            if (row == 1 && x > 640)
                break;
            if (random.Next(17) == 0)
            {
                x += 26;
                continue;
            }

            var width = 19 + random.Next(4);
            var height = 88 + random.Next(3) * 5;
            var tilt = random.Next(15) == 0 ? 5 : 0;
            var label = labels[random.Next(labels.Length)];
            svg.Append($"<g transform='translate({x:0} {floor}) rotate({tilt})'><rect y='-{height}' width='{width}' height='{height}' rx='1.5' fill='{shells[random.Next(shells.Length)]}'/>");
            svg.Append($"<rect x='3' y='-{height - 12}' width='{width - 6}' height='{height - 34}' fill='{label}'/><path d='M{width / 2} -{height - 20}v{20 + random.Next(26)}' stroke='#2a2220' stroke-width='2.4' stroke-dasharray='7 3 4 3' opacity='.7'/>");
            svg.Append($"<path d='M1 -{height - 1}v{height - 2}' stroke='#fff' opacity='.16'/></g>");
            x += width + 1.5 + tilt;
        }
    }

    return svg.ToString();
}

void BuildDocs()
{
    var pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables().UseTaskLists().UseAutoLinks().UseGenericAttributes()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .Build();
    var pages = groups.SelectMany(g => g.Pages).ToList();
    var slugs = pages.ToDictionary(p => p.Source, p => p.Slug);
    slugs["docs/README.md"] = "index";
    var parsed = pages.ToDictionary(p => p.Slug, p => Markdown.Parse(Read(p.Source), pipeline));
    var anchors = parsed.ToDictionary(p => p.Key, p => p.Value.Descendants<HeadingBlock>().Select(h => h.GetAttributes().Id).ToHashSet());
    var template = File.ReadAllText(Path.Combine(source, "docs.html")).Replace("{{github}}", File.ReadAllText(Path.Combine(source, "github.html")).Trim()).Replace("{{version}}", version).Replace("{{repository}}", Repository);
    var search = new List<object>();

    // A guide added to docs/ must be listed above, or nobody will find it here.
    foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
        if (!slugs.ContainsKey(relative))
            errors.Add($"{relative} is not listed in site/build.cs");
    }

    for (var i = 0; i < pages.Count; i++)
    {
        var page = pages[i];
        var document = parsed[page.Slug];
        foreach (var link in document.Descendants<LinkInline>())
            link.Url = Rewrite(link.Url, page.Source, page.Slug);

        var headings = document.Descendants<HeadingBlock>().ToList();
        var title = headings.Count > 0 ? Text(headings[0]) : page.Name;
        AddToSearch(document, page, title);
        var body = Regex.Replace(Diagrams(document.ToHtml(pipeline)), "<table.*?</table>", m => $"<div class=\"wide\" tabindex=\"0\">{m.Value}</div>", RegexOptions.Singleline);

        var toc = string.Concat(headings.Where(h => h.Level is 2 or 3)
            .Select(h => $"<a class=\"l{h.Level}\" href=\"#{h.GetAttributes().Id}\">{WebUtility.HtmlEncode(Text(h))}</a>"));
        var pager = (i > 0 ? $"<a href=\"{pages[i - 1].Slug}.html\"><small>Previous</small>{pages[i - 1].Name}</a>" : "<span></span>")
            + (i < pages.Count - 1 ? $"<a class=\"next\" href=\"{pages[i + 1].Slug}.html\"><small>Next</small>{pages[i + 1].Name}</a>" : "");
        Write($"docs/{page.Slug}.html", Page(title, page.Slug, body, toc, pager, $"<a class=\"edit\" href=\"{Repository}/edit/main/{page.Source}\">Edit this page on GitHub</a>"));
    }

    var index = string.Concat(groups.Select(g => $"<section><h2>{g.Group}</h2>" + string.Concat(g.Pages.Select(p =>
        $"<a href=\"{p.Slug}.html\"><b>{p.Name}</b><span>{WebUtility.HtmlEncode(string.Join(", ", parsed[p.Slug].Descendants<HeadingBlock>().Where(h => h.Level == 2).Take(4).Select(Text)))}</span></a>")) + "</section>"));
    Write("docs/index.html", Page("Documentation", "index", $"<h1>Documentation</h1><div class=\"index\">{index}</div>", "", "", ""));
    Write("docs/search.json", JsonSerializer.Serialize(search));

    string Page(string title, string slug, string body, string toc, string pager, string edit)
    {
        var nav = string.Concat(groups.Select(g => $"<h2>{g.Group}</h2>" + string.Concat(g.Pages.Select(p =>
            $"<a href=\"{p.Slug}.html\"{(p.Slug == slug ? " aria-current=\"page\"" : "")}>{p.Name}</a>"))));
        return template.Replace("{{title}}", WebUtility.HtmlEncode(title)).Replace("{{nav}}", nav).Replace("{{toc}}", toc)
            .Replace("{{pager}}", pager).Replace("{{edit}}", edit).Replace("{{body}}", body);
    }

    // Links between guides stay on the site. Links to anything else in the repository go to GitHub.
    string? Rewrite(string? url, string from, string slug)
    {
        if (string.IsNullOrEmpty(url) || Regex.IsMatch(url, "^[a-z][a-z0-9+.-]*:"))
            return url;

        var parts = url.Split('#', 2);
        var anchor = parts.Length > 1 ? parts[1] : null;
        var target = slug;
        if (parts[0].Length > 0)
        {
            var full = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(from)!, parts[0]));
            var relative = Path.GetRelativePath(root, full).Replace('\\', '/').TrimEnd('/');
            if (!slugs.TryGetValue(relative, out target!))
            {
                var isDirectory = Directory.Exists(full);
                if (!isDirectory && !File.Exists(full))
                    errors.Add($"{from}: broken link {url}");
                return $"{Repository}/{(isDirectory ? "tree" : "blob")}/main/{relative}{(anchor is null ? "" : $"#{anchor}")}";
            }
        }

        if (anchor is not null && anchors.TryGetValue(target, out var known) && !known.Contains(anchor))
            errors.Add($"{from}: no heading for {url}");
        return parts[0].Length == 0 ? url : $"{target}.html{(anchor is null ? "" : $"#{anchor}")}";
    }

    void AddToSearch(MarkdownDocument document, (string Source, string Slug, string Name) page, string title)
    {
        var heading = title;
        var id = "";
        var text = new StringBuilder();
        foreach (var block in document)
        {
            if (block is HeadingBlock h)
            {
                Flush();
                heading = Text(h);
                id = h.Level == 1 ? "" : h.GetAttributes().Id ?? "";
                continue;
            }

            foreach (var leaf in block is LeafBlock single ? [single] : ((ContainerBlock)block).Descendants<LeafBlock>())
                text.Append(leaf is CodeBlock code ? code.Lines.ToString() : Text(leaf)).Append(' ');
        }

        Flush();

        void Flush()
        {
            if (text.Length > 0 || id.Length > 0)
                search.Add(new { p = page.Name, h = heading, u = $"{page.Slug}.html{(id.Length > 0 ? $"#{id}" : "")}", t = Regex.Replace(text.ToString(), @"\s+", " ").Trim() });
            text.Clear();
        }
    }
}

// The guides only use small Mermaid sequence diagrams: they become a list of steps, without any script.
static string Diagrams(string html) => Regex.Replace(html, "<(pre|div)[^>]*>(?:<code class=\"language-mermaid\">)?\\s*sequenceDiagram(.*?)(?:</code>)?</\\1>", m =>
{
    var lines = m.Groups[2].Value;
    var names = Regex.Matches(lines, @"participant (\w+)(?: as (.+))?").ToDictionary(p => p.Groups[1].Value, p => p.Groups[2].Success ? p.Groups[2].Value.Trim() : p.Groups[1].Value);
    var steps = Regex.Matches(lines, @"(\w+)--?(?:&gt;&gt;|>>)(\w+): (.+)")
        .Select(s => $"<li><b>{names[s.Groups[1].Value]}</b> <i>to</i> <b>{names[s.Groups[2].Value]}</b><span>{s.Groups[3].Value.Trim()}</span></li>");
    return $"<ol class=\"sequence\">{string.Concat(steps)}</ol>";
}, RegexOptions.Singleline);

static string Text(LeafBlock block) => string.Concat(block.Inline?.Descendants().Select(i => i switch
{
    LiteralInline literal => literal.Content.ToString(),
    CodeInline code => code.Content,
    LineBreakInline => " ",
    _ => ""
}) ?? []);

static string ScriptPath([CallerFilePath] string path = "") => path;
