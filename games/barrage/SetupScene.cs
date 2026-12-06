using System.Numerics;
using Motorwerk;

namespace Barrage;

/// <summary>
/// Setting up a match: the rules along the top, then one row per tank with its player's name, colour and whether
/// the computer plays it. Everything is remembered for next time.
/// </summary>
sealed class SetupScene : Scene
{
    const int MaxSeats = 8;
    const float RowTop = 206;
    const float RowHeight = 48;

    List<SeatSetup> seats = [];
    readonly List<(Entity Number, Entity Name, Entity Color, Entity Swatch, Entity Kind)> rows = [];
    int tanks;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#1a1f2e");
        var settings = engine.Settings;
        tanks = Math.Clamp(settings.Get("tanks", 2), 2, MaxSeats);
        var rounds = Math.Clamp(settings.Get("rounds", 5), 1, 10);
        var edges = Math.Clamp(settings.Get("edges", 0), 0, 3);
        var wind = Math.Clamp(settings.Get("wind", 2), 0, 2);
        var level = Math.Clamp(settings.Get("cpuLevel", 1), 0, 2);
        seats = LoadSeats(settings.Get<List<SeatSetup>>("seats", []));

        Menu.Centered(this, engine, "NEW GAME", 18, Color.Hex("#ff9a3c"), 44);

        // the rules: focus moves through them left to right, then down into the players
        var size = new Vector2(380, 42);
        World.Create(new Transform(new(50, 84)), new Slider(tanks, size, 2, MaxSeats, 1, "Tanks", (_, v) =>
        {
            SyncNames();
            tanks = (int)v;
            FixColors();
            BuildRows();
        }));
        World.Create(new Transform(new(450, 84)), new Slider(rounds, size, 1, 10, 1, "Rounds", (_, v) => rounds = (int)v));
        World.Create(new Transform(new(850, 84)), new Dropdown(
            ["Edges: open (shells fly off)", "Edges: wrap round", "Edges: rubber walls", "Edges: random each round"],
            size, edges, (_, i) => edges = i));
        World.Create(new Transform(new(250, 136)), new Dropdown(
            ["Wind: none", "Wind: changes each round", "Wind: changes each shot"],
            size, wind, (_, i) => wind = i));
        World.Create(new Transform(new(650, 136)), new Dropdown(
            ["CPU: easy (fires at random)", "CPU: normal", "CPU: hard"],
            size, level, (_, i) => level = i));

        var start = World.Create(new Transform(new(330, 612)), new Button("Start", new(300, 52), e =>
        {
            Sounds.Play(e, Sfx.Click, 0.6f);
            SyncNames();
            settings.Set("tanks", tanks);
            settings.Set("seats", seats);
            settings.Set("rounds", rounds);
            settings.Set("edges", edges);
            settings.Set("wind", wind);
            settings.Set("cpuLevel", level);
            settings.Save();
            var options = new MatchOptions([.. seats.Take(tanks)], rounds, (EdgeMode)edges, (WindMode)wind, (CpuLevel)level);
            ShopScene.Next(e, Match.Start(e, options), 0);
        }));
        World.Create(new Transform(new(650, 612)), new Button("Back", new(300, 52), e =>
        {
            Sounds.Play(e, Sfx.Click, 0.6f);
            e.Scenes.Switch("title");
        }));
        World.Res<UiState>().Focused = start;
        Menu.Centered(this, engine, "Type names with the keyboard.   Move with {ui_up} {ui_down}, choose with {ui_confirm}.   {back} goes back.", 678, Color.Gray, 18);

        BuildRows();

        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.PressedByAnyone("back") && !w.Res<UiState>().ListOpen)
            {
                f.Engine.Scenes.Switch("title");
            }
        });
    }

    static string DefaultName(int seat, bool cpu) => cpu ? $"CPU {seat + 1}" : $"Player {seat + 1}";

    /// <summary>The saved seats, filled out to eight, with unreadable colours and repeats replaced by free ones.</summary>
    static List<SeatSetup> LoadSeats(List<SeatSetup> saved)
    {
        var seats = new List<SeatSetup>();
        for (var i = 0; i < MaxSeats; i++)
        {
            var seat = i < saved.Count && saved[i] is { } s ? s : new SeatSetup(DefaultName(i, i > 0), "", i > 0);
            var taken = seats.Select(x => x.Color).ToHashSet();
            var color = ReadColor(seat.Color) is { } c && !taken.Contains(BarrageGame.ToHex(c))
                ? BarrageGame.ToHex(c)
                : BarrageGame.PlayerColors.Select(BarrageGame.ToHex).First(x => !taken.Contains(x));
            seats.Add(seat with
            {
                Name = seat.Name ?? DefaultName(i, seat.Cpu),
                Color = color,
            });
        }
        return seats;
    }

    static Color? ReadColor(string? hex)
    {
        try
        {
            return string.IsNullOrEmpty(hex) ? null : Color.Hex(hex);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Copies what's been typed into the name boxes back into the seats.</summary>
    void SyncNames()
    {
        for (var i = 0; i < rows.Count; i++)
        {
            seats[i] = seats[i] with { Name = World.Get<TextInput>(rows[i].Name).Value };
        }
    }

    /// <summary>Makes sure no two tanks in play share a colour (a seat coming back into play may clash with a newer choice).</summary>
    void FixColors()
    {
        for (var i = 0; i < tanks; i++)
        {
            var taken = seats.Take(i).Select(s => s.Color).ToHashSet();
            if (taken.Contains(seats[i].Color))
            {
                seats[i] = seats[i] with { Color = BarrageGame.PlayerColors.Select(BarrageGame.ToHex).First(c => !taken.Contains(c)) };
            }
        }
    }

    void BuildRows()
    {
        foreach (var row in rows)
        {
            World.Destroy(row.Number);
            World.Destroy(row.Name);
            World.Destroy(row.Color);
            World.Destroy(row.Swatch);
            World.Destroy(row.Kind);
        }
        rows.Clear();
        for (var i = 0; i < tanks; i++)
        {
            var seat = i;
            var y = RowTop + i * RowHeight;
            var color = Color.Hex(seats[i].Color);
            rows.Add((
                World.Create(new Transform(new(160, y + 8)), new Label($"{i + 1}", color, 24)),
                World.Create(new Transform(new(200, y)), new TextInput(seats[i].Name, new(400, 42), DefaultName(i, seats[i].Cpu), 14)),
                World.Create(new Transform(new(612, y)), new Button("Change color", new(200, 42), e => ChangeColor(e, seat))),
                World.Create(new Transform(new(824, y + 3)), new Box(new(36, 36), color)),
                World.Create(new Transform(new(872, y)), new Button(seats[i].Cpu ? "CPU" : "Human", new(200, 42), e => ToggleCpu(e, seat)))));
        }
    }

    /// <summary>Moves a seat to the next colour in the palette that no other tank in play is using.</summary>
    void ChangeColor(Engine engine, int seat)
    {
        Sounds.Play(engine, Sfx.Click, 0.6f);
        var palette = BarrageGame.PlayerColors.Select(BarrageGame.ToHex).ToArray();
        var taken = seats.Take(tanks).Where((_, i) => i != seat).Select(s => s.Color).ToHashSet();
        var at = Array.IndexOf(palette, seats[seat].Color);
        var next = Enumerable.Range(1, palette.Length)
            .Select(i => palette[((at + i) % palette.Length + palette.Length) % palette.Length])
            .First(c => !taken.Contains(c));
        seats[seat] = seats[seat] with { Color = next };
        var row = rows[seat];
        World.Set(row.Number, World.Get<Label>(row.Number) with { Color = Color.Hex(next) });
        World.Set(row.Swatch, World.Get<Box>(row.Swatch) with { Color = Color.Hex(next) });
    }

    /// <summary>Switches a seat between a human and the computer; a name that was still the default follows along.</summary>
    void ToggleCpu(Engine engine, int seat)
    {
        Sounds.Play(engine, Sfx.Click, 0.6f);
        SyncNames();
        var old = seats[seat];
        var cpu = !old.Cpu;
        var name = old.Name.Trim() == "" || old.Name == DefaultName(seat, old.Cpu) ? DefaultName(seat, cpu) : old.Name;
        seats[seat] = old with
        {
            Cpu = cpu,
            Name = name,
        };
        var row = rows[seat];
        World.Set(row.Kind, World.Get<Button>(row.Kind) with { Text = cpu ? "CPU" : "Human" });
        World.Set(row.Name, World.Get<TextInput>(row.Name) with
        {
            Value = name,
            Placeholder = DefaultName(seat, cpu),
        });
    }
}
