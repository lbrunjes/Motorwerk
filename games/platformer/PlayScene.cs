using System.Numerics;
using Motorwerk;

namespace Platformer;

/// <summary>
/// The game: joins and leaves devices, steps the match at 60 per second, follows the players with the camera and
/// draws the level and HUD. Start (on a joined pad) or Tab opens the level menu; the menu or the links at the top
/// right open the level editor. Both are pushed on top, so the game waits underneath.
/// </summary>
public sealed class PlayScene : Scene
{
    Engine engine = null!;
    LevelStore store = null!;
    Match match = null!;
    Dictionary<string, Controls> devices = [];
    float pending;
    bool padInfo;

    static readonly RectF LevelsLink = new(1280 - 170, 8, 162, 22);
    static readonly RectF EditorLink = new(1280 - 170, 34, 162, 22);

    public override void Enter(Engine engine)
    {
        this.engine = engine;
        Background = Color.Hex("#111111");
        store = new LevelStore(engine);
        match = new Match(engine.Settings.Get("tuning", new Tuning()), new Sfx(engine));
        var first = store.List().FirstOrDefault();
        match.Load(first is null ? Level.Default() : store.Load(first.Id) ?? Level.Default());
        match.UpdateCamera(engine.ScreenSize, snap: true);
        Updates.Add(Update);
        Draws.Add(Draw);
    }

    /// <summary>Plays a level from the store (the editor's Play, or the level menu).</summary>
    public void Play(Level level)
    {
        match.Load(level);
        match.UpdateCamera(engine.ScreenSize, snap: true);
    }

    void Update(World w, Frame f)
    {
        devices = Controls.Poll(engine, devices);
        if (engine.Actions.Pressed("mute"))
        {
            match.Sfx?.ToggleMute();
        }
        if (engine.Actions.Pressed("pad_info"))
        {
            padInfo = !padInfo;
        }
        if (f.Input.MousePressed(MouseButton.Left) && LevelsLink.Contains(f.Input.MousePosition) || WantsMenu())
        {
            OpenMenu();
            return;
        }
        if (f.Input.MousePressed(MouseButton.Left) && EditorLink.Contains(f.Input.MousePosition))
        {
            OpenEditor(match.Level.Id is null ? null : match.Level);
            return;
        }

        // Fixed steps; presses count in the first step only, so they're never doubled.
        pending = MathF.Min(pending + f.Dt, 0.25f);
        var input = devices;
        while (pending >= Match.Dt)
        {
            match.Step(input, engine.ScreenSize);
            input = devices.ToDictionary(d => d.Key, d => d.Value.Steady());
            pending -= Match.Dt;
        }
        if (match.WantsNextLevel)
        {
            // The next level in play order, wrapping round; a level not in the store just restarts.
            var next = store.After(match.Level.Id) is { } id ? store.Load(id) : null;
            Play(next ?? match.Level);
        }
    }

    /// <summary>Start on a joined pad, or the keyboard's menu key (Start on a pad that hasn't joined joins instead).</summary>
    bool WantsMenu() => devices.Values.Any(d => d.Hit("menu") && (d.IsKeyboard || match.Players.Any(p => p?.DeviceId == d.Id)));

    void OpenMenu()
    {
        match.Sfx?.Silence();
        engine.Scenes.Register("levels", () => new LevelsScene(store, match.Level.Id, Play, OpenEditor));
        engine.Scenes.Push("levels");
    }

    /// <summary>Opens the editor on a level (null starts a new one). Its Play saves the level and plays it here.</summary>
    void OpenEditor(Level? level)
    {
        match.Sfx?.Silence();
        engine.Scenes.Register("editor", () => new EditorScene(store, level, Play));
        engine.Scenes.Push("editor");
    }

    // ---------------- drawing ----------------

    void Draw(World w, IRenderer r)
    {
        if (engine.Scenes.Current is EditorScene or EditorMenuScene)
        {
            return;   // the editor covers the whole screen
        }
        var screen = new RectF(Vector2.Zero, engine.ScreenSize);
        Art.Sky(r, screen);
        var view = new View(match.Camera, match.Zoom, screen);
        var pen = Pen.World(r, view);
        Art.Tiles(pen, match.Level, view.Visible, new TileLook(match.SwitchOn, Editor: false, match.Time, match.CheckpointColors()));
        foreach (var e in match.Elevators)
        {
            if (e.Min != e.Max)
            {
                // Faint rails showing the platform's path.
                var rail = new Color(255, 255, 255, 31);
                if (e.Horizontal)
                {
                    pen.Fill(e.Min, e.Y + e.H / 2 - 1, e.Max - e.Min + e.W, 2, rail);
                }
                else
                {
                    pen.Fill(e.X + 3, e.Min, 2, e.Max - e.Min + e.H, rail);
                    pen.Fill(e.X + e.W - 5, e.Min, 2, e.Max - e.Min + e.H, rail);
                }
            }
            Art.Elevator(pen, e.X, e.Y, e.W);
        }
        foreach (var c in match.Crates)
        {
            Art.Crate(pen, c.X, c.Y, c.W, c.H);
        }
        foreach (var q in match.Particles)
        {
            pen.Fill(q.X - q.Size / 2, q.Y - q.Size / 2, q.Size, q.Size, Pen.Alpha(q.Color, MathF.Max(0, q.Life / q.Max)));
        }
        foreach (var p in match.Players.OfType<Player>())
        {
            PlayerArt.Draw(pen, p);
        }
        DrawHud(w, r);
        if (padInfo)
        {
            DrawPadInfo(r);
        }
    }

    static string Ordinal(int n)
    {
        var suffix = (n % 100) is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return $"{n}{suffix}";
    }

    static void Shadowed(IRenderer r, string text, Vector2 at, Color color, float size)
    {
        r.DrawText(text, at + new Vector2(2, 2), new Color(0, 0, 0, 200), size);
        r.DrawText(text, at, color, size);
    }

    void DrawHud(World w, IRenderer r)
    {
        // All eight slots share one row, left of the Levels and Level editor links.
        const float slotH = 34, gap = 6;
        var size = engine.ScreenSize;
        var perRow = Level.MaxPlayers;
        var slotW = (LevelsLink.X - 8 - gap * perRow) / perRow;
        var anyPad = devices.Keys.Any(id => id.StartsWith("pad"));
        for (var i = 0; i < Level.MaxPlayers; i++)
        {
            var p = match.Players[i];
            var x = 8 + i % perRow * (slotW + gap);
            var y = 8 + i / perRow * (slotH + gap);
            r.FillRect(new RectF(x, y, slotW, slotH), new Color(0, 0, 0, p is null ? (byte)64 : (byte)140));
            r.FillRect(new RectF(x, y, 6, slotH), p?.Color ?? Pen.Alpha(Art.SlotColor(i), 0.35f));
            r.DrawText(p?.Label ?? $"P{i + 1}", new(x + 12, y + 3), Color.White, 13);
            if (p is null)
            {
                Icons.DrawText(w, r, anyPad ? "Press {jump} to join" : "{k1_jump} or {k2_jump} to join", new(x + 12, y + 19), new Color(170, 170, 170), 11);
                continue;
            }
            var connected = devices.ContainsKey(p.DeviceId);
            var device = connected ? p.DeviceName : $"{p.DeviceName} (gone)";
            r.DrawText(device.Length > 20 ? device[..19] + "…" : device, new(x + 12, y + 19), connected ? new Color(221, 221, 221) : Color.Hex("#ff8080"), 11);
            if (p.Finished)
            {
                var place = match.FinishOrder.FindIndex(o => o.Slot == p.Slot) + 1;
                var mark = place > 0 ? $"✓ {Ordinal(place)}" : "✓";
                r.DrawText(mark, new(x + slotW - 6 - r.MeasureText(mark, 12).X, y + 3), Color.Hex("#9fd49f"), 12);
            }
        }

        foreach (var (rect, text) in new[] { (LevelsLink, "Levels  (Start / Tab)"), (EditorLink, "Level editor") })
        {
            var hover = rect.Contains(engine.Input.MousePosition);
            r.FillRect(rect, new Color(0, 0, 0, hover ? (byte)204 : (byte)128));
            r.DrawText(text, new(rect.X + 8, rect.Y + 4), new Color(221, 221, 221), 13);
        }

        var atGoal = match.Players.Count(p => p?.Finished == true);
        var joined = match.Players.Count(p => p is not null);
        var lines = new[]
        {
            $"Level: {match.Level.Name}   ·   Lever: {(match.SwitchOn ? "ON" : "OFF")}   ·   At goal: {atGoal}/{joined} (everyone must reach it)",
            "Controller: {Pad.LStick} move  {jump} jump  {throw} throw  {use} use  {rename} rename  {color_prev}{color_next} colour  {down}+{jump} drop through  {start} join / levels  {leave} leave",
            "Keyboard 1: {k1_left}{k1_right} move  {k1_jump} jump  {k1_down}+jump drop  {k1_use} use  {k1_throw} throw  {k1_rename} rename  {k1_color_next} colour  {k1_leave} leave  {k1_menu} levels",
            "Keyboard 2: {k2_left}{k2_right} move  {k2_jump} jump  {k2_down}+jump drop  {k2_use} use  {k2_throw} throw  {k2_rename} rename  {k2_color_next} colour  {k2_leave} leave"
                + $"      {{pad_info}} controller info  ·  {{mute}} sound {(match.Sfx?.Muted == true ? "OFF" : "on")}",
        };
        for (var i = 0; i < lines.Length; i++)
        {
            var at = new Vector2(10, size.Y - 22 - (lines.Length - 1 - i) * 21);
            Icons.DrawText(w, r, lines[i], at + new Vector2(1, 1), new Color(0, 0, 0, 128), 13);
            Icons.DrawText(w, r, lines[i], at, new Color(232, 232, 232), 13);
        }

        if (match.Finishing)
        {
            DrawFinish(w, r, size);
        }
        else if (joined == 0)
        {
            var title = anyPad ? "Press {jump} on a controller (or {k1_jump} / {k2_jump}) to join" : "Press {k1_jump} or {k2_jump} to join";
            var tw = Icons.MeasureText(engine, title, 30).X;
            Icons.DrawText(w, r, title, new(size.X / 2 - tw / 2, size.Y / 2 - 20), Color.White, 30);
            const string sub = "Up to 8 players: plug in controllers any time, and two can share the keyboard.";
            r.DrawText(sub, new(size.X / 2 - r.MeasureText(sub, 15).X / 2, size.Y / 2 + 22), new Color(204, 204, 204), 15);
        }
    }

    void DrawFinish(World w, IRenderer r, Vector2 size)
    {
        r.FillRect(new RectF(0, size.Y / 2 - 70, size.X, 140), new Color(0, 0, 0, 115));
        const string title = "Level complete!";
        Shadowed(r, title, new(size.X / 2 - r.MeasureText(title, 40).X / 2, size.Y / 2 - 62), Color.Hex("#f1c40f"), 40);

        // The finish order, each entry in that player's colour.
        var present = match.Players.OfType<Player>().Select(p => p.Slot).ToHashSet();
        var parts = match.FinishOrder.Where(o => present.Contains(o.Slot)).Select((o, i) => (Text: $"{Ordinal(i + 1)} {o.Label}", o.Color)).ToList();
        const string sep = "    ";
        var total = parts.Sum(p => r.MeasureText(p.Text + sep, 20).X) - r.MeasureText(sep, 20).X;
        var x = size.X / 2 - total / 2;
        foreach (var (text, color) in parts)
        {
            r.DrawText(text, new(x, size.Y / 2 - 6), color, 20);
            x += r.MeasureText(text + sep, 20).X;
        }

        var what = match.Level.Id is not null ? "Next level" : "Restarting";
        var line = $"{what} in {MathF.Ceiling(MathF.Max(0, match.FinishTimer))}…   ({{jump}}, {{k1_jump}} or {{k2_use}} to skip)";
        var lw = Icons.MeasureText(engine, line, 17).X;
        Icons.DrawText(w, r, line, new(size.X / 2 - lw / 2, size.Y / 2 + 32), new Color(238, 238, 238), 17);
    }

    /// <summary>F2: what the engine reports for each pad, and who it belongs to.</summary>
    void DrawPadInfo(IRenderer r)
    {
        var lines = new List<string> { "Controllers   (F2 to hide)" };
        for (var i = 0; i < InputState.MaxPads; i++)
        {
            var pad = engine.Input.Pads[i];
            if (!pad.Connected)
            {
                lines.Add($"[{i + 1}] empty");
                continue;
            }
            var owner = match.Players.FirstOrDefault(p => p?.DeviceId == $"pad{i}");
            var pressed = Enum.GetValues<PadButton>().Where(pad.Held).Select(b => b.ToString());
            var axes = string.Join(" ", Enum.GetValues<PadAxis>().Select(a => pad.Axis(a).ToString("0.00")));
            lines.Add($"[{i + 1}] {pad.Name}   {(owner is null ? "not joined" : $"→ P{owner.Slot + 1}")}");
            lines.Add($"      axes: {axes}   pressed: {(pressed.Any() ? string.Join(",", pressed) : "-")}");
        }
        var width = lines.Max(l => r.MeasureText(l, 14).X) + 24;
        var height = lines.Count * 19 + 16;
        var box = new RectF(10, engine.ScreenSize.Y / 2 - height / 2, width, height);
        r.FillRect(box, new Color(0, 0, 0, 217));
        for (var i = 0; i < lines.Count; i++)
        {
            r.DrawText(lines[i], new(box.X + 12, box.Y + 8 + i * 19), Color.Hex("#9fd49f"), 14);
        }
    }
}
