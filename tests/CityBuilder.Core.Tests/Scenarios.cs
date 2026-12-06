using CityBuilder.Commands.Actions;
using CityBuilder.Data;
using CityBuilder.Economy;
using CityBuilder.Events.Notifications;
using CityBuilder.Grid;
using CityBuilder.Networks;
using CityBuilder.Traffic;
using CityBuilder.Utilities;
using CityBuilder.Zoning;

namespace CityBuilder.Tests;

/// <summary>
/// Cenários compartilhados pelos testes. Espelham os do demo em src/CityBuilder.App/Program.cs,
/// para que uma regressão no demo apareça também como teste falhando.
/// </summary>
internal static class Scenarios
{
    public const string Vehicle = "CompactHatch_Tier1";

    public static InMemoryDefinitionSource Definitions() => new InMemoryDefinitionSource()
        .Add(new BuildingDefinition { Id = "Residential_Standard_L1", DisplayName = "Standard Housing", Category = ZoneType.Residential, MaxOccupancy = 24 })
        .Add(new VehicleDefinition { Id = Vehicle, DisplayName = "Compact Hatchback", Class = VehicleClass.Passenger, MaxSpeed = 3f, Capacity = 4 });

    /// <summary>Cidade 48×48 com malha viária, desejabilidade semeada e spawner de tráfego.</summary>
    public static GameSimulation City(ulong seed)
    {
        var s = new GameSimulation(new GameConfig(48, 48, seed));
        s.Definitions.LoadFrom(Definitions());
        RoadGridBuilder.BuildGrid(s.GetNetwork(NetworkType.Road), new GridCoord(4, 4), new GridCoord(12, 12), 1f, 6);
        SeedDesirability(s, new GridCoord(20, 20), new GridCoord(34, 34), 1.5f);
        VehicleSpawner spawner = s.CreateVehicleSpawner(Vehicle);
        s.Scheduler.Register(new TrafficSpawnSystem(spawner, s.Routes, s.Random, tickInterval: 3, maxActive: 24, spawnPerTick: 2));
        return s;
    }

    public static ZoneAreaCommand ZoneResidential() =>
        new(new GridCoord(22, 22), new GridCoord(32, 32), ZoneType.Residential, ZoneDensity.Medium);

    public static void SeedDesirability(GameSimulation sim, GridCoord min, GridCoord max, float amount)
    {
        HeatMap desirability = sim.HeatMaps.GetOrCreate(HeatMapKind.Desirability);
        for (int y = min.Y; y <= max.Y; y++)
        {
            for (int x = min.X; x <= max.X; x++)
            {
                desirability.AddSource(new GridCoord(x, y), amount);
            }
        }
    }

    public static void Run(GameSimulation s, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            s.Step();
        }
    }

    public static int DevelopedCells(GameSimulation s)
    {
        int developed = 0;
        foreach (ZoneCell cell in s.Map.Zoning.AsSpan())
        {
            if (cell.IsDeveloped)
            {
                developed++;
            }
        }

        return developed;
    }

    /// <summary>Roda o cenário completo do demo e devolve um resumo observável.</summary>
    public static (int Developed, int Arrived, int Spawned, int PowerServed, long Treasury) FullRun(ulong seed, int ticks)
    {
        GameSimulation s = City(seed);
        int arrived = 0, spawned = 0, powerServed = 0;
        long treasury = 0;
        s.Events.Subscribe<VehicleArrivedEvent>(_ => arrived++);
        s.Events.Subscribe<VehicleSpawnedEvent>(_ => spawned++);
        s.Events.Subscribe<UtilityUpdatedEvent>(e => powerServed = e.ServedConsumers);
        s.Events.Subscribe<BudgetChangedEvent>(e => treasury = e.Balance.Units);

        s.Submit(ZoneResidential());

        FlowNetwork powerNet = s.GetNetwork(NetworkType.PowerLine);
        RoadGridBuilder.BuildGrid(powerNet, new GridCoord(4, 4), new GridCoord(8, 8), 1f, 9999);
        UtilityGrid power = s.CreateUtility(NetworkType.PowerLine);
        powerNet.TryGetNodeAt(new GridCoord(4, 4), out NodeId src);
        power.AddSource(src, 40f);
        foreach (GridCoord c in new[] { new GridCoord(5, 5), new GridCoord(6, 6), new GridCoord(7, 7) })
        {
            powerNet.TryGetNodeAt(c, out NodeId consumer);
            power.AddConsumer(consumer, 15f);
        }

        Run(s, ticks);
        return (DevelopedCells(s), arrived, spawned, powerServed, treasury);
    }
}
