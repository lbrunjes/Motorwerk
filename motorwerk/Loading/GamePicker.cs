using System.Numerics;

namespace Motorwerk;

/// <summary>
/// Discover mode: the engine's own "game" listing every game found on disk with its version,
/// author and description. The highlighted game follows the focus; press Play, or A / Enter on the highlighted
/// game (a click picks it, a second click plays it), to start it in the same window.
/// </summary>
sealed class GamePicker(List<GameInfo> games, IReadOnlyList<string> folders, string? error = null) : IGame
{
    const int MaxShown = 5, IconSize = 88;

    public string Name => "Motorwerk";

    public void Init(Engine engine)
    {
        engine.Scenes.Register("pick", () => new PickScene(games, folders, error));
        engine.Scenes.Switch("pick");
    }

    sealed class PickScene(List<GameInfo> games, IReadOnlyList<string> folders, string? error) : Scene
    {
        static readonly Color Good = Color.Hex("#6ac46a"), Caution = Color.Hex("#ff9f40"), Bad = Color.Hex("#ff5555");
        const float ListTop = 120, RowH = 96;

        /// <summary>One game's row: its button and the things drawn with it, which move with it when the list scrolls.</summary>
        sealed record Row(Entity Button, string Text, Vector2 Size, Entity? Icon, Entity About, Entity Sandbox, Entity Signature, float SignatureX);

        readonly List<Row> rows = [];
        int selected, scroll;
        float left;
        bool confirming; // Play was pressed once on a game that isn't sandboxed
        Entity notice, play, moreAbove, moreBelow;
        Task<Release?>? update;
        string message = "";

        public override void Enter(Engine engine)
        {
            Background = Color.Hex("#14213d");
            var screen = engine.ScreenSize;
            World.Create(new Transform(new(40, 30)), new Label("Choose a game", Color.Gold, 40));
            World.Create(new Transform(new(40, 84)), new Label("Looking in: " + string.Join("  ", folders), Color.Gray, 14));

            message = games.Count == 0 ? "No games found. Put a game's .dll (with its assets folder) in one of the folders above."
                : games.Count > MaxShown ? $"{games.Count} games: scroll for more."
                : "";
            notice = World.Create(new Transform(new(40, 610)),
                error is null ? new Label(message, Color.Gray, 16) : new Label(error.Split('\n')[0], Bad, 16));
            moreAbove = World.Create(new Transform(new(screen.X - 120, 96)), new Label("", Color.Gray, 16));
            moreBelow = World.Create(new Transform(new(screen.X - 120, 610)), new Label("", Color.Gray, 16));
            World.Create(new Transform(new(40, screen.Y - 76)), new Button("Quit", new(200, 52), e => e.Quit()));
            play = World.Create(new Transform(new(screen.X - 240, screen.Y - 76)), new Button("Play", new(200, 52)));
            World.Set(play, World.Get<Button>(play) with { OnClick = Play });

            // Games with an assets/icon.png show it to the left of their row; the rows make room if any do.
            left = games.Any(g => g.Icon is not null) ? 40 + IconSize + 12 : 40;
            foreach (var (game, i) in games.Select((g, i) => (g, i)))
            {
                Entity? icon = null;
                if (game.Icon is { } png)
                {
                    var texture = engine.Renderer.LoadTexture(png, $"{game.Title} icon");
                    var scale = (float)IconSize / Math.Max(1, Math.Max(texture.Width, texture.Height));
                    icon = World.Create(new Transform(new(40, 0), Scale: scale), new Sprite(SpriteSheet.Grid(texture, texture.Width, texture.Height)));
                }
                var by = game.Author.Length > 0 ? $"   by {game.Author}" : "";
                var dll = game.DllVersion.Length > 0 ? $" (dll {game.DllVersion})" : "";
                var text = $"{game.Title}   v{game.Version}{dll}{by}";
                var size = new Vector2(screen.X - 40 - left, 44);
                var button = World.Create(new Transform(new(left, 0)), new Button(text, size, e =>
                {
                    if (selected == i)
                    {
                        Play(e);
                    }
                    else
                    {
                        Select(i);
                    }
                }));
                var about = World.Create(new Transform(new(left + 8, 0)),
                    new Label(game.Description.Length > 0 ? game.Description : Path.GetFileName(game.Path), Color.Gray, 16));

                var (sandbox, sandboxColor) = game.Sandboxed ? ("Sandboxed", Good)
                    : ($"Not sandboxed, uses {string.Join(", ", game.SandboxProblems.Take(2))}"
                        + (game.SandboxProblems.Count > 2 ? $" and {game.SandboxProblems.Count - 2} more" : ""), Caution);
                var (signature, signatureColor) = game.Signature switch
                {
                    { Status: SignatureStatus.Trusted } s => ($"Signed by {s.Signer}", Good),
                    { Status: SignatureStatus.Untrusted } s => ($"Signed by {s.Signer}, not trusted: {s.Detail}", Caution),
                    { Status: SignatureStatus.Invalid } s => ($"Bad signature: {s.Detail}", Bad),
                    _ => ("Unsigned", Color.Gray),
                };
                if (signature.Length > 70)
                {
                    signature = signature[..67] + "...";
                }
                var signatureX = screen.X - 40 - engine.Renderer.MeasureText(signature, 16).X;
                rows.Add(new Row(button, text, size, icon, about,
                    World.Create(new Transform(new(left + 8, 0)), new Label(sandbox, sandboxColor, 16)),
                    World.Create(new Transform(new(signatureX, 0)), new Label(signature, signatureColor, 16)), signatureX));
            }

            if (rows.Count > 0)
            {
                World.Res<UiState>().Focused = rows[0].Button;
                var hint = "{ui_confirm} plays the highlighted game";
                World.Create(new Transform(new((screen.X - Icons.MeasureText(engine, hint, 18).X) / 2, screen.Y - 62)), new Label(hint, Color.Gray, 18));
            }
            Layout(World);

            // A newer Motorwerk on GitHub shows a notice in the top right corner, with a button that opens its page.
            if (engine.Config.CheckForUpdates)
            {
                update = UpdateCheck.Newer(engine.Config.UpdateRepo);
                Updates.Add((w, f) =>
                {
                    if (update is not { IsCompleted: true } done)
                    {
                        return;
                    }
                    update = null;
                    if (done.Result is { } release)
                    {
                        ShowUpdate(f.Engine, release);
                    }
                });
            }

            // Moving the focus (D-pad, stick, arrows or mouse wheel) onto a game highlights it, so A then starts that
            // game; the list scrolls to keep it in view.
            Updates.Add((w, f) =>
            {
                if (f.Input.MouseWheel != 0 && rows.Count > 0)
                {
                    w.Res<UiState>().Focused = rows[Math.Clamp(selected - Math.Sign(f.Input.MouseWheel), 0, rows.Count - 1)].Button;
                }
                var focused = rows.FindIndex(r => r.Button == w.Res<UiState>().Focused);
                if (focused >= 0 && focused != selected)
                {
                    Select(focused);
                }
            });
        }

        /// <summary>
        /// Scrolls so the selected game shows, and places the rows. A row out of view shrinks to an empty 1x1 button
        /// just off the left edge, above or below the list, so up/down still reaches it in order (and then it
        /// scrolls into view), and its icon and labels move off screen.
        /// </summary>
        void Layout(World w)
        {
            scroll = Math.Clamp(scroll, selected - MaxShown + 1, selected);
            scroll = Math.Clamp(scroll, 0, Math.Max(0, rows.Count - MaxShown));
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var visible = i >= scroll && i < scroll + MaxShown;
                var y = ListTop + (i - scroll) * RowH;
                var parked = i < scroll ? ListTop - 10 + i * 0.01f : ListTop + MaxShown * RowH + i * 0.01f;
                var away = visible ? 0 : -10000;
                var text = i == selected ? "▶ " + row.Text : row.Text;
                w.Set(row.Button, w.Get<Transform>(row.Button) with { Position = visible ? new(left, y) : new(-10, parked) });
                w.Set(row.Button, w.Get<Button>(row.Button) with
                {
                    Text = visible ? text : "",
                    Size = visible ? row.Size : new(1, 1),
                });
                if (row.Icon is { } icon)
                {
                    w.Set(icon, w.Get<Transform>(icon) with { Position = new(40 + away, y) });
                }
                w.Set(row.About, w.Get<Transform>(row.About) with { Position = new(left + 8 + away, y + 50) });
                w.Set(row.Sandbox, w.Get<Transform>(row.Sandbox) with { Position = new(left + 8 + away, y + 72) });
                w.Set(row.Signature, w.Get<Transform>(row.Signature) with { Position = new(row.SignatureX + away, y + 72) });
            }
            w.Set(moreAbove, w.Get<Label>(moreAbove) with { Value = scroll > 0 ? $"▲ {scroll} more" : "" });
            var below = rows.Count - scroll - MaxShown;
            w.Set(moreBelow, w.Get<Label>(moreBelow) with { Value = below > 0 ? $"▼ {below} more" : "" });
        }

        /// <summary>The "new version" notice: what's out, the link to it, and a button that opens the link.</summary>
        void ShowUpdate(Engine engine, Release release)
        {
            var screen = engine.ScreenSize;
            var text = $"Motorwerk {release.Tag} is out (you have {Log.EngineVersion})";
            var link = release.Url;
            var right = screen.X - 40;
            var linkX = right - engine.Renderer.MeasureText(link, 14).X;
            World.Create(new Transform(new(right - engine.Renderer.MeasureText(text, 18).X, 20)), new Label(text, Good, 18));
            World.Create(new Transform(new(linkX, 52)), new Label(link, Color.Gray, 14));
            if (engine.OpenUrl is { } open)
            {
                World.Create(new Transform(new(linkX - 12 - 150, 44)), new Button("Download", new(150, 32), _ => open(link)));
            }
        }

        /// <summary>Sandboxed games start straight away; others need a second press, after a warning.</summary>
        void Play(Engine engine)
        {
            if (selected >= games.Count)
            {
                return;
            }
            var game = games[selected];
            if (game.Sandboxed || confirming)
            {
                engine.Launch(game.Path);
                return;
            }
            confirming = true;
            World.Set(notice, new Label($"{game.Title} isn't sandboxed: it can use your files, the network or other programs. "
                + "Only run it if you trust where it came from.", Caution, 16));
            World.Set(play, World.Get<Button>(play) with { Text = "Run anyway" });
        }

        void Select(int index)
        {
            selected = index;
            Layout(World);
            if (!confirming)
            {
                return;
            }
            confirming = false;
            World.Set(notice, new Label(message, Color.Gray, 16));
            World.Set(play, World.Get<Button>(play) with { Text = "Play" });
        }
    }
}
