namespace Rms.Staging;

public sealed class WorkspacePolicyTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("rms-workspace-");

    public WorkspacePolicyTests()
    {
        root.CreateSubdirectory("scripts");
        root.CreateSubdirectory(".git");
        Head("ref: refs/heads/master");
    }

    public void Dispose() => root.Delete(true);

    private void Head(string text) => File.WriteAllText(Path.Combine(root.FullName, ".git", "HEAD"), text + "\n");

    [Fact]
    public void ScheduledMaintenanceAcceptsAnyCheckedOutBranch()
    {
        OperationsPolicy.CheckRoot(root.FullName);
        OperationsPolicy.CheckWorkspace(root.FullName);
        Head("ref: refs/heads/codex/feature");
        Assert.Throws<InvalidDataException>(() => OperationsPolicy.CheckRoot(root.FullName));
        OperationsPolicy.CheckWorkspace(root.FullName);
        Head(new string('a', 40));
        OperationsPolicy.CheckWorkspace(root.FullName);
    }

    [Fact]
    public void WorkspaceMustBeALocalRepository()
    {
        File.Delete(Path.Combine(root.FullName, ".git", "HEAD"));
        Assert.Throws<InvalidDataException>(() => OperationsPolicy.CheckWorkspace(root.FullName));
        Assert.Throws<InvalidDataException>(() => OperationsPolicy.CheckWorkspace(@"\\server\share\repo"));
    }

    [Theory]
    [InlineData("gho_0123456789abcdefABCDEF0123456789abcd\r\n", "gho_0123456789abcdefABCDEF0123456789abcd")]
    [InlineData("github_pat_11ABCDEFG0123456789_abcdefghijklmnop", "github_pat_11ABCDEFG0123456789_abcdefghijklmnop")]
    [InlineData("", null)]
    [InlineData("short", null)]
    [InlineData("gho_0123456789abcdef 0123456789abcdef", null)]
    [InlineData("You are not logged into any GitHub hosts.", null)]
    [InlineData("gho_0123456789abcdef\nsecond-line-0123456789", null)]
    public void OnlyWellFormedCliTokensAreUsed(string output, string? expected) =>
        Assert.Equal(expected, OperationsPolicy.GitHubToken(output));
}
