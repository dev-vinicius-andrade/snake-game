using Application.Manager.Api.Gameplay;
using Domain.Game.Settings;

namespace Application.Manager.Api.Tests.Styles;

/// <summary>
/// Every file of the repository's <c>game-styles/</c> folder, checked exactly as the manager checks it when it reads the folder from GitHub
/// (<see cref="GameStyleFiles.Read"/>, docs/GAME_STYLES.md), so a style that would be listed as invalid fails CI before it is merged: the id is the file
/// name, every setting and rule holds up, the file is within the limits. <c>UPDATE_GAME_STYLES=1 dotnet test --filter GameStyleFilesTests</c> writes
/// <c>classic.json</c> again from the defaults of today's schema.
/// </summary>
public sealed class GameStyleFilesTests
{
    private const string UpdateVariable = "UPDATE_GAME_STYLES";
    private const string Folder = "game-styles";

    /// <summary>The folder in the source tree, found from the test binaries.</summary>
    private static string FolderPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !(Directory.Exists(Path.Combine(directory.FullName, Folder)) && Directory.Exists(Path.Combine(directory.FullName, "src"))))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, Folder);
    }

    public static TheoryData<string> Files()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(FolderPath(), "*" + GameStyleFiles.Extension).Select(Path.GetFileName).Order(StringComparer.Ordinal)) data.Add(file!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void EveryStyleFile_HoldsUp_AsTheManagerChecksIt(string fileName)
    {
        var path = Path.Combine(FolderPath(), fileName);
        var bytes = new FileInfo(path).Length;
        var entry = GameStyleFiles.Read(fileName, File.ReadAllText(path));

        Assert.True(bytes <= GameStyleFiles.MaxBytes, $"{fileName} is {bytes} bytes; a style is at most {GameStyleFiles.MaxBytes}.");
        Assert.True(entry.Valid, $"{fileName}: " + string.Join(" ", entry.Errors.Select(error => string.IsNullOrEmpty(error.Key) ? error.Message : $"{error.Key}: {error.Message}")));
        Assert.Equal(Path.GetFileNameWithoutExtension(fileName), entry.Style!.Id);
    }

    [Fact]
    public void TheFolder_HoldsAtMostTheFilesTheManagerReads_AndOnlyStylesAndItsReadme()
    {
        var files = Directory.EnumerateFiles(FolderPath()).Select(Path.GetFileName).ToList();

        Assert.True(files.Count(file => file!.EndsWith(GameStyleFiles.Extension, StringComparison.OrdinalIgnoreCase)) <= GameStyleFiles.MaxFiles);
        Assert.All(files, file => Assert.True(file!.EndsWith(GameStyleFiles.Extension, StringComparison.Ordinal) || file == "README.md", $"{file} is not a style (.json) file."));
        Assert.Empty(Directory.EnumerateDirectories(FolderPath()));
    }

    [Fact]
    public void TheExampleOfTheDocs_HoldsUp()
    {
        var doc = File.ReadAllText(Path.Combine(Path.GetDirectoryName(FolderPath())!, "docs", "GAME_STYLES.md"));
        var start = doc.IndexOf("```json", StringComparison.Ordinal) + "```json".Length;
        var example = doc[start..doc.IndexOf("```", start, StringComparison.Ordinal)];

        var entry = GameStyleFiles.Read("big-maps.json", example);

        Assert.True(entry.Valid, string.Join(" ", entry.Errors.Select(error => $"{error.Key}: {error.Message}")));
    }

    /// <summary>Set UPDATE_GAME_STYLES=1 to write classic.json again: every setting at its default, no rule mechanics.</summary>
    [Fact]
    public void Classic_IsThere_WithEverySettingAndNoRuleMechanics()
    {
        var path = Path.Combine(FolderPath(), "classic.json");
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
            File.WriteAllText(path, Classic());

        Assert.True(File.Exists(path), $"{path} is missing. Write it with {UpdateVariable}=1 dotnet test --filter {nameof(GameStyleFilesTests)}.");
        var style = GameStyleFiles.Read("classic.json", File.ReadAllText(path)).Style;
        Assert.NotNull(style);
        Assert.Empty(style.RuleMechanics);
    }

    /// <summary>The classic style: the game as its defaults make it.</summary>
    public static string Classic() => GameStyleFiles.Write("classic",
        new GameStyleText("Classic", "Clássico"),
        new GameStyleText("The game as it comes: every setting at its default and no rule mechanics.",
            "O jogo como ele vem: todas as configurações no padrão e nenhuma mecânica de regra."),
        GameSettings.Schema.ToDictionary(setting => setting.Key, setting => setting.Default), []);
}
