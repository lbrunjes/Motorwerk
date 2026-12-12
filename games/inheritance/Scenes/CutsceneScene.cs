using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>
/// Plays a cutscene from <see cref="Cutscenes"/>: the intro after character creation (then the game starts), or an
/// ending when the heir wins or dies (then the end screen). A timeline of seconds; captions type out under the
/// picture, title cards fade in over it. Any confirm or cancel skips.
/// </summary>
public sealed partial class CutsceneScene() : Scene(defaults: false)
{
    float t;
    CutScript script = new("intro", 1, [], "explore");

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#06040e");
        script = Cutscenes.For(Session.S);
        // for headless checks: start part-way through (the "devTime" setting, in seconds)
        t = engine.Settings.Get("devTime", 0f);
        Updates.Add(Update);
        Draws.Add(Draw);
    }

    void Update(World w, Frame f)
    {
        t += f.Dt;
        var a = f.Engine.Actions;
        if (t >= script.Length || (t > 0.4f && (a.Pressed("ui_confirm", 0) || a.Pressed("ui_cancel", 0) || a.Pressed("pause", 0))))
        {
            if (script.Next == "explore")
            {
                Setup.Start(Session.S);
            }
            f.Engine.Scenes.Switch(script.Next);
        }
    }

    void Draw(World w, IRenderer r)
    {
        var screen = Gfx.Engine.ScreenSize;
        switch (script.Id)
        {
            case "intro":
                DrawIntro(r, screen);
                break;
            case "death":
                DrawDeath(r, screen);
                break;
            default:
                DrawEnding(r, screen, script.Id["ending:".Length..]);
                break;
        }
        DrawCaptions(w, r, screen);
    }

    /// <summary>Letterbox bars (they slide in), the current spoken line typed out with its speaker, and any title card.</summary>
    void DrawCaptions(World w, IRenderer r, Vector2 screen)
    {
        var bars = MathF.Min(1, t / 0.8f);
        r.FillRect(new RectF(0, 0, screen.X, 70 * bars), Color.Black);
        r.FillRect(new RectF(0, screen.Y - 120 * bars, screen.X, 120 * bars), Color.Black);

        var line = script.Lines.LastOrDefault(l => l.At <= t && l.Speaker != "card");
        if (line.Text is { } text)
        {
            var since = t - line.At;
            var shown = text[..Math.Min(text.Length, (int)(since * 48))];
            var (tag, color) = line.Speaker switch
            {
                "" => ("", Color.Hex("#ffebc8")),
                "news" => ("NEWS FEED", Gfx.Amber),
                "Mother" => ("MOTHER", Gfx.Pink),
                _ when line.Speaker == HeroFirst => (line.Speaker.ToUpperInvariant(), Color.White),
                _ => (line.Speaker.ToUpperInvariant(), Gfx.Cyan),
            };
            var y = screen.Y - 96;
            if (tag != "")
            {
                r.DrawText(tag, new Vector2(80, y), color, 15);
                y += 22;
            }
            var size = 22f;
            foreach (var row in Gfx.Wrap(shown, screen.X - 160, size).Take(2))
            {
                r.DrawText(row, new Vector2(80, y), tag == "" ? color : Color.Hex("#f0ece4"), size);
                y += 28;
            }
        }

        var card = script.Lines.LastOrDefault(l => l.At <= t && l.Speaker == "card");
        if (card.Text is { } title && t - card.At < (title == script.Lines.Last().Text ? 99 : 3.4f))
        {
            var since = t - card.At;
            var fade = MathF.Min(1, since / 0.8f) * MathF.Min(1, (title == script.Lines.Last().Text ? 99 : 3.4f - since) / 0.6f);
            var big = title is "INHERITANCE" or "INHERITANCE CLAIMED" or "THE LINE ENDS";
            var size = big ? 64f : 26f;
            var measure = r.MeasureText(title, size);
            var at = new Vector2((screen.X - measure.X) / 2, big ? screen.Y / 2 - measure.Y / 2 - 20 : 96);
            r.DrawText(title, at + new Vector2(2, 2), new Color(0, 0, 0, (byte)(200 * fade)), size);
            r.DrawText(title, at, (big ? Gfx.Amber : Color.Hex("#e8e6e3")) with { A = (byte)(255 * fade) }, size);
        }
        Gfx.Text(w, r, "{ui_confirm} skip", new Vector2(screen.X - 140, 26), Gfx.Dim, 15);
    }

    static string HeroFirst
    {
        get
        {
            var name = Session.S.NameOf(Session.S.Game.PlayerId);
            return name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
        }
    }

    /// <summary>A full-screen fade: black (or any colour) at the given strength 0..1.</summary>
    static void Fade(IRenderer r, Vector2 screen, float amount, Color color)
    {
        if (amount > 0)
        {
            r.FillRect(new RectF(0, 0, screen.X, screen.Y), color with { A = (byte)(255 * Math.Clamp(amount, 0, 1)) });
        }
    }

    const float Scale = 2;

    /// <summary>
    /// Draws a sky layer scrolled by <paramref name="scroll"/> pixels, repeated to fill the width. With
    /// <paramref name="litFrom"/> set, the layer is the dark frame left of that screen x and the lit frame right of
    /// it: the blackout sweeping across the city.
    /// </summary>
    static void Layer(IRenderer r, Vector2 screen, string name, int frame, float scroll, Vector2 shake, float? litFrom = null)
    {
        var sheet = Gfx.Sheet(name, Sheets.SkyW, Sheets.SkyH);
        var (w, h) = (Sheets.SkyW * Scale, Sheets.SkyH * Scale);
        var x = -(scroll % w);
        if (x > 0)
        {
            x -= w;
        }
        for (; x < screen.X; x += w)
        {
            var dest = new RectF(x + shake.X, screen.Y - h + shake.Y, w, h);
            if (litFrom is not { } sweep)
            {
                Gfx.Frame(r, sheet, frame, dest);
                continue;
            }
            Gfx.Frame(r, sheet, Sheets.SkyDark, dest);
            var cut = Math.Clamp(sweep - x, 0, w);
            if (cut < w)
            {
                var src = sheet.Frames[Sheets.SkyLit];
                r.DrawTexture(sheet.Texture, new RectF(src.X + cut / Scale, src.Y, src.W - cut / Scale, src.H), new RectF(x + cut + shake.X, dest.Y, w - cut, h));
            }
        }
    }

    /// <summary>Rain: streaks placed by index and time, so it falls the same way every time it plays.</summary>
    void Rain(IRenderer r, Vector2 screen, int count, Color color)
    {
        for (var i = 0; i < count; i++)
        {
            var x = ((i * 97.3f) - t * 260) % (screen.X + 40);
            var y = ((i * 53.7f) + t * (820 + i % 7 * 40)) % (screen.Y + 40);
            if (x < 0)
            {
                x += screen.X + 40;
            }
            r.FillRect(new RectF(x - 20, y - 20, 1.5f, 14), color);
        }
    }

    /// <summary>A searchlight: a cone of translucent slices from a point to where it's pointing.</summary>
    static void Beam(IRenderer r, Vector2 from, Vector2 to, float width, Color color)
    {
        const int slices = 36;
        for (var k = 1; k <= slices; k++)
        {
            var at = Vector2.Lerp(from, to, k / (float)slices);
            var span = width * k / slices + 4;
            r.FillRect(new RectF(at.X - span / 2, at.Y, span, Vector2.Distance(from, to) / slices + 1), color);
        }
    }

    /// <summary>Screen shake from each impact, decaying over a second and a bit.</summary>
    Vector2 Shake(params float[] impacts)
    {
        var amount = impacts.Sum(at => t > at ? MathF.Max(0, 1 - (t - at) / 1.3f) : 0) * 9;
        return new Vector2(MathF.Sin(t * 83) * amount, MathF.Cos(t * 67) * amount * 0.8f);
    }

    /// <summary>A missile flying from a to b over a time span, with a smoke trail behind it.</summary>
    void MissileShot(IRenderer r, Vector2 from, Vector2 to, float start, float duration, float size = 3)
    {
        if (t < start || t > start + duration)
        {
            return;
        }
        var missile = Gfx.Sheet("missile.png", 16, 8);
        var fx = Gfx.Sheet(Sheets.Effects);
        var k = (t - start) / duration;
        for (var i = 6; i >= 1; i--)
        {
            var back = Math.Max(0, k - i * 0.035f);
            var p = Vector2.Lerp(from, to, back);
            var s = 20 + i * 7;
            Gfx.Frame(r, fx, Sheets.FxSmoke + Math.Min(3, i / 2), new RectF(p.X - s / 2, p.Y - s / 2, s, s));
        }
        var at = Vector2.Lerp(from, to, k);
        var angle = MathF.Atan2(to.Y - from.Y, to.X - from.X) * 180 / MathF.PI;
        r.DrawTexture(missile.Texture, missile.Frames[(int)(t * 14) % 2], new RectF(at.X - 8 * size, at.Y - 4 * size, 16 * size, 8 * size), angle);
    }

    /// <summary>The intro, shot by shot: the ride, the blackout, the gunships, the tower hit, the lock tone, the fall.</summary>
    void DrawIntro(IRenderer r, Vector2 screen)
    {
        var tower = Gfx.Sheet("tower.png", Sheets.TowerW, Sheets.TowerH);
        var car = Gfx.Sheet("aircar.png", Sheets.AircarW, Sheets.AircarH);
        var gunship = Gfx.Sheet("gunship.png", Sheets.GunshipW, Sheets.GunshipH);
        var fx = Gfx.Sheet(Sheets.Effects);
        const float blackout = 10.6f, towerHit = 21.2f, carHit = 26.4f, fallen = 29.6f;
        var shake = Shake(towerHit, carHit);
        var lights = t < blackout ? (float?)null : blackout + 1.2f > t ? screen.X * (1 - (t - blackout) / 1.2f) : screen.X + 1;
        var sky = t < blackout ? Sheets.SkyLit : Sheets.SkyDark;

        // the close shots: the car big in frame, the city racing past behind it
        var close = t is > 3f and < blackout || t is > 23.4f and < carHit;
        if (close)
        {
            Layer(r, screen, "sky_far.png", sky, t * 20, shake * 0.3f);
            if (t < blackout)
            {
                var far = new RectF(1010 - t * 4, 250, Sheets.TowerW * 0.7f, Sheets.TowerH * 0.7f);
                Gfx.Frame(r, tower, 0, far);
            }
            else
            {
                var far = new RectF(1010 - t * 4, 250, Sheets.TowerW * 0.7f, Sheets.TowerH * 0.7f);
                Gfx.Frame(r, tower, 2, far);
            }
            Layer(r, screen, "sky_mid.png", sky, t * 140, shake * 0.6f);
            Rain(r, screen, 90, new Color(150, 170, 210, 70));
            var bob = MathF.Sin(t * 2.1f) * 8;
            var size = new Vector2(Sheets.AircarW, Sheets.AircarH) * 7;
            r.DrawTexture(car.Texture, car.Frames[(int)(t * 10) % 2], new RectF(screen.X / 2 - size.X / 2 - 60 + shake.X, 250 + bob + shake.Y, size.X, size.Y), MathF.Sin(t * 1.3f) * 2);
            Layer(r, screen, "sky_near.png", sky, t * 420, shake);
            Rain(r, screen, 70, new Color(190, 205, 235, 110));
            if (t > 23.4f)
            {
                // the lock tone: the frame strobes red, and something is coming
                var pulse = (int)(t * 6) % 2 == 0 ? 70 : 0;
                Fade(r, screen, pulse / 255f, Color.Hex("#ff1030"));
                MissileShot(r, new Vector2(screen.X + 60, 120), new Vector2(screen.X / 2 + 120, 330), 25f, 1.4f, 5);
            }
            return;
        }

        // the wide shots
        Layer(r, screen, "sky_far.png", sky, t * 8, shake * 0.3f, lights);
        var towerFrame = t < towerHit ? 0 : t < towerHit + 1.4f ? 1 : t < carHit + 0.2f ? 2 : 3;
        var towerAt = new RectF(860 - t * 5 + shake.X * 0.6f, 40 + shake.Y * 0.6f + (towerFrame == 3 ? MathF.Min(1, (t - carHit - 0.2f) / 3) * 60 : 0), Sheets.TowerW * 2, Sheets.TowerH * 2);
        Gfx.Frame(r, tower, towerFrame, towerAt);
        Layer(r, screen, "sky_mid.png", sky, t * 30, shake * 0.6f, lights);

        // gunships slide in from the right and hold, searchlights sweeping
        var ships = new[] { new Vector2(700, 150), new Vector2(980, 250), new Vector2(560, 300) };
        if (t > 15f && t < fallen)
        {
            for (var i = 0; i < ships.Length; i++)
            {
                var arrive = Math.Clamp((t - 15f - i * 0.5f) / 2.2f, 0, 1);
                var ease = 1 - (1 - arrive) * (1 - arrive);
                var pos = Vector2.Lerp(new Vector2(screen.X + 200 + i * 120, ships[i].Y - 60), ships[i], ease) + new Vector2(0, MathF.Sin(t * 1.7f + i) * 6) + shake * 0.8f;
                ships[i] = pos;
                var sweep = MathF.Sin(t * 0.9f + i * 2) * 160;
                Beam(r, pos + new Vector2(30, 80), pos + new Vector2(-40 + sweep, 520), 180, new Color(230, 240, 255, 14));
                var size = new Vector2(Sheets.GunshipW, Sheets.GunshipH) * 2.4f;
                Gfx.Frame(r, gunship, (int)(t * 8 + i) % 2, new RectF(pos.X, pos.Y, size.X, size.Y));
            }
            // a volley from each into the tower: the hole is at (96, 120) on its sheet
            var target = new Vector2(towerAt.X + 96 * 2, towerAt.Y + 120 * 2);
            for (var i = 0; i < ships.Length; i++)
            {
                MissileShot(r, ships[i] + new Vector2(100, 70), target + new Vector2(i * 14 - 14, i * 10), towerHit - 1.6f + i * 0.12f, 1.6f - i * 0.12f);
            }
        }
        if (t > towerHit && t < towerHit + 2.4f)
        {
            for (var i = 0; i < 3; i++)
            {
                var boom = (int)((t - towerHit - i * 0.25f) * 7);
                if (boom is >= 0 and < 6)
                {
                    var s = 170 + i * 40;
                    Gfx.Frame(r, fx, Sheets.FxExplosion + boom, new RectF(towerAt.X + 192 - s / 2 + i * 30 - 30, towerAt.Y + 240 - s / 2 - i * 20, s, s));
                }
            }
        }

        // the car: small in the wide shot, crossing; hit, it spirals down trailing smoke and fire
        var carPos = new Vector2(t < 3 ? 120 + t * 60 : 260 + t * 9, 340 + MathF.Sin(t * 1.7f) * 10);
        var rotation = 0f;
        var frame = (int)(t * 8) % 2;
        if (t > carHit)
        {
            var fall = t - carHit;
            carPos = new Vector2(520 + fall * 120, 300 + fall * fall * 70);
            frame = 2;
            rotation = fall * 160;
            for (var i = 0; i < 8; i++)
            {
                var trail = carPos - new Vector2(i * 22 + 10, i * 30 + fall * 10 - 30);
                Gfx.Frame(r, fx, Sheets.FxSmoke + (i + (int)(t * 6)) % 4, new RectF(trail.X, trail.Y, 50 + i * 12, 50 + i * 12));
            }
        }
        if (t < fallen)
        {
            var size = new Vector2(Sheets.AircarW, Sheets.AircarH) * (t < 3 ? 1.6f : 2.6f);
            r.DrawTexture(car.Texture, car.Frames[frame], new RectF(carPos.X + shake.X, carPos.Y + shake.Y, size.X, size.Y), rotation);
        }
        if (t > carHit && t < carHit + 0.9f)
        {
            Gfx.Frame(r, fx, Sheets.FxExplosion + Math.Min(5, (int)((t - carHit) * 7)), new RectF(520 - 80, 300 - 90, 220, 220));
        }

        Layer(r, screen, "sky_near.png", sky, t * 70, shake, lights);
        Rain(r, screen, t > fallen ? 160 : 110, new Color(170, 190, 225, 80));

        // the hit, the blackness after, and the burning skyline faded up under the narration
        Fade(r, screen, (t - carHit) < 0 ? 0 : 0.9f * (1 - (t - carHit) / 0.5f), new Color(255, 236, 214, 255));
        if (t > fallen - 0.8f)
        {
            var dark = t < fallen + 1.2f ? MathF.Min(1, (t - fallen + 0.8f) / 0.8f) : 1 - MathF.Min(0.45f, (t - fallen - 1.2f) / 3f);
            Fade(r, screen, dark, Color.Black);
        }
        if (t is > blackout and < blackout + 0.5f && (int)(t * 20) % 3 == 0)
        {
            Fade(r, screen, 0.5f, Color.Black);
        }
    }

    /// <summary>
    /// An ending: the attacker's tower, slowly pushed in on. Blood: night, the top floor blown out, police lights below.
    /// Ruin: dawn, and the tower going dark floor by floor from the top while the ticker falls. Exposure: night,
    /// and when the news cuts in every panel on the tower becomes the footage.
    /// </summary>
    void DrawEnding(IRenderer r, Vector2 screen, string vector)
    {
        var vanta = Gfx.Sheet("vanta.png", Sheets.TowerW, Sheets.TowerH);
        var sky = vector == "ruin" ? Sheets.SkyDawn : Sheets.SkyLit;
        Layer(r, screen, "sky_far.png", sky, t * 6, Vector2.Zero);
        Layer(r, screen, "sky_mid.png", sky, 60 + t * 14, Vector2.Zero);
        // the tower stands in front of the mid skyline, pushed in on slowly
        var zoom = 2f + t * 0.02f;
        var size = new Vector2(Sheets.TowerW, Sheets.TowerH) * zoom;
        var at = new RectF(screen.X / 2 - size.X / 2, 80 - t * 1.5f, size.X, size.Y);
        switch (vector)
        {
            case "blood":
                Gfx.Frame(r, vanta, Sheets.VantaBlown, at);
                break;
            case "ruin":
                // the dark frame revealed from the top down: floors going out one after another
                Gfx.Frame(r, vanta, Sheets.VantaLit, at);
                var k = Math.Clamp((t - 3f) / 10f, 0, 1);
                var src = vanta.Frames[Sheets.VantaDark];
                var rows = Sheets.TowerH * k;
                rows -= rows % 5;
                if (rows > 0)
                {
                    r.DrawTexture(vanta.Texture, new RectF(src.X, src.Y, src.W, rows), new RectF(at.X, at.Y, at.W, rows * zoom));
                }
                break;
            default:
                var cut = 2.4f;
                Gfx.Frame(r, vanta, t < cut ? Sheets.VantaLit : Sheets.VantaBroadcast, at);
                if (t is > 2.2f and < 2.9f && (int)(t * 24) % 2 == 0)
                {
                    // the cut-in glitches
                    for (var i = 0; i < 8; i++)
                    {
                        r.FillRect(new RectF(0, (i * 97 + t * 900) % screen.Y, screen.X, 6), new Color(255, 255, 255, 40));
                    }
                }
                break;
        }
        Layer(r, screen, "sky_near.png", sky, 200 + t * 30, Vector2.Zero);
        if (vector == "blood")
        {
            // police lights washing the street from below, and the rain
            var blue = (int)(t * 3) % 2 == 0;
            r.FillRect(new RectF(0, screen.Y - 300, screen.X, 300), blue ? new Color(60, 90, 255, 26) : new Color(255, 40, 70, 26));
            Rain(r, screen, 150, new Color(170, 190, 225, 90));
        }
        if (vector == "ruin" && t > 2.4f)
        {
            // the ticker, falling
            var drop = MathF.Min(98.4f, (t - 2.4f) * 14);
            var bar = new RectF(0, screen.Y - 170, screen.X, 34);
            r.FillRect(bar, new Color(10, 8, 16, 220));
            var text = $"VNT  {-drop:0.0}%   HALTED   ·   VNT  {-drop:0.0}%   ·   MARGIN CALL   ·   ";
            var scroll = t * 120 % 700;
            for (var x = -scroll; x < screen.X; x += 700)
            {
                r.DrawText(text, new Vector2(x, bar.Y + 6), Gfx.Danger, 20);
            }
        }
        Fade(r, screen, 1 - t / 1.5f, Color.Black);
        Fade(r, screen, (t - 18.6f) / 0.8f * 0.85f, Color.Black);
    }

    /// <summary>The death: a wet street in the rain, the heir face down, and a drone that survived hovering over them.</summary>
    void DrawDeath(IRenderer r, Vector2 screen)
    {
        var s = Session.S;
        var street = Gfx.Sheet("street.png", Sheets.SkyW, Sheets.SkyH);
        var drift = t * 3;
        Gfx.Frame(r, street, Sheets.SkyDark, new RectF(-drift - 20, 0, screen.X + 60, screen.Y));
        var player = s.Person(s.Game.PlayerId);
        var feet = new Vector2(screen.X / 2 - 40, screen.Y - 205);
        Gfx.Person(r, Look.Decode(player.Look), "", -1, 1, Sheets.PoseDown, feet, 6);
        var drone = s.Db.People.Where(p => p.Role == "drone" && p.Alive).OrderBy(p => p.Id).FirstOrDefault();
        if (drone is not null)
        {
            var hover = MathF.Sin(t * 2.4f) * 6;
            Gfx.Person(r, null, drone.Model, -1, 0, Sheets.PoseIdle, feet + new Vector2(170, -60 + hover), 5);
        }
        Rain(r, screen, 220, new Color(170, 190, 225, 110));
        Fade(r, screen, 1 - t / 2f, Color.Black);
        Fade(r, screen, (t - 12.6f) / 0.8f * 0.85f, Color.Black);
    }
}
