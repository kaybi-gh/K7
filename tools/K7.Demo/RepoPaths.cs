namespace K7.Demo;

/// <summary>Where the files of the repository are, whatever folder the tool is run from.</summary>
internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Tool { get; } = Path.Combine(Root, "tools", "K7.Demo");

    /// <summary>Pictures of the app, for the website, the documentation and the README.</summary>
    public static string Captures { get; } = Path.Combine(Root, "site", "src", "captures");

    /// <summary>Made-up posters and covers of the landing page.</summary>
    public static string Drawings { get; } = Path.Combine(Root, "site", "src", "img");

    public static string Template(string name) => Path.Combine(Tool, "templates", name);

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "K7.slnx")))
                return folder.FullName;
        }

        // Built elsewhere (--artifacts-path): the current folder is then inside the repository.
        for (var folder = new DirectoryInfo(Environment.CurrentDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "K7.slnx")))
                return folder.FullName;
        }

        throw new DemoException("K7.slnx not found. Run this from inside the repository.");
    }
}
