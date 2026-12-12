using System.Numerics;
using Motorwerk;

namespace Inheritance;

public sealed partial class ExploreScene
{
    static float TileSize => Sheets.Cell * Session.Tuning.Zoom;

    /// <summary>Screen position of a point in tiles.</summary>
    Vector2 ToScreen(Vector2 tiles) => tiles * TileSize - State.Camera;

    void UpdateCamera(World w)
    {
        var state = State;
        var screen = Gfx.Engine.ScreenSize;
        var size = new Vector2(state.Place.Width, state.Place.Height) * TileSize;
        var focus = w.Alive(state.Player) ? w.Get<Body>(state.Player).Pos * TileSize : size / 2;
        var cam = focus - screen / 2;
        cam.X = size.X <= screen.X ? (size.X - screen.X) / 2 : Math.Clamp(cam.X, 0, size.X - screen.X);
        cam.Y = size.Y <= screen.Y - 80 ? (size.Y - screen.Y) / 2 : Math.Clamp(cam.Y, -40, size.Y - screen.Y + 60);
        state.Camera = new Vector2(MathF.Round(cam.X), MathF.Round(cam.Y));
    }

    void DrawWorld(World w, IRenderer r)
    {
        UpdateCamera(w);
        var state = State;
        var place = state.Place;
        var t = TileSize;
        var time = (float)Gfx.Engine.Time;
        var tiles = Gfx.Sheet(Sheets.Tiles);
        var decals = Gfx.Sheet(Sheets.DecalSheet);
        var props = Gfx.Sheet(Sheets.PropSheet);
        var biomeRow = Sheets.Biome(place.Biome) * Sheets.TileColumns;
        var screen = Gfx.Engine.ScreenSize;
        var x0 = Math.Max(0, (int)(state.Camera.X / t));
        var y0 = Math.Max(0, (int)(state.Camera.Y / t));
        var x1 = Math.Min(place.Width - 1, (int)((state.Camera.X + screen.X) / t) + 1);
        var y1 = Math.Min(place.Height - 1, (int)((state.Camera.Y + screen.Y) / t) + 1);
        var exits = state.Exits.ToDictionary(e => (e.X, e.Y));

        // three passes: the tiles, then greebles (which may hang over a neighbouring tile), then decals and exits
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                Gfx.Frame(r, tiles, state.Layers[y * place.Width + x][0], new RectF(x * t - state.Camera.X, y * t - state.Camera.Y, t, t));
            }
        }
        var greebles = Gfx.Sheet(Sheets.GreebleSheet);
        foreach (var g in state.Greebles.Where(g => g.X > x0 - 2 && g.X < x1 + 1 && g.Y > y0 - 2 && g.Y < y1 + 1))
        {
            r.DrawTexture(greebles.Texture, greebles.Frames[g.Frame], new RectF(g.X * t - state.Camera.X, g.Y * t - state.Camera.Y, t, t), g.Rotation, g.Flip);
        }
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                var dest = new RectF(x * t - state.Camera.X, y * t - state.Camera.Y, t, t);
                var layers = state.Layers[y * place.Width + x];
                for (var i = 1; i < layers.Length; i++)
                {
                    Gfx.Frame(r, decals, layers[i], dest);
                }
                if (exits.TryGetValue((x, y), out var exit))
                {
                    Gfx.Frame(r, tiles, biomeRow + Sheets.ExitColumn(exit.Kind), dest);
                }
            }
        }

        foreach (var prop in state.Props)
        {
            var animated = prop.Kind is "sign" or "fire" or "terminal" or "vending" or "wreck" or "pipe" or "safe";
            var frame = Sheets.Prop(prop.Kind, animated ? (int)(time * (prop.Kind == "fire" ? 6 : 2) + prop.X) % 2 : 0);
            Gfx.Frame(r, props, frame, new RectF(prop.X * t - state.Camera.X, prop.Y * t - state.Camera.Y, t, t));
        }
        foreach (var item in state.Ground)
        {
            var def = Book.Current.Items[item.DefId];
            var scale = 0.7f / Math.Max(def.W, def.H);
            var size = new Vector2(def.W, def.H) * t * scale;
            var at = ToScreen(new Vector2(item.GX + 0.5f, item.GY + 0.5f)) - size / 2;
            Gfx.Item(r, item.DefId, new RectF(at, size));
        }

        var target = w.Alive(state.Player) ? w.Get<Fight>(state.Player).Target : null;
        var fx = Gfx.Sheet(Sheets.Effects);
        foreach (var (e, body, look) in w.Query<Body, Appearance>().OrderBy(x => x.A.Pos.Y).ToList())
        {
            var fight = w.Get<Fight>(e);
            var feet = ToScreen(body.Pos);
            if (w.TryGet<Pilot>(e, out var pilot) && pilot.Pad > 0)
            {
                r.FillRect(new RectF(feet.X - t * 0.3f, feet.Y + 2, t * 0.6f, 4), Gfx.PadColors[pilot.Pad]);
            }
            if (e == target)
            {
                Gfx.Frame(r, fx, Sheets.FxReticle, new RectF(feet.X - t / 2, feet.Y - t * 0.85f, t, t));
            }
            var pose = fight.Vitals.Down ? Sheets.PoseDown
                : body.Swing > 0 ? Sheets.PoseAttack
                : body.Moving ? ((int)(body.Walk * 7) % 2 == 0 ? Sheets.PoseWalkA : Sheets.PoseWalkB)
                : Sheets.PoseIdle;
            Gfx.Person(r, look.Look, look.Model, look.Gear, body.Dir, pose, feet, Session.Tuning.Zoom);
            if (!fight.Vitals.Down && (state.Combat || fight.Side == "hostile") && fight.Vitals.HP < fight.Vitals.MaxHP)
            {
                Gfx.Bar(r, new RectF(feet.X - 20, feet.Y - t - 4, 40, 6), fight.Vitals.HP / (float)fight.Vitals.MaxHP, SideColor(fight.Side));
            }
            if (fight.Side == "hostile" && !fight.Vitals.Down)
            {
                var name = w.Get<Actor>(e).Name;
                var width = r.MeasureText(name, 13).X;
                r.DrawText(name, new Vector2(feet.X - width / 2, feet.Y - t - 22), Gfx.Danger, 13);
            }
        }
        foreach (var (_, effect) in w.Query<Effect>())
        {
            var frame = effect.Frame + Math.Min(effect.Frames - 1, (int)(effect.Age / effect.Life * effect.Frames));
            var size = t * effect.Scale;
            var at = ToScreen(effect.Pos);
            Gfx.Frame(r, fx, frame, new RectF(at.X - size / 2, at.Y - size / 2, size, size));
        }
        foreach (var (_, fl) in w.Query<Floater>())
        {
            var at = ToScreen(fl.Pos);
            var width = r.MeasureText(fl.Text, 16).X;
            r.DrawText(fl.Text, new Vector2(at.X - width / 2 + 1, at.Y + 1), Color.Black, 16);
            r.DrawText(fl.Text, new Vector2(at.X - width / 2, at.Y), fl.Color, 16);
        }
        if (state.Focus is { } focus && w.Alive(state.Player))
        {
            var at = ToScreen(focus.Pos);
            Gfx.Frame(r, fx, Sheets.FxInteract, new RectF(at.X - t / 4, at.Y - t * 1.25f, t / 2, t / 2));
        }
    }

    public static string ClockText(double minutes)
    {
        var total = 130 + (int)minutes;
        return $"Day {total / 1440 + 1}, {total / 60 % 24:00}:{total % 60:00}";
    }

    void DrawHud(World w, IRenderer r)
    {
        var state = State;
        var screen = Gfx.Engine.ScreenSize;

        // where and when
        Gfx.Panel(r, new RectF(12, 12, 300, 58));
        r.DrawText(state.Hud.Place, new Vector2(22, 18), Gfx.Cyan, 18);
        r.DrawText($"{ClockText(state.Clock)} · {state.Hud.Money}¢", new Vector2(22, 44), Gfx.Dim, 14);

        // the party
        var y = 80f;
        foreach (var (e, actor, fight) in w.Query<Actor, Fight>().Where(x => x.A.Role is "player" or "drone").OrderBy(x => x.A.Role == "player" ? 0 : 1).ToList())
        {
            var pad = w.TryGet<Pilot>(e, out var p) ? p.Pad : -1;
            Gfx.Panel(r, new RectF(12, y, 300, 46), border: pad >= 0 ? Gfx.PadColors[pad] : Gfx.Dim);
            var label = actor.Name + (pad > 0 ? $"  (P{pad + 1})" : "");
            r.DrawText(label, new Vector2(20, y + 4), pad > 0 ? Gfx.PadColors[pad] : Color.White, 15);
            var status = fight.Vitals.Dead ? "DEAD" : fight.Vitals.Down ? "DOWN" : fight.Vitals.Stunned ? "STUNNED"
                : fight.Kit.Reloading > 0 ? "reloading" : Order.Describe(fight.Order.Kind).Split(' ')[0].ToLowerInvariant();
            var statusWidth = r.MeasureText(status, 13).X;
            r.DrawText(status, new Vector2(302 - statusWidth, y + 6), fight.Vitals.Active ? Gfx.Dim : Gfx.Danger, 13);
            Gfx.Bar(r, new RectF(20, y + 26, 180, 9), fight.Vitals.HP / (float)fight.Vitals.MaxHP, Gfx.Good);
            r.DrawText($"{fight.Vitals.HP}/{fight.Vitals.MaxHP} HP", new Vector2(206, y + 23), Color.White, 12);
            if (fight.Kit.Ranged)
            {
                r.DrawText($"{fight.Kit.Shots}", new Vector2(270, y + 23), Gfx.Amber, 12);
            }
            y += 50;
        }

        // the quests in hand
        var quests = state.Hud.Leads;
        if (quests.Count > 0)
        {
            var qh = 30 + quests.Count * 22f;
            Gfx.Panel(r, new RectF(screen.X - 372, 12, 360, qh), border: Gfx.Amber);
            r.DrawText("LEADS", new Vector2(screen.X - 362, 18), Gfx.Amber, 14);
            for (var i = 0; i < quests.Count; i++)
            {
                var title = quests[i].Vector != "" ? $"◆ {quests[i].Title}" : $"· {quests[i].Title}";
                r.DrawText(title, new Vector2(screen.X - 362, 40 + i * 22), Color.White, 14);
            }
        }

        // the combat clock
        if (state.Combat)
        {
            var cx = screen.X / 2;
            Gfx.Panel(r, new RectF(cx - 110, 12, 220, 40), border: Gfx.Danger);
            var text = $"COMBAT · second {state.CombatSeconds}";
            r.DrawText(text, new Vector2(cx - r.MeasureText(text, 16).X / 2, 16), Gfx.Danger, 16);
            Gfx.Bar(r, new RectF(cx - 100, 38, 200, 8), state.TickTimer / Session.Tuning.TickSeconds, Gfx.Danger);
        }

        // the message log
        var lines = state.Log.Where(l => l.Age < 14).TakeLast(6).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var (text, age, color) = lines[i];
            var alpha = (byte)Math.Clamp(255 - Math.Max(0, age - 10) * 64, 0, 255);
            var at = new Vector2(16, screen.Y - 60 - (lines.Count - i) * 20);
            r.DrawText(text, at + new Vector2(1, 1), new Color(0, 0, 0, alpha), 15);
            r.DrawText(text, at, color with { A = alpha }, 15);
        }

        // what the buttons do right now
        if (state.Focus is { } focus)
        {
            var prompt = $"{{interact}} {focus.Label}";
            var width = Icons.MeasureText(Gfx.Engine, prompt, 18).X;
            Gfx.Panel(r, new RectF(screen.X / 2 - width / 2 - 12, screen.Y - 92, width + 24, 32));
            Gfx.Text(w, r, prompt, new Vector2(screen.X / 2 - width / 2, screen.Y - 87), Color.White, 18);
        }
        var hints = "{attack} Attack  {target} Target  {pause} Orders  {inventory} Gear  {journal} Journal  {menu} Menu";
        var hw = Icons.MeasureText(Gfx.Engine, hints, 14).X;
        Gfx.Panel(r, new RectF(screen.X - hw - 28, screen.Y - 40, hw + 16, 30), border: Gfx.Dim);
        Gfx.Text(w, r, hints, new Vector2(screen.X - hw - 20, screen.Y - 35), Gfx.Dim, 14);
        var waiting = Enumerable.Range(1, InputState.MaxPads - 1).Any(i => Gfx.Engine.Input.Pads[i].Connected)
            && w.Query<Actor>().Any(x => x.A.Role == "drone" && !w.Has<Pilot>(x.Entity));
        if (waiting)
        {
            r.DrawText("Pads 2-8: press Start to fly a drone", new Vector2(screen.X - 300, screen.Y - 64), Gfx.Cyan, 13);
        }
    }
}
