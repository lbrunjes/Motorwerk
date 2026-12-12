namespace MotorwerkChess;

public enum PieceColor
{
    White,
    Black
}

public enum PieceType
{
    Pawn,
    Rook,
    Knight,
    Bishop,
    Queen,
    King
}

public readonly record struct Piece(PieceType Type, PieceColor Color);

public readonly record struct Square(int File, int Rank)
{
    public bool IsValid => File >= 0 && File < 8 && Rank >= 0 && Rank < 8;
}

public readonly record struct Move(
    Square From,
    Square To,
    PieceType? Promotion = null,
    bool IsEnPassant = false,
    bool IsCastleKingSide = false,
    bool IsCastleQueenSide = false);

public sealed class ChessBoard
{
    private readonly Piece?[,] _squares = new Piece?[8, 8];

    public PieceColor Turn { get; set; } = PieceColor.White;
    public bool WhiteCastleKingSide { get; set; } = true;
    public bool WhiteCastleQueenSide { get; set; } = true;
    public bool BlackCastleKingSide { get; set; } = true;
    public bool BlackCastleQueenSide { get; set; } = true;
    public Square? EnPassantTarget { get; set; }

    public Piece? this[int file, int rank]
    {
        get => _squares[file, rank];
        set => _squares[file, rank] = value;
    }

    public Piece? this[Square sq]
    {
        get => _squares[sq.File, sq.Rank];
        set => _squares[sq.File, sq.Rank] = value;
    }

    public static ChessBoard CreateStandard()
    {
        var board = new ChessBoard();
        PieceType[] backRank =
        [
            PieceType.Rook, PieceType.Knight, PieceType.Bishop, PieceType.Queen,
            PieceType.King, PieceType.Bishop, PieceType.Knight, PieceType.Rook
        ];

        for (var file = 0; file < 8; file++)
        {
            board[file, 0] = new Piece(backRank[file], PieceColor.Black);
            board[file, 1] = new Piece(PieceType.Pawn, PieceColor.Black);
            board[file, 6] = new Piece(PieceType.Pawn, PieceColor.White);
            board[file, 7] = new Piece(backRank[file], PieceColor.White);
        }

        return board;
    }

    public ChessBoard Clone()
    {
        var copy = new ChessBoard
        {
            Turn = Turn,
            WhiteCastleKingSide = WhiteCastleKingSide,
            WhiteCastleQueenSide = WhiteCastleQueenSide,
            BlackCastleKingSide = BlackCastleKingSide,
            BlackCastleQueenSide = BlackCastleQueenSide,
            EnPassantTarget = EnPassantTarget
        };

        for (var f = 0; f < 8; f++)
        {
            for (var r = 0; r < 8; r++)
            {
                copy[f, r] = _squares[f, r];
            }
        }

        return copy;
    }

    public IReadOnlyList<Move> GetLegalMoves()
    {
        var result = new List<Move>();
        for (var f = 0; f < 8; f++)
        {
            for (var r = 0; r < 8; r++)
            {
                var piece = _squares[f, r];
                if (piece is not { } p || p.Color != Turn)
                {
                    continue;
                }

                var from = new Square(f, r);
                foreach (var candidate in GeneratePseudoLegalMoves(from, p))
                {
                    var next = ApplyMoveUnchecked(candidate);
                    if (!next.IsKingInCheck(Turn))
                    {
                        result.Add(candidate);
                    }
                }
            }
        }

        return result;
    }

    public IReadOnlyList<Move> GetLegalMovesFrom(Square from)
    {
        var result = new List<Move>();
        foreach (var move in GetLegalMoves())
        {
            if (move.From == from)
            {
                result.Add(move);
            }
        }

        return result;
    }

    public ChessBoard ApplyMoveUnchecked(Move move)
    {
        var next = Clone();
        var moving = next[move.From];
        if (moving is not { } piece)
        {
            return next;
        }

        next[move.From] = null;

        if (move.IsEnPassant)
        {
            var capturedRank = piece.Color == PieceColor.White ? move.To.Rank + 1 : move.To.Rank - 1;
            next[move.To.File, capturedRank] = null;
        }

        if (move.IsCastleKingSide)
        {
            var rank = move.From.Rank;
            next[5, rank] = next[7, rank];
            next[7, rank] = null;
        }
        else if (move.IsCastleQueenSide)
        {
            var rank = move.From.Rank;
            next[3, rank] = next[0, rank];
            next[0, rank] = null;
        }

        var placedType = move.Promotion ?? piece.Type;
        next[move.To] = new Piece(placedType, piece.Color);

        if (piece.Type == PieceType.King)
        {
            if (piece.Color == PieceColor.White)
            {
                next.WhiteCastleKingSide = false;
                next.WhiteCastleQueenSide = false;
            }
            else
            {
                next.BlackCastleKingSide = false;
                next.BlackCastleQueenSide = false;
            }
        }

        if (move.From == new Square(0, 7) || move.To == new Square(0, 7))
        {
            next.WhiteCastleQueenSide = false;
        }
        if (move.From == new Square(7, 7) || move.To == new Square(7, 7))
        {
            next.WhiteCastleKingSide = false;
        }
        if (move.From == new Square(0, 0) || move.To == new Square(0, 0))
        {
            next.BlackCastleQueenSide = false;
        }
        if (move.From == new Square(7, 0) || move.To == new Square(7, 0))
        {
            next.BlackCastleKingSide = false;
        }

        if (piece.Type == PieceType.Pawn && Math.Abs(move.To.Rank - move.From.Rank) == 2)
        {
            next.EnPassantTarget = new Square(move.From.File, (move.From.Rank + move.To.Rank) / 2);
        }
        else
        {
            next.EnPassantTarget = null;
        }

        next.Turn = Turn == PieceColor.White ? PieceColor.Black : PieceColor.White;
        return next;
    }

    public bool IsKingInCheck(PieceColor kingColor)
    {
        Square? kingSquare = null;
        for (var f = 0; f < 8; f++)
        {
            for (var r = 0; r < 8; r++)
            {
                if (_squares[f, r] is { Type: PieceType.King } p && p.Color == kingColor)
                {
                    kingSquare = new Square(f, r);
                    break;
                }
            }
        }

        if (kingSquare is not { } target)
        {
            return false;
        }

        var attacker = kingColor == PieceColor.White ? PieceColor.Black : PieceColor.White;
        return IsSquareAttackedBy(target, attacker);
    }

    public bool IsSquareAttackedBy(Square target, PieceColor attacker)
    {
        var pawnDir = attacker == PieceColor.White ? -1 : 1;
        var pawnSourceRank = target.Rank - pawnDir;
        if (pawnSourceRank >= 0 && pawnSourceRank < 8)
        {
            foreach (var df in new[] { -1, 1 })
            {
                var pf = target.File + df;
                if (pf >= 0 && pf < 8 && _squares[pf, pawnSourceRank] == new Piece(PieceType.Pawn, attacker))
                {
                    return true;
                }
            }
        }

        int[] knightDf = [-2, -2, -1, -1, 1, 1, 2, 2];
        int[] knightDr = [-1, 1, -2, 2, -2, 2, -1, 1];
        for (var i = 0; i < 8; i++)
        {
            var nf = target.File + knightDf[i];
            var nr = target.Rank + knightDr[i];
            if (nf >= 0 && nf < 8 && nr >= 0 && nr < 8 && _squares[nf, nr] == new Piece(PieceType.Knight, attacker))
            {
                return true;
            }
        }

        for (var df = -1; df <= 1; df++)
        {
            for (var dr = -1; dr <= 1; dr++)
            {
                if (df == 0 && dr == 0)
                {
                    continue;
                }

                var kf = target.File + df;
                var kr = target.Rank + dr;
                if (kf >= 0 && kf < 8 && kr >= 0 && kr < 8 && _squares[kf, kr] == new Piece(PieceType.King, attacker))
                {
                    return true;
                }
            }
        }

        int[] orthoDf = [1, -1, 0, 0];
        int[] orthoDr = [0, 0, 1, -1];
        for (var d = 0; d < 4; d++)
        {
            var cf = target.File + orthoDf[d];
            var cr = target.Rank + orthoDr[d];
            while (cf >= 0 && cf < 8 && cr >= 0 && cr < 8)
            {
                if (_squares[cf, cr] is { } p)
                {
                    if (p.Color == attacker && (p.Type == PieceType.Rook || p.Type == PieceType.Queen))
                    {
                        return true;
                    }

                    break;
                }

                cf += orthoDf[d];
                cr += orthoDr[d];
            }
        }

        int[] diagDf = [1, 1, -1, -1];
        int[] diagDr = [1, -1, 1, -1];
        for (var d = 0; d < 4; d++)
        {
            var cf = target.File + diagDf[d];
            var cr = target.Rank + diagDr[d];
            while (cf >= 0 && cf < 8 && cr >= 0 && cr < 8)
            {
                if (_squares[cf, cr] is { } p)
                {
                    if (p.Color == attacker && (p.Type == PieceType.Bishop || p.Type == PieceType.Queen))
                    {
                        return true;
                    }

                    break;
                }

                cf += diagDf[d];
                cr += diagDr[d];
            }
        }

        return false;
    }

    private IEnumerable<Move> GeneratePseudoLegalMoves(Square from, Piece piece)
    {
        switch (piece.Type)
        {
            case PieceType.Pawn:
            {
                var dir = piece.Color == PieceColor.White ? -1 : 1;
                var startRank = piece.Color == PieceColor.White ? 6 : 1;
                var promoRank = piece.Color == PieceColor.White ? 0 : 7;

                var oneStep = new Square(from.File, from.Rank + dir);
                if (oneStep.IsValid && this[oneStep] is null)
                {
                    if (oneStep.Rank == promoRank)
                    {
                        yield return new Move(from, oneStep, PieceType.Queen);
                    }
                    else
                    {
                        yield return new Move(from, oneStep);
                    }

                    var twoStep = new Square(from.File, from.Rank + dir * 2);
                    if (from.Rank == startRank && twoStep.IsValid && this[twoStep] is null)
                    {
                        yield return new Move(from, twoStep);
                    }
                }

                foreach (var df in new[] { -1, 1 })
                {
                    var diag = new Square(from.File + df, from.Rank + dir);
                    if (!diag.IsValid)
                    {
                        continue;
                    }

                    if (this[diag] is { } target && target.Color != piece.Color)
                    {
                        if (diag.Rank == promoRank)
                        {
                            yield return new Move(from, diag, PieceType.Queen);
                        }
                        else
                        {
                            yield return new Move(from, diag);
                        }
                    }
                    else if (EnPassantTarget == diag)
                    {
                        yield return new Move(from, diag, IsEnPassant: true);
                    }
                }

                break;
            }

            case PieceType.Knight:
            {
                int[] dfs = [-2, -2, -1, -1, 1, 1, 2, 2];
                int[] drs = [-1, 1, -2, 2, -2, 2, -1, 1];
                for (var i = 0; i < 8; i++)
                {
                    var to = new Square(from.File + dfs[i], from.Rank + drs[i]);
                    if (to.IsValid && this[to]?.Color != piece.Color)
                    {
                        yield return new Move(from, to);
                    }
                }

                break;
            }

            case PieceType.Bishop:
            {
                foreach (var m in Slide(from, piece.Color, [1, 1, -1, -1], [1, -1, 1, -1]))
                {
                    yield return m;
                }

                break;
            }

            case PieceType.Rook:
            {
                foreach (var m in Slide(from, piece.Color, [1, -1, 0, 0], [0, 0, 1, -1]))
                {
                    yield return m;
                }

                break;
            }

            case PieceType.Queen:
            {
                foreach (var m in Slide(from, piece.Color, [1, -1, 0, 0, 1, 1, -1, -1], [0, 0, 1, -1, 1, -1, 1, -1]))
                {
                    yield return m;
                }

                break;
            }

            case PieceType.King:
            {
                for (var df = -1; df <= 1; df++)
                {
                    for (var dr = -1; dr <= 1; dr++)
                    {
                        if (df == 0 && dr == 0)
                        {
                            continue;
                        }

                        var to = new Square(from.File + df, from.Rank + dr);
                        if (to.IsValid && this[to]?.Color != piece.Color)
                        {
                            yield return new Move(from, to);
                        }
                    }
                }

                var enemy = piece.Color == PieceColor.White ? PieceColor.Black : PieceColor.White;
                var homeRank = piece.Color == PieceColor.White ? 7 : 0;
                var canKingSide = piece.Color == PieceColor.White ? WhiteCastleKingSide : BlackCastleKingSide;
                var canQueenSide = piece.Color == PieceColor.White ? WhiteCastleQueenSide : BlackCastleQueenSide;

                if (from == new Square(4, homeRank) && !IsSquareAttackedBy(from, enemy))
                {
                    if (canKingSide
                        && this[5, homeRank] is null
                        && this[6, homeRank] is null
                        && this[7, homeRank] == new Piece(PieceType.Rook, piece.Color)
                        && !IsSquareAttackedBy(new Square(5, homeRank), enemy)
                        && !IsSquareAttackedBy(new Square(6, homeRank), enemy))
                    {
                        yield return new Move(from, new Square(6, homeRank), IsCastleKingSide: true);
                    }

                    if (canQueenSide
                        && this[3, homeRank] is null
                        && this[2, homeRank] is null
                        && this[1, homeRank] is null
                        && this[0, homeRank] == new Piece(PieceType.Rook, piece.Color)
                        && !IsSquareAttackedBy(new Square(3, homeRank), enemy)
                        && !IsSquareAttackedBy(new Square(2, homeRank), enemy))
                    {
                        yield return new Move(from, new Square(2, homeRank), IsCastleQueenSide: true);
                    }
                }

                break;
            }
        }
    }

    private IEnumerable<Move> Slide(Square from, PieceColor color, int[] dfs, int[] drs)
    {
        for (var d = 0; d < dfs.Length; d++)
        {
            var cf = from.File + dfs[d];
            var cr = from.Rank + drs[d];
            while (cf >= 0 && cf < 8 && cr >= 0 && cr < 8)
            {
                var to = new Square(cf, cr);
                if (this[to] is { } target)
                {
                    if (target.Color != color)
                    {
                        yield return new Move(from, to);
                    }

                    break;
                }

                yield return new Move(from, to);
                cf += dfs[d];
                cr += drs[d];
            }
        }
    }
}
