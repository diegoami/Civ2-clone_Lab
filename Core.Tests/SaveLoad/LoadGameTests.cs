using Civ2engine;
using Civ2engine.IO;
using Civ2engine.SaveLoad;
using Core.Tests.Mocks;
using Core.Tests.TestFiles;
using Model;
using Model.Controls;
using Model.Core;
using Model.Core.Advances;
using Model.Images;
using Model.ImageSets;
using Model.InterfaceActions;
using Raylib_CSharp.Images;
using Raylib_CSharp.Textures;
using Raylib_CSharp.Transformations;

namespace Core.Tests.SaveLoad;

public class LoadGameTests
{
    [Fact]
    public void ClassicLocalSeatAdvancesOneHundredRoundsWithoutAWindow()
    {
        LoadGame.LoadFrom(TestFileUtils.GetTestFilePath("test_classic.sav"), _mockMainApp);
        var game = (Game)_mockUi.LoadedGame!;
        game.Scheduler.RunImmediately = false;
        game.Random = new FastRandom(7);
        foreach (var civ in game.AllCivilizations)
            game.CityNames[civ.TribeName.ToUpperInvariant()] =
                Enumerable.Range(1, 100).Select(i => $"Town{civ.Id}_{i}").ToList();

        Assert.Equal(PlayerType.Local, game.GetPlayerCiv.PlayerType);
        Assert.IsType<AiPlayer>(game.ActivePlayer);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var last = game.GetActiveCiv.Id;
        var round = game.TurnNumber;
        game.StartPlayerTurn(game.ActivePlayer);
        int steps = 0;
        while (game.TurnNumber < 101)
        {
            Assert.True(++steps < 100000 && timer.Elapsed.TotalSeconds < 90);
            Assert.True(game.Scheduler.RunNext(), $"Stopped at {round}, held={game.Scheduler.IsHeld}");
            var id = game.GetActiveCiv.Id;
            if (id != last || round != game.TurnNumber)
            {
                var next = game.AllCivilizations.Where(c => c.Alive && c.Id > last).FirstOrDefault();
                Assert.Equal(next?.Id ?? game.AllCivilizations.First(c => c.Alive).Id, id);
                Assert.Equal(round + (next == null ? 1 : 0), game.TurnNumber);
                last = id;
                round = game.TurnNumber;
            }
        }
        Assert.Equal(101, game.TurnNumber);
    }
    private readonly IMain _mockMainApp;
    private readonly MockInterface _mockUi;

    public LoadGameTests()
    {
        // We need to hard code the SearchPaths here for the LoadFrom() method to work properly under test.
        _mockUi = new MockInterface();
        _mockMainApp = _mockUi.MainApp;
        var testFileDirectory = TestFileUtils.GetTestFileDirectory();
        Settings.SearchPaths = [testFileDirectory, testFileDirectory];

        // This is also needed so that the Barbarians civ can be initialised in the GameSerializer.
        // JSON save file loading fails if this isn't pre-populated.
        Labels.UpdateLabels(_mockMainApp.ActiveRuleSet);
    }

    [Fact]
    public void TestLoadFromThrowsExceptionIfPathNotFound()
    {
        // Arrange
        var saveFilePath = TestFileUtils.GetTestFilePath("pathtonowhere.sav");

        // Act
        // Assert
        Assert.Throws<FileNotFoundException>(() => LoadGame.LoadFrom(saveFilePath, _mockMainApp));

    }

    [Fact]
    public void TestLoadClassicGameGivesValue()
    {
        // Arrange
        // These are identified by having the "CIVILISE" word at the start of the file.
        var path = TestFileUtils.GetTestFilePath("test_classic.sav");

        // Act
        LoadGame.LoadFrom(path, _mockMainApp);
        var result = (Game)_mockUi.LoadedGame!;

        // Assert
        Assert.NotNull(result);
        
        Assert.Equal(1, result.TurnNumber);
        Assert.Equal(8, result.AllCivilizations.Count);
        
        var barbarians = result.AllCivilizations[0];
        Assert.Equal("Barbarians", barbarians.TribeName);
        Assert.Equal(PlayerType.Barbarians, barbarians.PlayerType);

        var player = result.AllCivilizations[1];
        Assert.Equal("Romans", player.TribeName);
        Assert.Equal(PlayerType.Local, player.PlayerType);
        Assert.Equal(0, player.Money);
    }

    [Fact]
    public void TestLoadJsonGameGivesValue()
    {
        // Arrange
        // This is the json version of the "test_classic.sav" file
        var path = TestFileUtils.GetTestFilePath("test_json.sav");

        // Act
        LoadGame.LoadFrom(path, _mockMainApp);
        var result = (Game)_mockUi.LoadedGame!;

        // Assert
        Assert.NotNull(result);
        Assert.Equal(1, result.TurnNumber);
    }
}