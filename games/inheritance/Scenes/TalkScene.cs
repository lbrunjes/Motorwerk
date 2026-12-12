using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>
/// Conversation. The person's portrait is their own layered sprite, scaled up. Topics come from
/// <see cref="Conversation"/>: what they feel, what the player knows, what work they have. "Ask about" lists
/// everything the player has heard of, and asking grows its backstory.
/// </summary>
public sealed class TalkScene() : Scene(defaults: false)
{
    readonly MenuList menu = new();
    List<Topic> topics = [];
    List<Thing>? asking;
    string text = "";
    Person person = new();
    Card card = new("", "", [], 0, []);

    /// <summary>What the portrait panel shows, read from the save once per exchange rather than every frame.</summary>
    sealed record Card(string Name, string Faction, Dictionary<Feeling, float> Feelings, int Gear, List<Fact> Facts);

    static Store S => Session.S;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#07060d");
        Session.Dirty = true;
        person = S.Person(Session.TalkTo);
        Interest.Touch(S, person.Id);
        text = $"\"{Conversation.Greeting(S, person)}\"";
        foreach (var q in Quests.Talked(S, person.Id))
        {
            text += $"\n(Quest complete: {q.Title})";
        }
        topics = Conversation.Topics(S, person);
        Refresh();
        Updates.Add(Update);
        Draws.Add(Draw);
    }

    void Update(World w, Frame f)
    {
        if (f.Engine.Actions.Pressed("ui_cancel", 0))
        {
            if (asking is not null)
            {
                asking = null;
                menu.Index = 0;
                return;
            }
            f.Engine.Scenes.Pop();
            return;
        }
        var entries = Entries();
        if (!menu.Update(f.Engine, entries.Count, 9))
        {
            return;
        }
        if (asking is { } things)
        {
            if (menu.Index >= things.Count)
            {
                asking = null;
                menu.Index = 0;
                return;
            }
            Show(Conversation.Choose(S, person, $"ask:{things[menu.Index].Id}", Session.Dice), f.Engine);
            asking = null;
            menu.Index = 0;
            return;
        }
        var topic = topics[menu.Index];
        if (topic.Id == "ask")
        {
            asking = Conversation.Askable(S, person);
            menu.Index = 0;
            return;
        }
        Show(Conversation.Choose(S, person, topic.Id, Session.Dice), f.Engine);
    }

    void Refresh()
    {
        card = new(
            S.NameOf(person.Id),
            person.FactionId is { } fid ? $" · {S.NameOf(fid)}" : "",
            Emotions.Current(S, person.Id, S.Game.PlayerId),
            Look.GearFor(Inventory.Weapon(S, person.Id)?.Def),
            [.. LoreGen.Known(S, person.Id).TakeLast(3)]);
    }

    void Show(Reply reply, Engine engine)
    {
        person = S.Person(person.Id);
        if (reply.Text != "")
        {
            text = reply.Text;
        }
        topics = Conversation.Topics(S, person);
        menu.Index = Math.Min(menu.Index, topics.Count - 1);
        if (reply.Hostile && Session.ExploreWorld is { } w)
        {
            var target = w.Query<Actor>().Where(x => x.A.PersonId == person.Id).Select(x => (Entity?)x.Entity).FirstOrDefault();
            var player = w.Query<Actor>().Where(x => x.A.Role == "player").Select(x => (Entity?)x.Entity).FirstOrDefault();
            if (target is { } t && player is { } p)
            {
                Emotions.Push(S, person.Id, S.Game.PlayerId, Feeling.Anger, 8);
                w.Set(t, w.Get<Fight>(t) with
                {
                    Side = "hostile",
                    Target = p,
                });
                w.Set(p, w.Get<Fight>(p) with
                {
                    Target = t,
                    Order = new Order("attack"),
                });
            }
        }
        Refresh();
        if (reply.Open == "trade")
        {
            Session.Trade = new(person.Id, "stock", "shop", $"{S.NameOf(person.Id)}'s stock");
            engine.Scenes.Push("inventory");
            return;
        }
        if (reply.Close)
        {
            engine.Scenes.Pop();
        }
    }

    List<string> Entries() => asking is { } things
        ? [.. things.Select(t => $"{t.Name} ({t.Kind})"), "Never mind"]
        : [.. topics.Select(t => t.Label)];

    void Draw(World w, IRenderer r)
    {
        var screen = Gfx.Engine.ScreenSize;
        r.FillRect(new RectF(0, 0, screen.X, screen.Y), new Color(0, 0, 0, 150));
        var box = new RectF(80, 70, screen.X - 160, screen.Y - 140);
        Gfx.Panel(r, box);

        // the portrait: the person's own layered sprite, big
        var portrait = new RectF(box.X + 24, box.Y + 24, 240, 260);
        Gfx.Panel(r, portrait, new Color(30, 22, 50, 255), Gfx.Dim);
        var look = person.Role == "drone" ? null : Look.Decode(person.Look);
        var gear = card.Gear;
        Gfx.Person(r, look, person.Model, gear, 0, Sheets.PoseIdle, new Vector2(portrait.X + portrait.W / 2, portrait.Y + portrait.H - 6), 7.5f);

        var name = card.Name;
        var feelings = card.Feelings;
        var attitude = Emotions.Attitude(feelings);
        var faction = card.Faction;
        r.DrawText(name, new Vector2(box.X + 290, box.Y + 24), Gfx.Cyan, 28);
        r.DrawText($"{person.Occupation}{faction}", new Vector2(box.X + 290, box.Y + 62), Gfx.Dim, 16);
        r.DrawText($"Seems {Emotions.Describe(feelings)} ({attitude:+0;-0;0})", new Vector2(box.X + 290, box.Y + 86), AttitudeColor(attitude), 16);

        // the emotion stack, strongest first
        var x = box.X + 290;
        foreach (var (kind, value) in feelings.Where(kv => kv.Value >= 0.5f).OrderByDescending(kv => kv.Value).Take(5))
        {
            var label = $"{kind} {value:0.0}";
            Gfx.Panel(r, new RectF(x, box.Y + 112, r.MeasureText(label, 13).X + 14, 22), new Color(40, 30, 60, 255), FeelingColor(kind));
            r.DrawText(label, new Vector2(x + 7, box.Y + 115), FeelingColor(kind), 13);
            x += r.MeasureText(label, 13).X + 22;
        }

        var lines = Gfx.Wrap(text, box.W - 330, 18);
        for (var i = 0; i < Math.Min(lines.Count, 7); i++)
        {
            r.DrawText(lines[i], new Vector2(box.X + 290, box.Y + 152 + i * 24), Color.White, 18);
        }

        // what they're known for
        var facts = card.Facts;
        for (var i = 0; i < facts.Count; i++)
        {
            foreach (var line in Gfx.Wrap("• " + facts[i].Text, 240, 13).Take(3).Select((l, k) => (l, k)))
            {
                r.DrawText(line.l, new Vector2(box.X + 24, box.Y + 300 + i * 54 + line.k * 16), Gfx.Dim, 13);
            }
        }

        var entries = Entries();
        menu.Draw(r, entries, new Vector2(box.X + 296, box.Y + 330), box.W - 340, 26, 9, 17);
        if (asking is not null)
        {
            r.DrawText("Ask about...", new Vector2(box.X + 290, box.Y + 306), Gfx.Amber, 15);
        }
        Gfx.Text(w, r, "{ui_up}{ui_down} choose  {ui_confirm} say  {ui_cancel} leave", new Vector2(box.X, box.Y + box.H + 10), Gfx.Dim, 15);
    }

    static Color AttitudeColor(int a) => a >= 2 ? Gfx.Good : a <= -3 ? Gfx.Danger : Gfx.Amber;

    static Color FeelingColor(Feeling f) => f switch
    {
        Feeling.Joy => Color.Hex("#ffd166"),
        Feeling.Trust => Color.Hex("#7dff9a"),
        Feeling.Fear => Color.Hex("#3aa86b"),
        Feeling.Surprise => Color.Hex("#36e0ff"),
        Feeling.Sadness => Color.Hex("#5a8bff"),
        Feeling.Disgust => Color.Hex("#c070ff"),
        Feeling.Anger => Color.Hex("#ff3355"),
        _ => Color.Hex("#ff9a3c"),
    };
}
