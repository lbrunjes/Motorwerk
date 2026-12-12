using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>
/// The journal: leads (quests), the people the heir knows and how they feel, the backstory uncovered so far,
/// and "Path" — the entropy sinks the director reads, so players can see what their choices are shaping.
/// </summary>
public sealed class JournalScene() : Scene(defaults: false)
{
    static readonly string[] Tabs = ["Leads", "People", "Lore", "Path"];
    int tab;
    readonly MenuList menu = new();
    List<(string Text, Color Color)> lines = [];

    static Store S => Session.S;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#07060d");
        lines = Lines();
        Updates.Add(Update);
        Draws.Add(Draw);
    }

    void Update(World w, Frame f)
    {
        var a = f.Engine.Actions;
        if (a.Pressed("ui_cancel", 0) || a.Pressed("journal", 0))
        {
            f.Engine.Scenes.Pop();
            return;
        }
        var step = (a.Pressed("ui_right", 0) ? 1 : 0) - (a.Pressed("ui_left", 0) ? 1 : 0);
        if (step != 0)
        {
            tab = (tab + step + Tabs.Length) % Tabs.Length;
            menu.Index = 0;
            lines = Lines();
        }
        menu.Update(f.Engine, lines.Count, 22);
    }

    List<(string Text, Color Color)> Lines()
    {
        var lines = new List<(string Text, Color Color)>();
        var player = S.Game.PlayerId;
        switch (tab)
        {
            case 0:
                foreach (var q in S.Db.Quests.Where(q => q.State == "active").OrderByDescending(q => q.Vector).ThenBy(q => q.Id).ToList())
                {
                    lines.Add(($"{(q.Vector != "" ? "◆ " + Revenge.Title(q.Vector) + ": " : "")}{q.Title}", q.Vector != "" ? Gfx.Amber : Color.White));
                    foreach (var l in Gfx.Wrap(q.Description, 1000, 15))
                    {
                        lines.Add(("    " + l, Gfx.Dim));
                    }
                }
                foreach (var q in S.Db.Quests.Where(q => q.State == "offered").ToList())
                {
                    lines.Add(($"Offered by {S.NameOf(q.GiverId)}: {q.Title}", Gfx.Cyan));
                }
                foreach (var q in S.Db.Quests.Where(q => q.State == "done").ToList())
                {
                    lines.Add(($"✓ {q.Title}", Gfx.Good));
                }
                if (lines.Count == 0)
                {
                    lines.Add(("No leads yet. Talk to people. Someone in this city knew your family.", Gfx.Dim));
                }
                break;
            case 1:
                var people = S.Db.Things.Where(t => t.Kind == "person" && t.Known && t.Id != player).OrderByDescending(t => t.Importance).ThenByDescending(t => t.Interest).ToList();
                foreach (var t in people)
                {
                    var p = S.Person(t.Id);
                    var feel = Emotions.Current(S, t.Id, player);
                    var where = p.PlaceId is { } pid ? S.NameOf(pid) : "whereabouts unknown";
                    var status = p.Alive ? Emotions.Describe(feel) : "dead";
                    lines.Add(($"{t.Name} — {p.Occupation}, {status} ({Emotions.Attitude(feel):+0;-0;0}) · {where}", p.Alive ? Color.White : Gfx.Dim));
                }
                break;
            case 2:
                foreach (var fact in S.Db.Facts.Where(f => f.Revealed).OrderByDescending(f => f.Id).Take(60).ToList())
                {
                    var subject = S.NameOf(fact.SubjectId);
                    foreach (var (l, i) in Gfx.Wrap($"{subject}: {fact.Text}", 1080, 15).Select((l, i) => (l, i)))
                    {
                        lines.Add((i == 0 ? l : "    " + l, i == 0 ? Color.White : Gfx.Dim));
                    }
                }
                break;
            default:
                var sinks = Entropy.Values(S);
                var max = Math.Max(1, sinks.Values.Max());
                foreach (var (name, value) in sinks.OrderByDescending(kv => kv.Value))
                {
                    var bar = new string('█', (int)Math.Round(value / max * 30));
                    lines.Add(($"{name,-9} {bar} {value:0.0}", SinkColor(name)));
                }
                lines.Add(("", Color.White));
                lines.Add(($"Your choices lean towards: {Revenge.Title(Revenge.Lean(sinks))}", Gfx.Amber));
                lines.Add(($"Generation digest: {Entropy.Digest(sinks)} (new places grow from this)", Gfx.Dim));
                var corp = S.Faction(S.Game.AttackerCorpId);
                lines.Add(($"{S.NameOf(corp.Id)} heat: {corp.Heat}", Gfx.Danger));
                lines.Add(($"Director tension: {S.Director.Tension:0.00} · beats so far: {S.Director.Beats}", Gfx.Dim));
                break;
        }
        return lines;
    }

    static Color SinkColor(string sink) => sink switch
    {
        "violence" => Gfx.Danger,
        "stealth" => Color.Hex("#7a8bff"),
        "charm" => Gfx.Pink,
        "tech" => Gfx.Cyan,
        "greed" => Gfx.Amber,
        "mercy" => Gfx.Good,
        "loyalty" => Color.Hex("#c070ff"),
        _ => Color.Hex("#ff9a3c"),
    };

    void Draw(World w, IRenderer r)
    {
        var screen = Gfx.Engine.ScreenSize;
        r.FillRect(new RectF(0, 0, screen.X, screen.Y), new Color(6, 5, 14, 240));
        var x = 60f;
        for (var i = 0; i < Tabs.Length; i++)
        {
            var width = r.MeasureText(Tabs[i], 22).X + 30;
            Gfx.Panel(r, new RectF(x, 24, width, 40), i == tab ? new Color(40, 30, 70, 255) : null, i == tab ? Gfx.Amber : Gfx.Dim);
            r.DrawText(Tabs[i], new Vector2(x + 15, 31), i == tab ? Gfx.Amber : Gfx.Dim, 22);
            x += width + 10;
        }
        for (var i = menu.Top; i < Math.Min(lines.Count, menu.Top + 22); i++)
        {
            var y = 90 + (i - menu.Top) * 26;
            if (i == menu.Index)
            {
                r.FillRect(new RectF(54, y - 2, screen.X - 108, 24), new Color(90, 230, 255, 30));
            }
            r.DrawText(lines[i].Text, new Vector2(60, y), lines[i].Color, 16);
        }
        Gfx.Text(w, r, "{ui_left}{ui_right} tabs  {ui_up}{ui_down} scroll  {ui_cancel} close", new Vector2(60, screen.Y - 34), Gfx.Dim, 15);
    }
}
