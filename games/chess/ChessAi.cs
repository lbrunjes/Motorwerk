namespace MotorwerkChess;

public static class ChessAi
{
    public static Move? ChooseBestMove(ChessBoard board, int depth)
    {
        var legalMoves = board.GetLegalMoves();
        if (legalMoves.Count == 0)
        {
            return null;
        }

        var maximizing = board.Turn == PieceColor.White;
        Move? bestMove = legalMoves[0];
        var bestScore = maximizing ? int.MinValue : int.MaxValue;

        foreach (var move in legalMoves)
        {
            var next = board.ApplyMoveUnchecked(move);
            var score = Minimax(next, Math.Max(1, depth) - 1, int.MinValue, int.MaxValue, !maximizing);

            if (maximizing)
            {
                if (score > bestScore)
                {
                    bestScore = score;
                    bestMove = move;
                }
            }
            else
            {
                if (score < bestScore)
                {
                    bestScore = score;
                    bestMove = move;
                }
            }
        }

        return bestMove;
    }

    private static int Minimax(ChessBoard board, int depth, int alpha, int beta, bool maximizing)
    {
        var legalMoves = board.GetLegalMoves();
        if (legalMoves.Count == 0)
        {
            if (board.IsKingInCheck(board.Turn))
            {
                return maximizing ? -100000 - depth : 100000 + depth;
            }

            return 0;
        }

        if (depth <= 0)
        {
            return Evaluate(board);
        }

        if (maximizing)
        {
            var maxEval = int.MinValue;
            foreach (var move in legalMoves)
            {
                var next = board.ApplyMoveUnchecked(move);
                var eval = Minimax(next, depth - 1, alpha, beta, false);
                if (eval > maxEval)
                {
                    maxEval = eval;
                }

                if (eval > alpha)
                {
                    alpha = eval;
                }

                if (beta <= alpha)
                {
                    break;
                }
            }

            return maxEval;
        }
        else
        {
            var minEval = int.MaxValue;
            foreach (var move in legalMoves)
            {
                var next = board.ApplyMoveUnchecked(move);
                var eval = Minimax(next, depth - 1, alpha, beta, true);
                if (eval < minEval)
                {
                    minEval = eval;
                }

                if (eval < beta)
                {
                    beta = eval;
                }

                if (beta <= alpha)
                {
                    break;
                }
            }

            return minEval;
        }
    }

    private static int Evaluate(ChessBoard board)
    {
        var score = 0;
        for (var f = 0; f < 8; f++)
        {
            for (var r = 0; r < 8; r++)
            {
                if (board[f, r] is not { } p)
                {
                    continue;
                }

                var value = p.Type switch
                {
                    PieceType.Pawn => 100,
                    PieceType.Knight => 320,
                    PieceType.Bishop => 330,
                    PieceType.Rook => 500,
                    PieceType.Queen => 900,
                    PieceType.King => 20000,
                    _ => 0
                };

                var centerBonus = (3.5f - Math.Abs(3.5f - f)) + (3.5f - Math.Abs(3.5f - r));
                var total = value + (int)(centerBonus * 4);
                score += p.Color == PieceColor.White ? total : -total;
            }
        }

        return score;
    }
}
