using CityBuilder.Commands.Actions;
using CityBuilder.Persistence;
using CityBuilder.Zoning;
using Xunit;

namespace CityBuilder.Tests;

public class SimulationTests
{
    [Fact]
    public void Mesma_semente_e_mesmos_comandos_dao_o_mesmo_resultado()
    {
        var a = Scenarios.FullRun(seed: 42, ticks: 300);
        var b = Scenarios.FullRun(seed: 42, ticks: 300);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Cenario_completo_produz_crescimento_trafego_e_receita()
    {
        var r = Scenarios.FullRun(seed: 42, ticks: 300);
        Assert.True(r.Developed > 0, "zona residencial não se desenvolveu");
        Assert.True(r.Spawned > 0, "nenhum veículo nasceu");
        Assert.True(r.Arrived > 0, "nenhum veículo chegou ao destino");
        Assert.True(r.PowerServed > 0, "rede elétrica não atendeu ninguém");
        Assert.True(r.Treasury > 0, "tesouro não foi liquidado");
    }

    [Fact]
    public void Checksum_e_estavel_para_a_mesma_semente()
    {
        GameSimulation a = Scenarios.City(7);
        GameSimulation b = Scenarios.City(7);
        a.Submit(Scenarios.ZoneResidential());
        b.Submit(Scenarios.ZoneResidential());
        Scenarios.Run(a, 150);
        Scenarios.Run(b, 150);
        Assert.Equal(StateChecksum.Compute(a), StateChecksum.Compute(b));
    }

    [Fact]
    public void Save_e_load_reproduzem_o_mesmo_checksum()
    {
        GameSimulation live = Scenarios.City(11);
        live.Submit(Scenarios.ZoneResidential());
        Scenarios.Run(live, 200);

        var stream = new MemoryStream();
        SaveGame.Write(live, stream);

        stream.Position = 0;
        var loaded = new GameSimulation(SaveGame.ReadConfig(stream));
        loaded.Definitions.LoadFrom(Scenarios.Definitions());
        stream.Position = 0;
        SaveGame.ReadInto(loaded, stream);

        Assert.Equal(live.CurrentTick, loaded.CurrentTick);
        Assert.Equal(live.Economy.Balance, loaded.Economy.Balance);
        Assert.Equal(StateChecksum.Compute(live), StateChecksum.Compute(loaded));
    }

    [Fact]
    public void Save_e_load_preservam_predios()
    {
        GameSimulation live = Scenarios.City(13);
        live.Factory.CreateBuilding("Residential_Standard_L1", new CityBuilder.Grid.GridCoord(25, 25));
        live.Factory.CreateBuilding("Residential_Standard_L1", new CityBuilder.Grid.GridCoord(26, 25));
        Scenarios.Run(live, 30);

        var stream = new MemoryStream();
        SaveGame.Write(live, stream);
        stream.Position = 0;
        var loaded = new GameSimulation(SaveGame.ReadConfig(stream));
        loaded.Definitions.LoadFrom(Scenarios.Definitions());
        stream.Position = 0;
        SaveGame.ReadInto(loaded, stream);

        Assert.Equal(2, loaded.Entities.Store<CityBuilder.Ecs.Components.BuildingComponent>().Count);
        Assert.Equal(StateChecksum.Compute(live), StateChecksum.Compute(loaded));
    }

    [Fact]
    public void Replay_do_log_serializado_reproduz_o_estado()
    {
        var codec = CommandCodec.CreateDefault();

        GameSimulation live = Scenarios.City(99);
        var log = new ReplayLog();
        live.Commands.Recorder = new ReplayRecorder(log);
        live.Submit(Scenarios.ZoneResidential());
        for (int i = 0; i < 240; i++)
        {
            live.Step();
            if (live.CurrentTick == 120)
            {
                live.Submit(new SetTaxRateCommand(live.Economy.Taxes, ZoneType.Residential, 0.15f));
            }

            if (live.CurrentTick == 180)
            {
                live.Undo();
            }
        }

        var wire = new MemoryStream();
        codec.WriteLog(log, wire);

        GameSimulation replay = Scenarios.City(99);
        ReplayLog read = codec.ReadLog(new MemoryStream(wire.ToArray()), replay);
        ReplayPlayer.Play(replay, read, live.CurrentTick);

        Assert.Equal(log.Count, read.Count);
        Assert.Equal(StateChecksum.Compute(live), StateChecksum.Compute(replay));
    }

    [Fact]
    public void Undo_de_imposto_restaura_a_aliquota()
    {
        GameSimulation s = Scenarios.City(3);
        float before = s.Economy.Taxes.GetRate(ZoneType.Residential);

        s.Submit(new SetTaxRateCommand(s.Economy.Taxes, ZoneType.Residential, 0.20f));
        Assert.Equal(0.20f, s.Economy.Taxes.GetRate(ZoneType.Residential));

        Assert.True(s.Undo());
        Assert.Equal(before, s.Economy.Taxes.GetRate(ZoneType.Residential));
    }

    [Fact]
    public void Aliquota_maior_gera_mais_receita()
    {
        static long IncomeAt(float rate)
        {
            GameSimulation s = Scenarios.City(5);
            s.Submit(Scenarios.ZoneResidential());
            Scenarios.Run(s, 300);
            s.Submit(new SetTaxRateCommand(s.Economy.Taxes, ZoneType.Residential, rate));
            Scenarios.Run(s, 120);
            return s.Economy.Balance.Units;
        }

        Assert.True(IncomeAt(0.20f) > IncomeAt(0.05f));
    }
}
