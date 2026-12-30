using System.Text.Json;
using System.Xml.Linq;

namespace Rms.Staging;

public sealed class ManagerChangesTests
{
    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RestaurantManagementSystem.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    private static string Compare(string status, params object[] files) =>
        JsonSerializer.Serialize(new { status, files });

    [Theory]
    [InlineData("src/RestaurantManagementSystem.StagingManager/ReleasePanel.cs", true)]
    [InlineData("src/RestaurantManagementSystem.StagingManager/MainWindow.xaml", true)]
    [InlineData("src/RestaurantManagementSystem.Operations.Core/Lifecycle.cs", true)]
    [InlineData("src/RestaurantManagementSystem.Manager.Core/DockerPaths.cs", true)]
    [InlineData("docker-compose.staging.yml", true)]
    [InlineData("scripts/deploy.ps1", true)]
    [InlineData(".github/workflows/ci.yml", true)]
    [InlineData("src/RestaurantManagementSystem.Client/src/App.tsx", false)]
    [InlineData("src/RestaurantManagementSystem.API/Program.cs", false)]
    [InlineData("src/RestaurantManagementSystem.Manager.Core/ReleasePolicy.cs", false)]
    [InlineData("docs/staging-manager.md", false)]
    [InlineData("scripts/windows-kit.ps1", false)]
    [InlineData("docker-compose.restaurant.yml", false)]
    [InlineData("src/RestaurantManagementSystem.StagingManagerX/File.cs", false)]
    public void ClassifiesManagerInputs(string path, bool affects) => Assert.Equal(affects, ManagerChanges.Affects(path));

    // Fails when a new embedded resource, linked file or project reference is not covered.
    [Fact]
    public void EveryProjectInputIsCovered()
    {
        var root = Root();
        var project = Path.Combine(root, "src", "RestaurantManagementSystem.StagingManager");
        var inputs = new List<string>();
        string Relative(string baseDir, string include) =>
            Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(baseDir,
                include.Replace("$(MSBuildThisFileDirectory)", "")))).Replace('\\', '/');
        foreach (var file in new[] { "RestaurantManagementSystem.StagingManager.csproj", "TaskTemplates.props" })
            foreach (var item in XDocument.Load(Path.Combine(project, file)).Descendants()
                .Where(e => e.Name.LocalName is "EmbeddedResource" or "Compile" or "None" or "Content" or "ProjectReference"))
            {
                var include = item.Attribute("Include")?.Value;
                if (include == null) continue;
                var path = Relative(project, include);
                inputs.Add(item.Name.LocalName == "ProjectReference" ? Path.GetDirectoryName(path)!.Replace('\\', '/') + "/" : path);
            }
        foreach (var reference in XDocument.Load(Path.Combine(root, "src", "RestaurantManagementSystem.Operations.Core",
            "RestaurantManagementSystem.Operations.Core.csproj")).Descendants().Where(e => e.Name.LocalName == "ProjectReference"))
            inputs.Add(Relative(Path.Combine(root, "src", "RestaurantManagementSystem.Operations.Core"), reference.Attribute("Include")!.Value));
        Assert.Contains("docker-compose.staging.yml", inputs);
        Assert.All(inputs, input => Assert.True(ManagerChanges.Affects(input), $"Not covered: {input}"));
    }

    [Fact]
    public void SkipsOnlyWhenGitHubProvesNoManagerChange()
    {
        Assert.False(ManagerChanges.Changed(Compare("identical")));
        Assert.False(ManagerChanges.Changed(Compare("ahead",
            new { filename = "src/RestaurantManagementSystem.Client/src/App.tsx" },
            new { filename = "docs/manager.md" })));
        Assert.True(ManagerChanges.Changed(Compare("ahead",
            new { filename = "docs/manager.md" }, new { filename = "docker-compose.staging.yml" })));
        Assert.True(ManagerChanges.Changed(Compare("ahead",
            new { filename = "src/Other/Moved.cs", previous_filename = "src/RestaurantManagementSystem.StagingManager/Moved.cs" })));
    }

    [Theory]
    [InlineData("behind")]
    [InlineData("diverged")]
    [InlineData("ahead-empty")]
    [InlineData("truncated")]
    [InlineData("malformed")]
    [InlineData("no-files")]
    [InlineData("bad-name")]
    public void AnythingUnclearDownloads(string kind)
    {
        var docs = new { filename = "docs/manager.md" };
        var json = kind switch
        {
            "ahead-empty" => Compare("ahead"),
            "truncated" => Compare("ahead", Enumerable.Repeat<object>(docs, 300).ToArray()),
            "malformed" => "{",
            "no-files" => """{"status":"ahead"}""",
            "bad-name" => """{"status":"ahead","files":[{"filename":7}]}""",
            _ => Compare(kind, docs)
        };
        Assert.True(ManagerChanges.Changed(json));
    }
}
