using System.Numerics;
using Motorwerk;

namespace MotorwerkChess;

sealed class PlayScene : Scene
{
    private const float BoardOriginX = 80f;
    private const float BoardOriginY = 40f;
    private const float TileSize = 80f;
    // The sets are black and white, so red stands out on all of them for "you can take this piece".
    private static readonly Color CaptureHighlight = Color.Hex("#d84a4a");
    private static readonly Color CaptureCursorHighlight = Color.Hex("#ff8a80");

    private ChessBoard _board = ChessBoard.CreateStandard();
    private Square _cursor = new(4, 6);
    private Square? _selected;
    private IReadOnlyList<Move> _selectedMoves = [];

    private int _setIndex;
    private bool _vsAi = true;
    private int _aiDepth = 2;
    private float _aiThinkTimer;
    private string _statusMessage = "White to move";
    private bool _gameOver;

    private readonly List<Entity> _boardEntities = [];
    private Entity _turnLabel;
    private Entity _statusLabel;
    private Entity _setLabel;
    private Entity _modeLabel;
    private Engine _engine = null!;

    public override void Enter(Engine engine)
    {
        _engine = engine;
        Background = Color.Hex("#121212");

        _setIndex = engine.Settings.Get("setIndex", 0);
        _vsAi = engine.Settings.Get("vsAi", true);
        _aiDepth = engine.Settings.Get("aiDepth", 2);

        _board = ChessBoard.CreateStandard();
        _cursor = new Square(4, 6);
        _selected = null;
        _selectedMoves = [];
        _gameOver = false;
        _aiThinkTimer = 0f;

        const float panelX = 780f;

        World.Create(
            new Transform(new(panelX, 44)),
            new Label("MOTORWERK CHESS", Color.White, 36));

        _turnLabel = World.Create(
            new Transform(new(panelX, 108)),
            new Label("Turn: White", Color.White, 28));

        _statusLabel = World.Create(
            new Transform(new(panelX, 150)),
            new Label("Select a White piece", Color.Hex("#cccccc"), 22));

        _setLabel = World.Create(
            new Transform(new(panelX, 205)),
            new Label("", Color.Hex("#e0e0e0"), 22));

        _modeLabel = World.Create(
            new Transform(new(panelX, 240)),
            new Label("", Color.Hex("#a3a3a3"), 20));

        World.Create(
            new Transform(new(panelX, 300)),
            new Button("Switch Chess Set (Tab)", new(380, 46), e =>
            {
                _setIndex = (_setIndex + 1) % ChessSetCatalog.All.Count;
                e.Settings.Set("setIndex", _setIndex);
                e.Settings.Save();
                RebuildBoardVisuals();
            }));

        World.Create(
            new Transform(new(panelX, 360)),
            new Button("Toggle 1P AI / 2P (M)", new(380, 46), e =>
            {
                _vsAi = !_vsAi;
                e.Settings.Set("vsAi", _vsAi);
                e.Settings.Save();
                UpdateHud();
            }));

        World.Create(
            new Transform(new(panelX, 420)),
            new Button("New Match (R)", new(380, 46), _ => ResetMatch()));

        World.Create(
            new Transform(new(panelX, 480)),
            new Button("Back to Set Select (Esc)", new(380, 46), e => e.Scenes.Switch("title")));

        World.Create(
            new Transform(new(panelX, 555)),
            new Label("{Pad.DPad} / Arrows: Move   {select} / Click: Select", Color.Hex("#888888"), 18));

        World.Create(
            new Transform(new(panelX, 585)),
            new Label("{Pad.East} / Esc / Right-Click: Cancel or Menu", Color.Hex("#888888"), 18));

        UpdateMatchState();
        RebuildBoardVisuals();

        Updates.Add(HandleInput);
        Updates.Add(UpdateAi);
        Updates.Add(ClearKeyboardFocus);
    }

    private void ResetMatch()
    {
        _board = ChessBoard.CreateStandard();
        _cursor = new Square(4, 6);
        _selected = null;
        _selectedMoves = [];
        _gameOver = false;
        _aiThinkTimer = 0f;
        UpdateMatchState();
        RebuildBoardVisuals();
    }

    private void HandleInput(World _, Frame frame)
    {
        var actions = frame.Engine.Actions;

        if (actions.PressedByAnyone("cycle_set"))
        {
            _setIndex = (_setIndex + 1) % ChessSetCatalog.All.Count;
            frame.Engine.Settings.Set("setIndex", _setIndex);
            frame.Engine.Settings.Save();
            RebuildBoardVisuals();
        }

        if (actions.PressedByAnyone("toggle_ai"))
        {
            _vsAi = !_vsAi;
            frame.Engine.Settings.Set("vsAi", _vsAi);
            frame.Engine.Settings.Save();
            UpdateHud();
        }

        if (actions.PressedByAnyone("reset"))
        {
            ResetMatch();
            return;
        }

        if (actions.PressedByAnyone("back"))
        {
            if (_selected is not null)
            {
                _selected = null;
                _selectedMoves = [];
                RebuildBoardVisuals();
            }
            else
            {
                frame.Engine.Scenes.Switch("title");
            }

            return;
        }

        if (_gameOver)
        {
            return;
        }

        if (_vsAi && _board.Turn == PieceColor.Black)
        {
            return;
        }

        var movedCursor = false;
        if (actions.PressedByAnyone("left") && _cursor.File > 0)
        {
            _cursor = _cursor with { File = _cursor.File - 1 };
            movedCursor = true;
        }
        if (actions.PressedByAnyone("right") && _cursor.File < 7)
        {
            _cursor = _cursor with { File = _cursor.File + 1 };
            movedCursor = true;
        }
        if (actions.PressedByAnyone("up") && _cursor.Rank > 0)
        {
            _cursor = _cursor with { Rank = _cursor.Rank - 1 };
            movedCursor = true;
        }
        if (actions.PressedByAnyone("down") && _cursor.Rank < 7)
        {
            _cursor = _cursor with { Rank = _cursor.Rank + 1 };
            movedCursor = true;
        }

        var input = frame.Engine.Input;
        var mousePos = input.MousePosition;
        var overBoard = mousePos.X >= BoardOriginX && mousePos.X < BoardOriginX + TileSize * 8
            && mousePos.Y >= BoardOriginY && mousePos.Y < BoardOriginY + TileSize * 8;
        if (overBoard)
        {
            var hoverFile = (int)((mousePos.X - BoardOriginX) / TileSize);
            var hoverRank = (int)((mousePos.Y - BoardOriginY) / TileSize);
            var hovered = new Square(hoverFile, hoverRank);
            var mouseMoved = mousePos != input.PreviousMousePosition;
            if (hovered != _cursor && (mouseMoved || input.MousePressed(MouseButton.Left)))
            {
                _cursor = hovered;
                movedCursor = true;
            }
        }

        if (movedCursor)
        {
            RebuildBoardVisuals();
        }

        if (actions.PressedByAnyone("select") || overBoard && input.MousePressed(MouseButton.Left))
        {
            HandleSquareActivation(_cursor);
        }
    }

    // The engine also maps arrows, Tab and Return/Pad.South to UI focus and confirm. Clearing focus
    // keeps them for the board, so the side buttons answer only to the mouse (each has a hotkey too).
    private static void ClearKeyboardFocus(World world, Frame _)
    {
        world.Res<UiState>().Focused = null;
    }

    private void HandleSquareActivation(Square target)
    {
        if (_selected is not null)
        {
            foreach (var move in _selectedMoves)
            {
                if (move.To == target)
                {
                    ExecuteMove(move);
                    return;
                }
            }
        }

        if (_board[target] is { } piece && piece.Color == _board.Turn)
        {
            _selected = target;
            _selectedMoves = _board.GetLegalMovesFrom(target);
            RebuildBoardVisuals();
        }
        else if (_selected is not null)
        {
            _selected = null;
            _selectedMoves = [];
            RebuildBoardVisuals();
        }
    }

    private void ExecuteMove(Move move)
    {
        _board = _board.ApplyMoveUnchecked(move);
        _selected = null;
        _selectedMoves = [];
        UpdateMatchState();

        if (!_gameOver && _vsAi && _board.Turn == PieceColor.Black)
        {
            _aiThinkTimer = 0.25f;
        }

        RebuildBoardVisuals();
    }

    private void UpdateAi(World _, Frame frame)
    {
        if (_gameOver || !_vsAi || _board.Turn != PieceColor.Black)
        {
            return;
        }

        _aiThinkTimer -= frame.Dt;
        if (_aiThinkTimer > 0f)
        {
            return;
        }

        var aiMove = ChessAi.ChooseBestMove(_board, _aiDepth);
        if (aiMove is { } chosen)
        {
            ExecuteMove(chosen);
        }
    }

    private void UpdateMatchState()
    {
        var legalMoves = _board.GetLegalMoves();
        var inCheck = _board.IsKingInCheck(_board.Turn);

        if (legalMoves.Count == 0)
        {
            _gameOver = true;
            if (inCheck)
            {
                var winner = _board.Turn == PieceColor.White ? "Black" : "White";
                _statusMessage = $"Checkmate! {winner} wins!";
            }
            else
            {
                _statusMessage = "Stalemate! Draw game.";
            }
        }
        else if (inCheck)
        {
            _statusMessage = $"{_board.Turn} is in Check!";
        }
        else if (_vsAi && _board.Turn == PieceColor.Black)
        {
            _statusMessage = "AI (Black) is thinking...";
        }
        else
        {
            _statusMessage = $"{_board.Turn} to move";
        }

        UpdateHud();
    }

    private void UpdateHud()
    {
        var theme = ChessSetCatalog.Get(_setIndex);
        World.Set(_turnLabel, new Label($"Turn: {_board.Turn}", Color.White, 28));
        World.Set(_statusLabel, new Label(_statusMessage, Color.Hex("#d4d4d4"), 22));
        World.Set(_setLabel, new Label($"Set: {theme.Name}", Color.Hex("#e0e0e0"), 22));
        World.Set(_modeLabel, new Label(_vsAi ? "Mode: 1P vs AI (Black)" : "Mode: 2 Players (Local)", Color.Hex("#a3a3a3"), 20));
    }

    private void RebuildBoardVisuals()
    {
        UpdateHud();

        foreach (var entity in _boardEntities)
        {
            World.Destroy(entity);
        }
        _boardEntities.Clear();

        var theme = ChessSetCatalog.Get(_setIndex);
        var inCheck = _board.IsKingInCheck(_board.Turn);

        // Outer frame
        _boardEntities.Add(World.Create(
            new Transform(new(BoardOriginX - 12, BoardOriginY - 12)),
            new Box(new(TileSize * 8 + 24, TileSize * 8 + 24), theme.BoardFrame, Layer: 0)));

        for (var rank = 0; rank < 8; rank++)
        {
            for (var file = 0; file < 8; file++)
            {
                var sq = new Square(file, rank);
                var x = BoardOriginX + file * TileSize;
                var y = BoardOriginY + rank * TileSize;

                var isLight = (file + rank) % 2 == 0;
                var sqColor = isLight ? theme.LightSquare : theme.DarkSquare;

                // A capture is marked by colouring the whole square: the piece's badge covers the middle, where the
                // dot for a plain move would go, and leaves a red frame showing round it.
                var target = _selectedMoves.FirstOrDefault(m => m.To == sq);
                var isLegalDest = _selectedMoves.Any(m => m.To == sq);
                var isCapture = isLegalDest && (_board[sq] is not null || target.IsEnPassant);

                if (_selected == sq)
                {
                    sqColor = theme.SelectedHighlight;
                }
                else if (isCapture)
                {
                    sqColor = _cursor == sq ? CaptureCursorHighlight : CaptureHighlight;
                }
                else if (_cursor == sq)
                {
                    sqColor = theme.CursorHighlight;
                }

                _boardEntities.Add(World.Create(
                    new Transform(new(x, y)),
                    new Box(new(TileSize, TileSize), sqColor, Layer: 1)));

                if (isLegalDest && !isCapture)
                {
                    _boardEntities.Add(World.Create(
                        new Transform(new(x + TileSize * 0.35f, y + TileSize * 0.35f)),
                        new Box(new(TileSize * 0.3f, TileSize * 0.3f), theme.LegalMoveDot, Layer: 3)));
                }

                // Piece rendering
                if (_board[sq] is { } piece)
                {
                    var isCheckedKing = inCheck && piece.Type == PieceType.King && piece.Color == _board.Turn;
                    var badgeFill = isCheckedKing
                        ? theme.CheckHighlight
                        : (piece.Color == PieceColor.White ? theme.WhiteFill : theme.BlackFill);
                    var badgeInk = piece.Color == PieceColor.White ? theme.WhiteInk : theme.BlackInk;

                    var pad = theme.Style == ChessSetStyle.NoirMinimalist ? 12f : 9f;
                    _boardEntities.Add(World.Create(
                        new Transform(new(x + pad, y + pad)),
                        new Box(new(TileSize - pad * 2, TileSize - pad * 2), badgeFill, Layer: 2)));

                    var fontSize = theme.Style switch
                    {
                        ChessSetStyle.PixelEightBit => 22,
                        ChessSetStyle.NoirMinimalist => 30,
                        _ => 48
                    };
                    _boardEntities.Add(ChessSetCatalog.CreatePieceLabel(World, _engine, theme, piece, new(x, y), TileSize, fontSize, badgeInk));
                }
            }
        }
    }
}
