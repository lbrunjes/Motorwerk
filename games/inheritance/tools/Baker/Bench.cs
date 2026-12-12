using System.Diagnostics;
using System.Text.Json;
using Inheritance.Tools;

namespace Inheritance.Baker;

/// <summary>Times what the game does with its save: starting a new game, growing places, reading and writing JSON.</summary>
public static class Bench
{
    public static void Run(string assets)
    {
        var clock = Stopwatch.StartNew();
        void Lap(string what)
        {
            Console.WriteLine($"{what,-28} {clock.Elapsed.TotalMilliseconds,8:0.0} ms");
            clock.Restart();
        }
        var s = new Store(Files.World(assets));
        Lap("load start.json");
        var sheet = new Sheet().WithTrait("vow_revenge", 1).WithSkill("guns_pistol", 4);
        Setup.Begin(s, new Hero("Bench", sheet, new Look(0, 0, 0, 0, 0, 0, -1), ["pistol", "suit", "medkit"]), 1, new Tuning());
        Setup.Start(s);
        Lap("new game");
        var player = s.Game.PlayerId;
        for (var i = 0; i < 2000; i++)
        {
            _ = Inventory.Held(s, player, "pack");
            _ = s.NameOf(player);
        }
        Lap("2000 × Held + NameOf");
        for (var i = 0; i < 40; i++)
        {
            var exit = s.Db.Exits.First(e => e.ToId == null);
            LocationGen.Enter(s, exit);
        }
        Lap("40 × LocationGen.Enter");
        var json = JsonSerializer.Serialize(s.Db, Files.Save);
        Lap($"save ({json.Length / 1024} KB, {s.Db.Places.Count} places)");
        _ = JsonSerializer.Deserialize<SaveData>(json, Files.Read);
        Lap("load");
    }
}
