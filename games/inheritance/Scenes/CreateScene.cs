using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>
/// Character creation: a point budget for stats, perks, flaws (capped) and skill ranks, with costs from the rules
/// data, then a loadout bought from what's left of the family money and packed into the tile-grid backpack.
/// The preview on the right is the character's own layered sprite.
/// </summary>
public sealed class CreateScene : Scene
{
    static readonly string[] Steps = ["Who", "Stats", "Traits", "Skills", "Loadout", "Begin"];

    int step;
    string name = "Ash Halloran";
    Look look = new(1, 0, 0, 0, 1, 0, -1);
    Sheet sheet = new Sheet().WithTrait("vow_revenge", 1).WithTrait("wealth", 1).WithTrait("status", 1);
    List<string> loadout = ["pistol", "suit", "medkit"];
    Entity? nameBox;
    string warning = "";
    readonly Dictionary<Entity, string> help = [];

    Tuning Tuning => Session.Tuning;
    Book Book => Book.Current;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#0b0820");
        Build(engine);
        Draws.Add(DrawPanel);
        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.Pressed("ui_cancel", 0) && !w.Res<UiState>().ListOpen && step > 0)
            {
                Go(f.Engine, step - 1);
            }
        });
    }

    void Go(Engine engine, int next)
    {
        if (nameBox is { } box && World.Alive(box))
        {
            var typed = World.Get<TextInput>(box).Value.Trim();
            name = typed == "" ? name : typed;
        }
        step = Math.Clamp(next, 0, Steps.Length - 1);
        warning = "";
        foreach (var (e, _) in World.Query<Transform>().ToList())
        {
            World.Destroy(e);
        }
        help.Clear();
        nameBox = null;
        Build(engine);
    }

    void Build(Engine engine)
    {
        World.Create(new Transform(new(60, 24)), new Label($"THE HEIR · {Steps[step].ToUpperInvariant()}", Gfx.Amber, 30));
        World.Create(new Transform(new(60, 62)), new Label(string.Join("  ›  ", Steps.Select((s, i) => i == step ? $"[{s}]" : s)), Gfx.Dim, 15));
        Entity? first = null;
        switch (step)
        {
            case 0:
                nameBox = World.Create(new Transform(new(60, 100)), new TextInput(name, new(420, 46), "Your name", 28));
                first = nameBox;
                var y = 160f;
                foreach (var (label, max, get, set) in LookSliders())
                {
                    var current = get();
                    World.Create(new Transform(new(60, y)), new Slider(current, new(420, 40), label == "Cyberware" ? -1 : 0, max, 1, label, (e, v) =>
                    {
                        set((int)v);
                    }));
                    y += 50;
                }
                World.Create(new Transform(new(60, y + 6)), new Button("Random look", new(200, 44), e =>
                {
                    look = Look.Generate(new Rng(Session.Dice.NextSeed()), "heir") with { Cyber = look.Cyber };
                    Go(e, 0);
                }));
                break;
            case 1:
                first = StatSliders();
                break;
            case 2:
                first = Traits();
                break;
            case 3:
                first = Skills();
                break;
            case 4:
                first = Loadout();
                break;
            default:
                World.Create(new Transform(new(60, 110)), new Label($"{name}, heir to Aurum Holdings.", Color.White, 24));
                var lines = new[]
                {
                    "Tonight, Vanta Dynamics gunships burned your family's tower to the ground.",
                    "You were in the air when it happened. They came for you too.",
                    "Survive. Find out who gave the order. Make them pay — however you choose.",
                };
                for (var i = 0; i < lines.Length; i++)
                {
                    World.Create(new Transform(new(60, 160 + i * 32)), new Label(lines[i], Gfx.Dim, 18));
                }
                first = World.Create(new Transform(new(60, 300)), new Button("Begin", new(300, 56), Begin));
                break;
        }
        if (step < Steps.Length - 1)
        {
            var next = World.Create(new Transform(new(340, 650)), new Button("Next ›", new(200, 48), e => Go(e, step + 1)));
            first ??= next;
        }
        if (step > 0)
        {
            World.Create(new Transform(new(60, 650)), new Button("‹ Back", new(200, 48), e => Go(e, step - 1)));
        }
        World.Res<UiState>().Focused = first;
        Styles.Apply(World);
    }

    IEnumerable<(string Label, int Max, Func<int> Get, Action<int> Set)> LookSliders()
    {
        yield return ("Skin", Sheets.SkinTones - 1, () => look.Skin, v => look = look with { Skin = v });
        yield return ("Hair", Sheets.HairStyles - 1, () => look.HairStyle, v => look = look with { HairStyle = v });
        yield return ("Hair colour", Sheets.HairColors - 1, () => look.HairColor, v => look = look with { HairColor = v });
        yield return ("Outfit", Sheets.TorsoStyles - 1, () => look.Torso, v => look = look with { Torso = v });
        yield return ("Outfit colour", Sheets.ClothColors - 1, () => look.TorsoColor, v => look = look with { TorsoColor = v });
        yield return ("Trousers", Sheets.ClothColors - 1, () => look.Legs, v => look = look with { Legs = v });
        yield return ("Cyberware", Sheets.CyberStyles - 1, () => look.Cyber, v => look = look with { Cyber = v });
    }

    Entity StatSliders()
    {
        var c = Book.Creation;
        Entity? first = null;
        for (var i = 0; i < Book.Stats.Count; i++)
        {
            var stat = Book.Stats[i];
            var e = World.Create(new Transform(new(60, 100 + i * 60)), new Slider(sheet.BaseStat(Book, stat.Id), new(440, 46), stat.Min, stat.Max, c.StatStep, stat.Name,
                (_, v) => sheet = sheet.WithStat(stat.Id, (int)v)));
            help[e] = $"{stat.Desc} Every {c.StatStep} above {stat.Start} costs {c.StatCost} point; going below gives points back.";
            first ??= e;
        }
        return first!.Value;
    }

    Entity Traits()
    {
        var traits = Book.Traits.Values.ToList();
        Entity? first = null;
        for (var i = 0; i < traits.Count; i++)
        {
            var t = traits[i];
            var at = new Vector2(i < 16 ? 60 : 420, 96 + (i % 16) * 34);
            var label = $"{t.Name} ({t.Cost:+0;-0})";
            Entity e;
            if (t.Max > 1)
            {
                e = World.Create(new Transform(at), new Slider(sheet.Trait(t.Id), new(340, 30), 0, t.Max, 1, label, (_, v) => sheet = sheet.WithTrait(t.Id, (int)v)));
            }
            else
            {
                e = World.Create(new Transform(at), new Checkbox(label, new(340, 30), sheet.Has(t.Id), (_, on) =>
                {
                    sheet = sheet.WithTrait(t.Id, on || t.Required ? 1 : 0);
                }));
            }
            help[e] = t.Desc + (t.Sink is { } sink ? $" (Shapes the story towards {sink}.)" : "");
            first ??= e;
        }
        return first!.Value;
    }

    Entity Skills()
    {
        var skills = Book.Skills.Values.ToList();
        Entity? first = null;
        for (var i = 0; i < skills.Count; i++)
        {
            var k = skills[i];
            var at = new Vector2(i < 11 ? 60 : 420, 96 + (i % 11) * 48);
            var e = World.Create(new Transform(at), new Slider(sheet.Ranks(k.Id), new(340, 40), 0, Book.Creation.MaxRank, 1, k.Name, (eng, v) =>
            {
                sheet = sheet.WithSkill(k.Id, (int)v);
            }));
            help[e] = $"{k.Name}: half your {Book.NameOf(k.Stat)}{(k.Trained ? " once you have a rank" : "")}, plus {Book.Creation.RankValue}% a rank."
                + $" Each rank costs {Book.Creation.RankCost} point.";
            first ??= e;
        }
        return first!.Value;
    }

    Entity Loadout()
    {
        var items = Book.ItemList.Where(d => d.Kind is "weapon" or "armor" or "consumable" or "tool").ToList();
        Entity? first = null;
        for (var i = 0; i < items.Count; i++)
        {
            var d = items[i];
            var at = new Vector2(i < 14 ? 60 : 420, 96 + (i % 14) * 38);
            var e = World.Create(new Transform(at), new Checkbox($"{d.Name} {d.Cost}¢", new(340, 32), loadout.Contains(d.Id), (_, on) =>
            {
                loadout.Remove(d.Id);
                if (on)
                {
                    loadout.Add(d.Id);
                }
            }));
            help[e] = $"{d.Name}: {d.Kind}, {d.W}×{d.H} cells, {d.Weight} lb." + (d.Weapon is { } wpn ? $" {wpn.Damage} {wpn.Type}{(wpn.Ranged ? $", range {wpn.Range}/{wpn.Max}" : "")}." : "")
                + (d.Armor is { } a ? $" Armor {a.Value}." : "");
            first ??= e;
        }
        return first!.Value;
    }

    void Begin(Engine engine)
    {
        var points = sheet.Points(Book);
        var flaws = sheet.FlawPoints(Book);
        var cost = loadout.Sum(id => Book.Items[id].Cost);
        if (points > Tuning.StartPoints)
        {
            warning = $"You've spent {points} points; the limit is {Tuning.StartPoints}.";
            return;
        }
        if (flaws < Tuning.FlawLimit)
        {
            warning = $"Flaws total {flaws}; the limit is {Tuning.FlawLimit}.";
            return;
        }
        if (cost > Setup.Budget(sheet, Tuning))
        {
            warning = $"Your loadout costs {cost}¢ but you only have {Setup.Budget(sheet, Tuning)}¢.";
            return;
        }
        if (!PackFits())
        {
            warning = "That loadout doesn't fit in your pack.";
            return;
        }
        Setup.Begin(Session.S, new Hero(name, sheet, look, loadout), Session.Dice.NextSeed(), Tuning);
        Session.Save();
        engine.Scenes.Switch("cutscene");
    }

    /// <summary>Simulates packing the loadout: one weapon in hand, armour worn, the rest into the 8×6 grid.</summary>
    (List<Item> Packed, bool Fits) Pack()
    {
        var packed = new List<Item>();
        var worn = new HashSet<string>();
        var ok = true;
        var id = -1;
        foreach (var defId in loadout)
        {
            var def = Book.Items[defId];
            if (Inventory.EquipSlotFor(def) is { } slot && worn.Add(slot))
            {
                continue;
            }
            if (Inventory.FindSpot(packed, Inventory.Grid("pack"), def) is { } spot)
            {
                packed.Add(new Item
                {
                    Id = id--,
                    DefId = defId,
                    GX = spot.X,
                    GY = spot.Y,
                    Rotated = spot.Rotated,
                });
            }
            else
            {
                ok = false;
            }
        }
        return (packed, ok);
    }

    bool PackFits() => Pack().Fits;

    void DrawPanel(World w, IRenderer r)
    {
        var panel = new RectF(820, 90, 420, 600);
        Gfx.Panel(r, panel);
        var feet = new Vector2(panel.X + 100, panel.Y + 230);
        var gear = Look.GearFor(loadout.Select(id => Book.Items[id]).FirstOrDefault(d => d.Weapon is not null));
        var dir = (int)(Gfx.Engine.Time / 1.5) % 4;
        Gfx.Person(r, look, "", gear, dir, Sheets.PoseIdle, feet, 6);
        var nameNow = nameBox is { } nb && w.Alive(nb) ? w.Get<TextInput>(nb).Value : name;
        r.DrawText(nameNow, new Vector2(panel.X + 200, panel.Y + 20), Gfx.Cyan, 22);

        var points = sheet.Points(Book);
        var flaws = sheet.FlawPoints(Book);
        var x = panel.X + 200;
        var y = panel.Y + 56;
        void Line(string text, Color color)
        {
            r.DrawText(text, new Vector2(x, y), color, 15);
            y += 21;
        }
        Line($"Points: {points} / {Tuning.StartPoints}", points > Tuning.StartPoints ? Gfx.Danger : Gfx.Good);
        Line($"Flaws: {flaws} / {Tuning.FlawLimit}", flaws < Tuning.FlawLimit ? Gfx.Danger : Gfx.Dim);
        foreach (var pair in Book.Stats.Chunk(2))
        {
            Line(string.Join("  ", pair.Select(stat => $"{stat.Name} {sheet.Value(Book, stat.Id)}")), Color.White);
        }
        foreach (var pair in Book.Derived.Values.Chunk(2))
        {
            Line(string.Join("  ", pair.Select(d => $"{d.Name} {sheet.Value(Book, d.Id)}{(d.Percent ? "%" : "")}")), Gfx.Dim);
        }

        y = Math.Max(y + 8, panel.Y + 260);
        x = panel.X + 20;
        if (step == 3)
        {
            foreach (var k in Book.Skills.Values.Where(k => sheet.Ranks(k.Id) > 0))
            {
                Line($"{k.Name}: {sheet.Value(Book, k.Id)}%", Color.White);
            }
        }
        else if (step == 4 || step == 5)
        {
            var budget = Setup.Budget(sheet, Tuning);
            var cost = loadout.Sum(id => Book.Items[id].Cost);
            Line($"Money: {budget - cost}¢ left of {budget}¢ (Wealth {sheet.Trait("wealth")})", cost > budget ? Gfx.Danger : Gfx.Good);
            var (packed, fits) = Pack();
            const float cell = 30;
            var origin = new Vector2(x, y + 6);
            var grid = Inventory.Grid("pack");
            for (var gy = 0; gy < grid.H; gy++)
            {
                for (var gx = 0; gx < grid.W; gx++)
                {
                    r.StrokeRect(new RectF(origin.X + gx * cell, origin.Y + gy * cell, cell, cell), new Color(60, 60, 90, 255));
                }
            }
            foreach (var item in packed)
            {
                var def = Book.Items[item.DefId];
                var (fw, fh) = Inventory.Footprint(item, def);
                var rect = new RectF(origin.X + item.GX * cell + 1, origin.Y + item.GY * cell + 1, fw * cell - 2, fh * cell - 2);
                r.FillRect(rect, new Color(60, 50, 90, 160));
                var size = new Vector2(def.W, def.H) * cell * 0.95f;
                var sheetItems = Gfx.ItemSheet;
                r.DrawTexture(sheetItems.Texture, sheetItems.Frames[Book.ItemFrame(def.Id)], new RectF(rect.X + rect.W / 2 - size.X / 2, rect.Y + rect.H / 2 - size.Y / 2, size.X, size.Y), item.Rotated ? 90 : 0);
            }
            y += grid.H * cell + 14;
            if (!fits)
            {
                Line("Not everything fits in the pack!", Gfx.Danger);
            }
        }
        else if (step == 2)
        {
            foreach (var t in sheet.Traits)
            {
                Line($"{Book.Traits[t.Id].Name}{(t.Level > 1 ? $" {t.Level}" : "")} ({Book.Traits[t.Id].Cost * t.Level:+0;-0})", Book.Traits[t.Id].Cost > 0 ? Gfx.Good : Gfx.Pink);
            }
        }
        if (w.Res<UiState>().Focused is { } focused && help.TryGetValue(focused, out var text))
        {
            var hy = panel.Y + panel.H - 90;
            foreach (var line in Gfx.Wrap(text, panel.W - 40, 15).Take(4))
            {
                r.DrawText(line, new Vector2(panel.X + 20, hy), Gfx.Amber, 15);
                hy += 19;
            }
        }
        if (warning != "")
        {
            r.DrawText(warning, new Vector2(60, 612), Gfx.Danger, 17);
        }
    }
}
