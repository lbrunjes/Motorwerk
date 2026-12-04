using System.Numerics;
using Motorwerk;

namespace Demo;

record Player(int Index, int Score = 0);
record Coin;
record Hud;
record Wall;
record Palace(int Number);

sealed class PlayScene : Scene
{
    const float Speed = 320, Scale = 4;
    public static readonly Color[] PlayerColors =
        [Color.Red, Color.Blue, Color.Green, Color.Yellow, Color.Hex("#c060ff"), Color.Hex("#ff9030"), Color.Hex("#40e0e0"), Color.Hex("#ff70b0")];

    SpriteSheet hero = null!;
    Sound pickup = null!;
    // The part of a player that bumps into walls and grabs coins: the sprite minus a small margin.
    static readonly Vector2 HitInset = new(8), HitSize = new(16 * Scale - 16);

    float roundLength, coinBonus; // from config.json (or the player's game.settings.json)
    bool trees; // the Options screen can turn trees off
    float timeLeft;
    Level level = null!;

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#1d3557");
        roundLength = engine.Settings.Get("roundSeconds", 30f);
        coinBonus = engine.Settings.Get("coinBonus", 1f);
        trees = engine.Settings.Get("trees", true);
        hero = engine.Assets.Sheet("hero.png", "hero.json");
        pickup = engine.Assets.Sound("pickup.wav");
        NewLevel(engine.ScreenSize);
        World.Create(new Transform(new(20, 16)), new Label("", Color.White, 24, Layer: 10), new Hud());
        Updates.AddRange([JoinPlayers, ColorPalaces, MovePlayers, CollectCoins, RoundTimer]);
    }

    /// <summary>
    /// Builds a fresh level: walls, 宫 palaces and coins, with every player moved to an open spot.
    /// Used at the start and whenever the clock runs away (see <see cref="RoundTimer"/>).
    /// </summary>
    void NewLevel(Vector2 screen)
    {
        foreach (var (e, _) in World.Query<Wall>().ToList()) World.Destroy(e);
        foreach (var (e, _) in World.Query<Coin>().ToList()) World.Destroy(e);
        level = Level.Generate(Random.Shared.Next(), screen);
        var brick = Color.Hex("#c08552");
        foreach (var (at, wall) in level.Walls())
        {
            var glyph = trees ? wall : Level.WallGlyph;
            var color = glyph switch
            {
                Level.Tree => Color.Hex("#8fd16a"),
                Level.Grove => Color.Hex("#4caf50"),
                Level.Forest => Color.Hex("#2e7d32"),
                _ => brick,
            };
            World.Create(new Transform(at + new Vector2(2, 0)), new Label(glyph, color, Level.Cell - 4), new Wall());
        }
        for (var i = 0; i < level.Palaces.Count; i++)
            World.Create(new Transform(level.Palaces[i] + new Vector2(2, 0)), new Label(Level.PalaceGlyph, Color.Gold, Level.Cell - 4), new Wall(), new Palace(i));
        foreach (var (e, player, t) in World.Query<Player, Transform>().ToList())
            World.Set(e, t with { Position = level.SpawnNear(new(100 + player.Index * 130, screen.Y / 2)) });
        for (var i = 0; i < 6; i++) SpawnCoin();
        timeLeft = roundLength;
    }

    /// <summary>
    /// Palace n takes the colour of player n % playerCount, so every player gets a palace before
    /// anyone gets a second. Runs every frame because players can join mid-round.
    /// </summary>
    void ColorPalaces(World w, Frame f)
    {
        var players = w.Query<Player>().Select(p => p.A.Index).Order().ToList();
        if (players.Count == 0) return;
        foreach (var (e, palace, label) in w.Query<Palace, Label>().ToList())
            w.Set(e, label with { Color = PlayerColors[players[palace.Number % players.Count]] });
    }

    /// <summary>Player 1 is always in (keyboard or pad 1); others join when their controller is connected.</summary>
    void JoinPlayers(World w, Frame f)
    {
        var joined = w.Query<Player>().Select(p => p.A.Index).ToHashSet();
        for (var i = 0; i < InputState.MaxPads; i++)
        {
            if (joined.Contains(i) || (i > 0 && !f.Input.Pads[i].Connected)) continue;
            var start = level.SpawnNear(new(100 + i * 130, f.Engine.ScreenSize.Y / 2));
            w.Create(
                new Player(i),
                new Transform(start, Scale: Scale),
                new Box(new(16, 2), PlayerColors[i], Layer: -1), // a coloured "hat" so players can tell who is who
                new Sprite(hero),
                new Animator("idle"));
        }
    }

    void MovePlayers(World w, Frame f)
    {
        foreach (var (e, player, t) in w.Query<Player, Transform>())
        {
            // Move along x then y separately, so pushing into a wall slides along it instead of sticking.
            var dir = f.Engine.Actions.Direction(player.Index, "left", "right", "up", "down");
            var step = dir * Speed * f.Dt;
            var pos = t.Position;
            if (!level.Blocked(new RectF(pos with { X = pos.X + step.X } + HitInset, HitSize))) pos.X += step.X;
            if (!level.Blocked(new RectF(pos with { Y = pos.Y + step.Y } + HitInset, HitSize))) pos.Y += step.Y;
            w.Set(e, t with { Position = pos });
            w.Set(e, w.Get<Animator>(e).Play(dir.Length() > 0.1f ? "walk" : "idle"));
            if (dir.X != 0) w.Set(e, w.Get<Sprite>(e) with { FlipX = dir.X < 0 });
        }
    }

    void CollectCoins(World w, Frame f)
    {
        foreach (var (pe, _, pt) in w.Query<Player, Transform>())
        {
            var reach = new RectF(pt.Position + HitInset, HitSize);
            foreach (var (ce, _, ct) in w.Query<Coin, Transform>())
            {
                if (!reach.Overlaps(new RectF(ct.Position, w.Get<Box>(ce).Size))) continue;
                w.Destroy(ce);
                SpawnCoin();
                timeLeft += coinBonus / w.Query<Player>().Count();
                f.Engine.Audio.Play(pickup);
                w.Set(pe, w.Get<Player>(pe) with { Score = w.Get<Player>(pe).Score + 1 });
            }
        }
    }

    void RoundTimer(World w, Frame f)
    {
        timeLeft -= f.Dt;
        var players = w.Query<Player>().Select(p => p.A).OrderBy(p => p.Index).ToList();
        foreach (var (e, _, label) in w.Query<Hud, Label>())
            w.Set(e, label with { Value = $"Time {Math.Ceiling(timeLeft)}   " + string.Join("   ", players.Select(p => $"{DemoGame.PlayerName(f.Engine, p.Index)}: {p.Score}")) });

        if (f.Engine.Actions.PressedByAnyone("back")) f.Engine.Scenes.Switch("title");
        if (timeLeft > (coinBonus + 1) * roundLength) NewLevel(f.Engine.ScreenSize); // so good the clock ran away: new level, clock reset
        if (timeLeft > 0) return;

        var best = players.MaxBy(p => p.Score)!;
        var saved = f.Engine.Saves.Load<HighScore>("highscore");
        var record = best.Score > (saved?.Score ?? 0);
        if (record)
            f.Engine.Saves.Save("highscore", new HighScore(DemoGame.PlayerName(f.Engine, best.Index), best.Score));

        // Scenes are made by name, so register a summary that carries this round's results.
        f.Engine.Log.Info("Round over: " + string.Join(", ", players.Select(p => $"{DemoGame.PlayerName(f.Engine, p.Index)} {p.Score}")));
        var results = players.Select(p => new RoundResult(p.Index, DemoGame.PlayerName(f.Engine, p.Index), p.Score)).ToList();
        f.Engine.Scenes.Register("summary", () => new SummaryScene(results, record));
        f.Engine.Scenes.Switch("summary");
    }

    void SpawnCoin() => World.Create(new Coin(), new Transform(level.CoinSpot(Random.Shared) - new Vector2(10)), new Box(new(20, 20), Color.Gold));
}
