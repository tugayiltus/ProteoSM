using System.Text.RegularExpressions;

namespace ProteoSM.Application.Tests;

/// <summary>
/// The former product names TGYSM and Proteone stay only in history: accepted decisions, plans, release evidence, applied
/// migrations and the tests of those migrations (ADR-0058). The umbrella brand ProteONE, written exactly so, is not a
/// former name.
/// </summary>
public sealed partial class FormerProductNameTests
{
    private const string Migrations = "backend/src/ProteoSM.Infrastructure/Persistence/Migrations/";

    private static readonly string[] SearchedPaths = ["backend/src", "backend/tests", "deploy", "frontend/src", "frontend/e2e", "frontend/guide", "frontend/index.html", "frontend/admin", "frontend/public", "frontend/vite.config.ts", "frontend/playwright.config.ts", "docs", "tools", ".github", "Dockerfile", "CLAUDE.md", "README.md", "SECURITY.md", "capabilities.md", "proteosm.md", "frontend/CLAUDE.md"];

    private static readonly string[] SkippedFolders = ["bin", "obj", "node_modules", "certs"];

    /// <summary>Settings of this machine, not part of the repository (git-ignored).</summary>
    private const string LocalSettings = "deploy/.env";

    private static readonly string[] BinaryExtensions = [".png", ".pdf"];

    /// <summary>History: accepted decisions, plans, release evidence and applied migrations.</summary>
    private static readonly string[] HistoryFolders =
    [
        "docs/adr/",
        "docs/superpowers/",
        "docs/release/",
        Migrations,
    ];

    private static readonly string[] AllowedFiles =
    [
        // Tests of applied migrations that replaced a former name in stored rows, and this guard.
        "backend/tests/ProteoSM.Api.IntegrationTests/Persistence/ProteoneBrandMigrationTests.cs",
        "backend/tests/ProteoSM.Api.IntegrationTests/Persistence/ProteoSMEmailDefaultsMigrationTests.cs",
        "backend/tests/ProteoSM.Application.Tests/FormerProductNameTests.cs",
    ];

    [GeneratedRegex(@"(?i:tgysm)|(?!ProteONE)(?i:proteone)", RegexOptions.CultureInvariant)]
    private static partial Regex FormerName();

    [Theory]
    [InlineData("Proteone", true)]
    [InlineData("a Proteone stack", true)]
    [InlineData("PROTEONE_SUBNET", true)]
    [InlineData("proteone-api", true)]
    [InlineData("proteone.localhost", true)]
    [InlineData("ProteoneBrand", true)]
    [InlineData("Tgysm.AuthSettings", true)]
    [InlineData("TGYSM", true)]
    [InlineData("ProteONE", false)]
    [InlineData("ProteoSM by ProteONE", false)]
    [InlineData("ProteoSM", false)]
    public void The_pattern_matches_every_spelling_of_a_former_name_but_not_the_umbrella_brand(string text, bool matches) =>
        Assert.Equal(matches, FormerName().IsMatch(text));

    [Fact]
    public void Former_names_appear_only_in_history_and_migration_tests()
    {
        var found = Files()
            .Where(file => FormerName().IsMatch(file) || FormerName().IsMatch(File.ReadAllText(Path.Combine(RepositoryPaths.Root, file))))
            .Order(StringComparer.Ordinal)
            .ToList();

        var unexpected = found.Where(file => !AllowedFiles.Contains(file) && !HistoryFolders.Any(folder => file.StartsWith(folder, StringComparison.Ordinal))).ToList();

        Assert.Empty(unexpected);
        Assert.Empty(AllowedFiles.Except(found));
    }

    private static IEnumerable<string> Files() =>
        from searched in SearchedPaths
        let path = Path.Combine(RepositoryPaths.Root, searched)
        from file in File.Exists(path) ? [path] : Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
        let relative = Path.GetRelativePath(RepositoryPaths.Root, file).Replace(Path.DirectorySeparatorChar, '/')
        where relative != LocalSettings && !BinaryExtensions.Contains(Path.GetExtension(relative)) && !relative.Split('/').Any(SkippedFolders.Contains)
        select relative;
}
