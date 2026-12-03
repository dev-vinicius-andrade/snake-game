namespace Domain.Game.Tests.MagicNumbers;

/// <summary>
/// No rule hides in code as a bare number (docs/research/CONFIG_ENGINE.md, 2.7; docs/GAME_SETTINGS.md, "Magic numbers"): the rules of
/// <c>Domain.Game/Rules</c>, the services and the simulation of <c>Domain.Game</c> that run them, and the game server's services and workers take their
/// numbers from settings records, or the number is on the allow-list <c>MagicNumbers.allow</c> with the reason it stays.
/// </summary>
public sealed class MagicNumberSweepTests
{
    /// <summary>The folders swept, under <c>src</c>: every folder of the game that holds or runs a rule.</summary>
    public static readonly IReadOnlyList<string> Swept =
    [
        "Domain/Domain.Game/Rules", "Domain/Domain.Game/Services", "Domain/Domain.Game/Simulation",
        "Application/Application.Game.Server/Services", "Application/Application.Game.Server/Workers",
    ];

    private static string Source { get; } = FindSource();

    private static string AllowListPath => Path.Combine(Source, "Tests", "Domain.Game.Tests", "MagicNumbers", "MagicNumbers.allow");

    private static string FindSource()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "SnakeGame.sln"))) return directory.FullName;
        throw new InvalidOperationException("The src folder (SnakeGame.sln) was not found above the test's folder.");
    }

    [Fact]
    public void Sweep_FindsNoNumberOutsideTheSettingsAndTheAllowList()
    {
        var allowed = MagicNumberSweep.ReadAllowList(AllowListPath);

        var magic = Swept.SelectMany(folder => MagicNumberSweep.Scan(Source, folder))
            .Where(found => !allowed.Any(exception => exception.Allows(found)))
            .ToArray();

        Assert.True(magic.Length == 0,
            "Numbers that look like rules, outside a settings record: move each into its settings group ([Setting], docs/GAME_SETTINGS.md), " +
            "or add it to src/Tests/Domain.Game.Tests/MagicNumbers/MagicNumbers.allow as 'file | literal or /regex/ | reason'.\n" +
            string.Join('\n', magic.Select(found => found.ToString())));
    }

    [Fact]
    public void AllowList_EveryEntryNamesASweptFileThatExists_AndSaysWhy()
    {
        var allowed = MagicNumberSweep.ReadAllowList(AllowListPath);

        Assert.NotEmpty(allowed);
        Assert.All(allowed, exception =>
        {
            Assert.True(File.Exists(Path.Combine(Source, exception.File)), $"line {exception.Line}: {exception.File} does not exist.");
            Assert.Contains(Swept, folder => exception.File.StartsWith(folder + "/", StringComparison.Ordinal));
            Assert.True(exception.Reason.Length >= 5, $"line {exception.Line}: say why the number stays.");
        });
    }

    [Fact]
    public void AllowList_HasNoDeadEntry_EveryEntryAllowsANumberTheSweepFinds()
    {
        var allowed = MagicNumberSweep.ReadAllowList(AllowListPath);
        var found = Swept.SelectMany(folder => MagicNumberSweep.Scan(Source, folder)).ToArray();

        var dead = allowed.Where(exception => !found.Any(exception.Allows)).ToArray();

        Assert.True(dead.Length == 0,
            "Entries of MagicNumbers.allow that allow nothing (the number or the constant is gone, or moved into a settings record): delete them.\n" +
            string.Join('\n', dead.Select(exception => $"line {exception.Line}: {exception.File} | {exception.Pattern}")));
    }

    [Fact]
    public void Swept_TheFoldersWhereRulesRun_ForTheGameAndTheGameServer()
    {
        Assert.Contains("Domain/Domain.Game/Services", Swept);
        Assert.Contains("Application/Application.Game.Server/Workers", Swept);
        Assert.All(Swept, folder => Assert.True(Directory.Exists(Path.Combine(Source, folder)), folder));
    }

    [Fact]
    public void ScanText_FindsANewBareNumber()
    {
        var found = MagicNumberSweep.ScanText("Rules/X.cs", "class X { int Range() => 7 * speed; const double Pull = 6.5; }");

        Assert.Equal(["7", "6.5"], found.Select(number => number.Literal));
        Assert.All(found, number => Assert.Equal(1, number.Line));
    }

    [Fact]
    public void ScanText_LeavesOutCommentsStringsAndCharacters()
    {
        const string text = """
            // 42 in a comment
            /* 43
               44 */
            var a = "45 in a string" + $"{46}" + @"47" + 'x';
            /// <summary>48</summary>
            """;

        Assert.Empty(MagicNumberSweep.ScanText("Rules/X.cs", text));
    }

    [Fact]
    public void ScanText_KeepsLineNumbersPastMultiLineCommentsAndStrings()
    {
        const string text = "/* one\ntwo */\nvar s = @\"a\nb\";\nvar x = 9;";

        Assert.Equal(5, Assert.Single(MagicNumberSweep.ScanText("Rules/X.cs", text)).Line);
    }

    [Fact]
    public void ScanText_LeavesOutWhatIsNeverARule()
    {
        const string text = """
            var a = 0 + 1 - 2 * 0.5 / 100 + 1000 + 1.0 + 0d + 2L;
            var b = items[3] + items[^4];
            var c = 1 << 8;
            var close = Math.Abs(x) < 1e-9;
            var d = degrees * Math.PI / 180;
            public int Radius { get; init; } = 90;
            [Setting("Range", Min = 5, Max = 3000)]
            var identifier9 = x1;
            """;

        Assert.Empty(MagicNumberSweep.ScanText("Rules/X.cs", text));
    }

    [Fact]
    public void Scan_SkipsSettingsRecords()
    {
        var folder = Directory.CreateTempSubdirectory("magic-numbers-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "A.cs"), "public sealed record A : ISettingsGroup { void EnsureValid() { if (x > 30) throw; } }");
            File.WriteAllText(Path.Combine(folder.FullName, "B.cs"), "public sealed class B { int x = 30; }");

            var found = MagicNumberSweep.Scan(folder.FullName, ".");

            Assert.Equal("B.cs", Assert.Single(found).File);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void AnException_AllowsALiteralByValue_OrEveryLiteralOnALineThatMatches()
    {
        var byValue = new MagicNumberException("Rules/X.cs", "3", "test", 1);
        var byLine = new MagicNumberException("Rules/X.cs", "/is < \\d+ or > /", "test", 2);

        Assert.True(byValue.Allows(new MagicNumber("Rules/X.cs", 1, "3.0", "x * 3.0")));
        Assert.False(byValue.Allows(new MagicNumber("Rules/Y.cs", 1, "3", "x * 3")));
        Assert.False(byValue.Allows(new MagicNumber("Rules/X.cs", 1, "4", "x * 4")));
        Assert.True(byLine.Allows(new MagicNumber("Rules/X.cs", 9, "60", "if (seconds is < 5 or > 60)")));
        Assert.False(byLine.Allows(new MagicNumber("Rules/X.cs", 9, "60", "var wait = 60;")));
    }
}
