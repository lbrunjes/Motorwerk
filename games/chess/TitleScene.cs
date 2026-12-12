using System.Numerics;
using Motorwerk;

namespace MotorwerkChess;

sealed class TitleScene : Scene
{
    private int _selectedSetIndex;
    private bool _vsAi = true;

    private Entity _setTitleLabel;
    private Entity _setTaglineLabel;
    private Entity _modeButton;
    private Engine _engine = null!;
    private readonly List<Entity> _previewEntities = [];

    public override void Enter(Engine engine)
    {
        _engine = engine;
        Background = Color.Hex("#141414");
        _selectedSetIndex = engine.Settings.Get("setIndex", 0);
        _vsAi = engine.Settings.Get("vsAi", true);

        World.Create(
            new Transform(new(380, 48)),
            new Label("MOTORWERK CHESS", Color.White, 52));

        World.Create(
            new Transform(new(385, 112)),
            new Label("Choose one of 4 black & white chess sets", Color.Hex("#bdbdbd"), 24));

        _setTitleLabel = World.Create(
            new Transform(new(440, 175)),
            new Label("", Color.White, 32));

        _setTaglineLabel = World.Create(
            new Transform(new(360, 218)),
            new Label("", Color.Hex("#a3a3a3"), 20));

        var prevBtn = World.Create(
            new Transform(new(250, 290)),
            new Button("< Prev Set", new(180, 52), e => ChangeSet(e, -1)));

        var nextBtn = World.Create(
            new Transform(new(850, 290)),
            new Button("Next Set >", new(180, 52), e => ChangeSet(e, 1)));

        _modeButton = World.Create(
            new Transform(new(460, 465)),
            new Button(ModeText(), new(360, 50), ToggleMode));

        var playBtn = World.Create(
            new Transform(new(460, 530)),
            new Button("Start Match", new(360, 54), e =>
            {
                e.Settings.Set("setIndex", _selectedSetIndex);
                e.Settings.Set("vsAi", _vsAi);
                e.Settings.Save();
                e.Scenes.Switch("play");
            }));

        World.Create(
            new Transform(new(460, 600)),
            new Button("Quit", new(360, 48), e => e.Quit()));

        World.Res<UiState>().Focused = playBtn;
        _ = prevBtn;
        _ = nextBtn;

        RefreshSetPreview();

        Updates.Add((_, f) =>
        {
            if (f.Engine.Actions.PressedByAnyone("cycle_set"))
            {
                ChangeSet(f.Engine, 1);
            }
        });
    }

    private string ModeText() => _vsAi ? "Mode: 1P vs AI (Black)" : "Mode: 2 Players (Local)";

    private void ToggleMode(Engine engine)
    {
        _vsAi = !_vsAi;
        engine.Settings.Set("vsAi", _vsAi);
        World.Set(_modeButton, new Button(ModeText(), new(360, 50), ToggleMode));
    }

    private void ChangeSet(Engine engine, int delta)
    {
        _selectedSetIndex = ((_selectedSetIndex + delta) % ChessSetCatalog.All.Count + ChessSetCatalog.All.Count) % ChessSetCatalog.All.Count;
        engine.Settings.Set("setIndex", _selectedSetIndex);
        RefreshSetPreview();
    }

    private void RefreshSetPreview()
    {
        foreach (var entity in _previewEntities)
        {
            World.Destroy(entity);
        }
        _previewEntities.Clear();

        var theme = ChessSetCatalog.Get(_selectedSetIndex);
        World.Set(_setTitleLabel, new Label(theme.Name, Color.White, 32));
        World.Set(_setTaglineLabel, new Label(theme.Tagline, Color.Hex("#a3a3a3"), 20));

        // Render a 6-piece black & white preview strip in the center
        Piece[] samplePieces =
        [
            new(PieceType.King, PieceColor.White),
            new(PieceType.Queen, PieceColor.White),
            new(PieceType.Knight, PieceColor.White),
            new(PieceType.King, PieceColor.Black),
            new(PieceType.Queen, PieceColor.Black),
            new(PieceType.Knight, PieceColor.Black)
        ];

        const float tileSize = 56f;
        const float startX = 472f;
        const float startY = 285f;

        _previewEntities.Add(World.Create(
            new Transform(new(startX - 8, startY - 8)),
            new Box(new(tileSize * 6 + 16, tileSize * 2 + 16), theme.BoardFrame, Layer: 0)));

        for (var i = 0; i < 6; i++)
        {
            var isLight = i % 2 == 0;
            var sqColor = isLight ? theme.LightSquare : theme.DarkSquare;
            var x = startX + i * tileSize;

            // Top row: squares + pieces
            _previewEntities.Add(World.Create(
                new Transform(new(x, startY)),
                new Box(new(tileSize, tileSize), sqColor, Layer: 1)));

            var p = samplePieces[i];
            var badgeFill = p.Color == PieceColor.White ? theme.WhiteFill : theme.BlackFill;
            var badgeInk = p.Color == PieceColor.White ? theme.WhiteInk : theme.BlackInk;

            _previewEntities.Add(World.Create(
                new Transform(new(x + 7, startY + 7)),
                new Box(new(tileSize - 14, tileSize - 14), badgeFill, Layer: 2)));

            var fontSize = theme.Style switch
            {
                ChessSetStyle.PixelEightBit => 16,
                ChessSetStyle.NoirMinimalist => 22,
                _ => 34
            };
            _previewEntities.Add(ChessSetCatalog.CreatePieceLabel(World, _engine, theme, p, new(x, startY), tileSize, fontSize, badgeInk));

            // Bottom row: alternating board squares to show board contrast
            var bottomSqColor = !isLight ? theme.LightSquare : theme.DarkSquare;
            _previewEntities.Add(World.Create(
                new Transform(new(x, startY + tileSize)),
                new Box(new(tileSize, tileSize), bottomSqColor, Layer: 1)));
        }
    }
}
