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

        int selected;
        bool confirming; // Play was pressed once on a game that isn't sandboxed

        public override void Enter(Engine engine)
        {
            Background = Color.Hex("#14213d");
            var screen = engine.ScreenSize;
            World.Create(new Transform(new(40, 30)), new Label("Choose a game", Color.Gold, 40));
            World.Create(new Transform(new(40, 84)), new Label("Looking in: " + string.Join("  ", folders), Color.Gray, 14));

            var message = games.Count == 0 ? "No games found. Put a game's .dll (with its assets folder) in one of the folders above."
                : games.Count > MaxShown ? $"Showing {MaxShown} of {games.Count} games."
                : "";
            var notice = World.Create(new Transform(new(40, 610)),
                error is null ? new Label(message, Color.Gray, 16) : new Label(error.Split('\n')[0], Bad, 16));
            World.Create(new Transform(new(40, screen.Y - 76)), new Button("Quit", new(200, 52), e => e.Quit()));
            var play = World.Create(new Transform(new(screen.X - 240, screen.Y - 76)), new Button("Play", new(200, 52)));
            World.Set(play, World.Get<Button>(play) with { OnClick = e => Play(e, notice, play) });

            // Games with an assets/icon.png show it to the left of their row; the rows make room if any do.
            var shown = games.Take(MaxShown).ToList();
            var left = shown.Any(g => g.Icon is not null) ? 40 + IconSize + 12 : 40;
            var buttons = new List<Entity>();
            foreach (var (game, i) in shown.Select((g, i) => (g, i)))
            {
                var y = 120 + i * 96;
                if (game.Icon is { } icon)
                {
                    var texture = engine.Renderer.LoadTexture(icon, $"{game.Title} icon");
                    var scale = (float)IconSize / Math.Max(1, Math.Max(texture.Width, texture.Height));
                    World.Create(new Transform(new(40, y), Scale: scale), new Sprite(SpriteSheet.Grid(texture, texture.Width, texture.Height)));
                }
                var by = game.Author.Length > 0 ? $"   by {game.Author}" : "";
                var dll = game.DllVersion.Length > 0 ? $" (dll {game.DllVersion})" : "";
                buttons.Add(World.Create(
                    new Transform(new(left, y)),
                    new Button($"{game.Title}   v{game.Version}{dll}{by}", new(screen.X - 40 - left, 44), e =>
                    {
                        if (selected == i)
                        {
                            Play(e, notice, play);
                        }
                        else
                        {
                            Select(buttons, i, notice, play, message);
                        }
                    })));
                var about = game.Description.Length > 0 ? game.Description : Path.GetFileName(game.Path);
                World.Create(new Transform(new(left + 8, y + 50)), new Label(about, Color.Gray, 16));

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
                if (signature.Length > 70) signature = signature[..67] + "...";
                World.Create(new Transform(new(left + 8, y + 72)), new Label(sandbox, sandboxColor, 16));
                var signatureX = screen.X - 40 - engine.Renderer.MeasureText(signature, 16).X;
                World.Create(new Transform(new(signatureX, y + 72)), new Label(signature, signatureColor, 16));
            }

            if (buttons.Count > 0)
            {
                Select(buttons, 0, notice, play, message);
                World.Res<UiState>().Focused = buttons[0];
                var hint = "{ui_confirm} plays the highlighted game";
                World.Create(new Transform(new((screen.X - Icons.MeasureText(engine, hint, 18).X) / 2, screen.Y - 62)), new Label(hint, Color.Gray, 18));
            }

            // Moving the focus (D-pad, stick or arrows) onto a game highlights it, so A then starts that game.
            Updates.Add((w, _) =>
            {
                var focused = buttons.FindIndex(b => b == w.Res<UiState>().Focused);
                if (focused >= 0 && focused != selected)
                {
                    Select(buttons, focused, notice, play, message);
                }
            });
        }

        /// <summary>Sandboxed games start straight away; others need a second press, after a warning.</summary>
        void Play(Engine engine, Entity notice, Entity play)
        {
            if (selected >= games.Count) return;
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

        void Select(List<Entity> buttons, int index, Entity notice, Entity play, string message)
        {
            selected = index;
            for (var i = 0; i < buttons.Count; i++)
            {
                var text = World.Get<Button>(buttons[i]).Text.TrimStart('▶', ' ');
                World.Set(buttons[i], World.Get<Button>(buttons[i]) with { Text = i == index ? "▶ " + text : text });
            }
            if (!confirming) return;
            confirming = false;
            World.Set(notice, new Label(message, Color.Gray, 16));
            World.Set(play, World.Get<Button>(play) with { Text = "Play" });
        }
    }
}
