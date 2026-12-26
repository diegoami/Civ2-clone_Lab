using Civ2engine;
using Civ2engine.MapObjects;
using Core.Tests.Scripting.ScriptObjects;
using Core.Tests.TestFiles;

namespace Core.Tests.Ai;

public class SeatObservationTests
{
    [Fact]
    public void HiddenChangesDoNotAlterObservationAndLeavingSightHidesUpdates()
    {
        Settings.SearchPaths = [TestFileUtils.GetTestFileDirectory()];
        var (game, _, civ) = ApiTestHarness.CreateGameAndAi();
        var tile = ApiTestHarness.FindEmptyTile(game);
        tile.Map.MapRevealed = false;
        var unit = ApiTestHarness.CreateUnit(civ, game.Rules.UnitTypes[0], tile);
        var other = game.AllCivilizations.First(c => c.Id != civ.Id);
        var near = tile.Neighbours().First(t => t.CityHere == null && t.UnitsHere.Count == 0);
        near.SetExplored(civ.Id, false);
        var before = SeatOrders.Observe(game, unit);
        ApiTestHarness.CreateCity(game, other, near);
        ApiTestHarness.CreateUnit(other, game.Rules.UnitTypes[0], near);
        Assert.Equal(before, SeatOrders.Observe(game, unit));
        near.SetExplored(civ.Id);
        Assert.Contains($"{near.X},{near.Y},{other.Id}", SeatOrders.Observe(game, unit).VisibleCities);
        near.SetExplored(civ.Id, false);
        Assert.Equal(before, SeatOrders.Observe(game, unit));
    }
}
