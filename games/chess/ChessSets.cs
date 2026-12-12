using System.Numerics;
using Motorwerk;

namespace MotorwerkChess;

public enum ChessSetStyle
{
    ClassicStaunton = 0,
    NoirMinimalist = 1,
    PixelEightBit = 2,
    RoyalHeraldic = 3
}

public sealed record ChessSetTheme(
    ChessSetStyle Style,
    string Name,
    string Tagline,
    Color BoardFrame,
    Color LightSquare,
    Color DarkSquare,
    Color WhiteFill,
    Color WhiteInk,
    Color BlackFill,
    Color BlackInk,
    Color CursorHighlight,
    Color SelectedHighlight,
    Color LegalMoveDot,
    Color CheckHighlight);

public static class ChessSetCatalog
{
    public static readonly IReadOnlyList<ChessSetTheme> All =
    [
        new ChessSetTheme(
            Style: ChessSetStyle.ClassicStaunton,
            Name: "1. Classic Staunton",
            Tagline: "Traditional tournament glyphs in crisp ivory & obsidian",
            BoardFrame: Color.Hex("#2b2b2b"),
            LightSquare: Color.Hex("#f2f2f2"),
            DarkSquare: Color.Hex("#595959"),
            WhiteFill: Color.Hex("#ffffff"),
            WhiteInk: Color.Hex("#111111"),
            BlackFill: Color.Hex("#181818"),
            BlackInk: Color.Hex("#f5f5f5"),
            CursorHighlight: Color.Hex("#9e9e9e"),
            SelectedHighlight: Color.Hex("#bdbdbd"),
            LegalMoveDot: Color.Hex("#222222"),
            CheckHighlight: Color.Hex("#444444")),

        new ChessSetTheme(
            Style: ChessSetStyle.NoirMinimalist,
            Name: "2. Noir Minimalist",
            Tagline: "Architectural monochrome blocks & stark geometric contrast",
            BoardFrame: Color.Hex("#0d0d0d"),
            LightSquare: Color.Hex("#ffffff"),
            DarkSquare: Color.Hex("#262626"),
            WhiteFill: Color.Hex("#fafafa"),
            WhiteInk: Color.Hex("#0a0a0a"),
            BlackFill: Color.Hex("#0a0a0a"),
            BlackInk: Color.Hex("#ffffff"),
            CursorHighlight: Color.Hex("#757575"),
            SelectedHighlight: Color.Hex("#a3a3a3"),
            LegalMoveDot: Color.Hex("#525252"),
            CheckHighlight: Color.Hex("#333333")),

        new ChessSetTheme(
            Style: ChessSetStyle.PixelEightBit,
            Name: "3. Pixel 8-Bit",
            Tagline: "Retro handheld pixel-art silhouettes on checkerboard tiles",
            BoardFrame: Color.Hex("#1c1c1c"),
            LightSquare: Color.Hex("#dcdcdc"),
            DarkSquare: Color.Hex("#424242"),
            WhiteFill: Color.Hex("#f4f4f4"),
            WhiteInk: Color.Hex("#141414"),
            BlackFill: Color.Hex("#141414"),
            BlackInk: Color.Hex("#eaeaea"),
            CursorHighlight: Color.Hex("#8c8c8c"),
            SelectedHighlight: Color.Hex("#b5b5b5"),
            LegalMoveDot: Color.Hex("#303030"),
            CheckHighlight: Color.Hex("#242424")),

        new ChessSetTheme(
            Style: ChessSetStyle.RoyalHeraldic,
            Name: "4. Royal Heraldic",
            Tagline: "Ornate crest badges & high-relief silver-and-charcoal plates",
            BoardFrame: Color.Hex("#1f1f1f"),
            LightSquare: Color.Hex("#e6e6e6"),
            DarkSquare: Color.Hex("#3b3b3b"),
            WhiteFill: Color.Hex("#ffffff"),
            WhiteInk: Color.Hex("#171717"),
            BlackFill: Color.Hex("#121212"),
            BlackInk: Color.Hex("#e8e8e8"),
            CursorHighlight: Color.Hex("#858585"),
            SelectedHighlight: Color.Hex("#adadad"),
            LegalMoveDot: Color.Hex("#292929"),
            CheckHighlight: Color.Hex("#1a1a1a"))
    ];

    public static ChessSetTheme Get(int index)
    {
        var safeIndex = ((index % All.Count) + All.Count) % All.Count;
        return All[safeIndex];
    }

    /// <summary>The default font has no chess symbols (♔...♟), so the sets that use them draw with this one.</summary>
    public const string PieceFontPath = "fonts/NotoSansSymbols2-Regular.ttf";

    /// <summary>Creates the label for a piece, centred in the square whose top-left corner is <paramref name="squareAt"/>.</summary>
    public static Entity CreatePieceLabel(World world, Engine engine, ChessSetTheme theme, Piece piece, Vector2 squareAt, float squareSize, float fontSize, Color ink)
    {
        var glyph = GetGlyph(theme.Style, piece.Type, piece.Color);
        var font = theme.Style is ChessSetStyle.ClassicStaunton or ChessSetStyle.RoyalHeraldic
            ? engine.Assets.Font(PieceFontPath)
            : null;
        var size = engine.Renderer.MeasureText(glyph, fontSize, font);
        var at = squareAt + (new Vector2(squareSize) - size) / 2;
        return world.Create(
            new Transform(at),
            new Label(glyph, ink, fontSize, font));
    }

    public static string GetGlyph(ChessSetStyle style, PieceType type, PieceColor color)
    {
        return style switch
        {
            ChessSetStyle.ClassicStaunton => (color, type) switch
            {
                (PieceColor.White, PieceType.King) => "♔",
                (PieceColor.White, PieceType.Queen) => "♕",
                (PieceColor.White, PieceType.Rook) => "♖",
                (PieceColor.White, PieceType.Bishop) => "♗",
                (PieceColor.White, PieceType.Knight) => "♘",
                (PieceColor.White, PieceType.Pawn) => "♙",
                (PieceColor.Black, PieceType.King) => "♚",
                (PieceColor.Black, PieceType.Queen) => "♛",
                (PieceColor.Black, PieceType.Rook) => "♜",
                (PieceColor.Black, PieceType.Bishop) => "♝",
                (PieceColor.Black, PieceType.Knight) => "♞",
                _ => "♟"
            },
            ChessSetStyle.NoirMinimalist => type switch
            {
                PieceType.King => "K",
                PieceType.Queen => "Q",
                PieceType.Rook => "R",
                PieceType.Bishop => "B",
                PieceType.Knight => "N",
                _ => "P"
            },
            ChessSetStyle.PixelEightBit => type switch
            {
                PieceType.King => "[+]",
                PieceType.Queen => "{*}",
                PieceType.Rook => "[#]",
                PieceType.Bishop => @"/^\",
                PieceType.Knight => "<L>",
                _ => "(o)"
            },
            ChessSetStyle.RoyalHeraldic => type switch
            {
                PieceType.King => "♚",
                PieceType.Queen => "♛",
                PieceType.Rook => "♜",
                PieceType.Bishop => "♝",
                PieceType.Knight => "♞",
                _ => "♟"
            },
            _ => "?"
        };
    }
}
