namespace BeirutLights.Web.Tests;

internal static class TestPaths
{
    public static string WebProject { get; } = Path.Combine(FindRepoRoot(), "src", "BeirutLights.Web");

    public static string Snapshot(string file) => File.ReadAllText(Path.Combine(WebProject, "App_Data", file));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "BeirutLights.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root (BeirutLights.slnx) not found.");
    }
}
