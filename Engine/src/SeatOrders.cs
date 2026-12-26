using System;
using System.Linq;
using Civ2engine.MapObjects;
using Civ2engine.Scripting.UnitActions;
using Model.Core;
using Model.Core.Mapping;
using Model.Core.Units;

namespace Civ2engine;

// The lab passes immutable values across this boundary. No TileApi or game references.
public record SeatObservation(int Turn, int Unit, int X, int Y, int Map, bool CanFound,
    string VisibleCities);

public static class SeatOrders
{
    public static SeatObservation Observe(Game game, Unit unit)
    {
        var tile = unit.CurrentLocation;
        var cities = tile.Neighbours()
            .Where(t => t.Map.IsCurrentlyVisible(t, unit.Owner.Id) && t.CityHere != null)
            .Select(t => $"{t.X},{t.Y},{t.CityHere.OwnerId}").Order(StringComparer.Ordinal);
        return new(game.TurnNumber, unit.Id, tile.X, tile.Y, tile.Z,
            unit.TypeDefinition.IsSettler && tile.CityHere == null && !cities.Any() && tile.Type != TerrainType.Ocean
            && unit.InShip == null && !tile.Terrain.Impassable, string.Join(" ", cities));
    }

    internal static UnitAction Choose(Game game, Unit unit, Func<SeatObservation, string> policy)
    {
        if (unit.Owner != game.GetPlayerCiv || unit.Owner != game.GetActiveCiv)
            throw new InvalidOperationException("Wrong seat");
        var observation = Observe(game, unit);
        return policy(observation) switch
        {
            "found" when observation.CanFound && !unit.CurrentLocation.Neighbours().Any(t => t.CityHere != null) => new BuildCityAction(unit, game),
            "skip" => new NothingAction(unit, game),
            _ => throw new InvalidOperationException("Unsupported or illegal seat order")
        };
    }
}
