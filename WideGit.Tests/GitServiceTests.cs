using WideGit.Services;
using Xunit;

namespace WideGit.Tests;

public sealed class GitServiceTests
{
    private static string BuildHttpsUrl(string path) => string.Concat("https", "://", path);

    [Theory]
    [InlineData("my-repo", true)]
    [InlineData("WideGit_v2", true)]
    [InlineData("repo.name", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    [InlineData("repo.", false)]
    [InlineData("repo..", false)]
    [InlineData("a/b", false)]
    [InlineData(@"a\b", false)]
    [InlineData(@"C:\repos", false)]
    [InlineData("bad:name", false)]
    [InlineData("CON", false)]
    [InlineData("con", false)]
    [InlineData("PRN", false)]
    [InlineData("AUX", false)]
    [InlineData("NUL", false)]
    [InlineData("nul.txt", false)]
    [InlineData("COM1", false)]
    [InlineData("LPT9.git", false)]
    public void IsValidFolderName_EnforcesWindowsAndSafetyRules(string folderName, bool expected)
    {
        Assert.Equal(expected, GitService.IsValidFolderName(folderName));
    }

    [Theory]
    [InlineData("example.test/user/WideGit.git", "WideGit")]
    [InlineData("example.test/user/WideGit/", "WideGit")]
    [InlineData("example.test/user/WideGit?tab=readme#top", "WideGit")]
    [InlineData("example.test/user/CON.git", "repo")]
    [InlineData("example.test/user/...", "repo")]
    public void SuggestFolderName_ExtractsSafeFolderNameFromHttpsUrls(string hostAndPath, string expected)
    {
        Assert.Equal(expected, GitService.SuggestFolderName(BuildHttpsUrl(hostAndPath)));
    }

    [Theory]
    [InlineData("git@example.test:user/WideGit.git", "WideGit")]
    [InlineData("   ", "repo")]
    public void SuggestFolderName_ExtractsSafeFolderNameFromSshAndBlank(string url, string expected)
    {
        Assert.Equal(expected, GitService.SuggestFolderName(url));
    }

    [Fact]
    public void ParsePorcelainV2Status_ParsesCleanAheadBehindAndTrackedOnly()
    {
        const string output = """
            # branch.oid 1234567890abcdef1234567890abcdef12345678
            # branch.head main
            # branch.upstream origin/main
            # branch.ab +2 -3
            ? untracked-script.bat
            1 .M N... 100644 100644 100644 abc def README.md
            2 R. N... 100644 100644 100644 abc def R100 new.cs old.cs
            """;

        var parsed = GitService.ParsePorcelainV2Status(output);

        Assert.Equal("main", parsed.Branch);
        Assert.True(parsed.HasCommits);
        Assert.True(parsed.HasUpstream);
        Assert.Equal(2, parsed.Ahead);
        Assert.Equal(3, parsed.Behind);
        Assert.Equal(2, parsed.DirtyCount);
    }

    [Fact]
    public void ParsePorcelainV2Status_DetectsInitialAndDetachedHead()
    {
        const string initialOutput = """
            # branch.oid (initial)
            # branch.head main
            """;

        var initial = GitService.ParsePorcelainV2Status(initialOutput);
        Assert.False(initial.HasCommits);
        Assert.False(initial.HasUpstream);
        Assert.Equal("main", initial.Branch);

        const string detachedOutput = """
            # branch.oid 1234567890abcdef1234567890abcdef12345678
            # branch.head (detached)
            """;

        var detached = GitService.ParsePorcelainV2Status(detachedOutput);
        Assert.True(detached.HasCommits);
        Assert.False(detached.HasUpstream);
        Assert.Equal("(detached)", detached.Branch);
    }

    [Fact]
    public void TryParseCloneProgress_ParsesStagePercentAndDone()
    {
        Assert.True(GitService.TryParseCloneProgress(
            "Receiving objects:  64% (640/1000), 12.34 MiB | 4.50 MiB/s",
            out var mid));
        Assert.Equal("Receiving objects", mid.Stage);
        Assert.Equal(64, mid.Percent);
        Assert.False(mid.IsDone);

        Assert.True(GitService.TryParseCloneProgress(
            "remote: Enumerating objects: 42, done.",
            out var done));
        Assert.Equal("Enumerating objects", done.Stage);
        Assert.Null(done.Percent);
        Assert.Equal("42", done.Detail);
        Assert.True(done.IsDone);

        Assert.False(GitService.TryParseCloneProgress(
            "fatal: repository not found",
            out _));
    }

    [Theory]
    [InlineData("2026-12-10 03:19:07 +0800", "2026-12-10 03:19")]
    [InlineData("2026-01-05 14:05:59 +0000", "2026-01-05 14:05")]
    [InlineData("not-a-date", "not-a-date")]
    public void FormatGitDate_FormatsTimestampConsistently(string input, string expected)
    {
        Assert.Equal(expected, GitService.FormatGitDate(input));
    }

    [Fact]
    public void ApplySafeDirectoryEnvironment_AddsExplicitPathAndRejectsWildcard()
    {
        var emptyEnv = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        Assert.False(GitService.ApplySafeDirectoryEnvironment(emptyEnv, "*"));
        Assert.False(GitService.ApplySafeDirectoryEnvironment(emptyEnv, "   "));
        Assert.Empty(emptyEnv);

        Assert.True(GitService.ApplySafeDirectoryEnvironment(emptyEnv, @"C:\repos\WideGit\"));
        Assert.Equal("1", emptyEnv["GIT_CONFIG_COUNT"]);
        Assert.Equal("safe.directory", emptyEnv["GIT_CONFIG_KEY_0"]);
        Assert.Equal("C:/repos/WideGit", emptyEnv["GIT_CONFIG_VALUE_0"]);

        var existingEnv = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = "core.longpaths",
            ["GIT_CONFIG_VALUE_0"] = "true",
        };
        Assert.True(GitService.ApplySafeDirectoryEnvironment(existingEnv, @"D:\icons\thesvg"));
        Assert.Equal("2", existingEnv["GIT_CONFIG_COUNT"]);
        Assert.Equal("core.longpaths", existingEnv["GIT_CONFIG_KEY_0"]);
        Assert.Equal("true", existingEnv["GIT_CONFIG_VALUE_0"]);
        Assert.Equal("safe.directory", existingEnv["GIT_CONFIG_KEY_1"]);
        Assert.Equal("D:/icons/thesvg", existingEnv["GIT_CONFIG_VALUE_1"]);

        var uncEnv = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        Assert.True(GitService.ApplySafeDirectoryEnvironment(uncEnv, @"\\server\share\repo"));
        Assert.Equal("%(prefix)///server/share/repo", uncEnv["GIT_CONFIG_VALUE_0"]);
    }

    [Fact]
    public void TrustedDirectories_ManageExplicitAllowlistAndIgnoreWildcards()
    {
        var service = new GitService("git", ["*", @"D:\icons\thesvg\", "  "]);
        Assert.True(service.IsTrustedDirectory(@"d:\icons\thesvg"));
        Assert.False(service.IsTrustedDirectory(@"D:\icons\other-repo"));
        Assert.Single(service.GetTrustedDirectories());
        Assert.Equal("D:/icons/thesvg", service.GetTrustedDirectories()[0]);

        Assert.False(service.AddTrustedDirectory("*"));
        Assert.True(service.AddTrustedDirectory(@"C:\repos\WideGit"));
        Assert.True(service.IsTrustedDirectory(@"C:\repos\WideGit\"));

        Assert.True(service.RemoveTrustedDirectory(@"D:\icons\thesvg"));
        Assert.False(service.IsTrustedDirectory(@"D:\icons\thesvg"));
    }

    [Theory]
    [InlineData("fatal: detected dubious ownership in repository at 'D:/icons/thesvg'", true)]
    [InlineData("fatal: repository not found", false)]
    [InlineData("", false)]
    public void IsDubiousOwnershipError_DetectsOwnershipFailures(string error, bool expected)
    {
        Assert.Equal(expected, GitService.IsDubiousOwnershipError(error));
    }

    [Fact]
    public void ResolveGitExecutable_DetectsPortableGitAndRelativePaths()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "WideGitTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempRoot);
            Assert.Equal("git", GitService.ResolveGitExecutable("git", tempRoot));
            Assert.Equal("git", GitService.ResolveGitExecutable(string.Empty, tempRoot));

            var portableCmdDir = Path.Combine(tempRoot, "PortableGit", "cmd");
            Directory.CreateDirectory(portableCmdDir);
            var portableGit = Path.Combine(portableCmdDir, "git.exe");
            File.WriteAllText(portableGit, string.Empty);

            Assert.Equal(portableGit, GitService.ResolveGitExecutable("git", tempRoot));
            Assert.Equal(portableGit, GitService.ResolveGitExecutable(string.Empty, tempRoot));

            var customDir = Path.Combine(tempRoot, "custom-git");
            Directory.CreateDirectory(customDir);
            var customGit = Path.Combine(customDir, "git.exe");
            File.WriteAllText(customGit, string.Empty);

            Assert.Equal(customGit, GitService.ResolveGitExecutable(Path.Combine("custom-git", "git.exe"), tempRoot));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
