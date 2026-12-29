namespace ChessLogic.Training;

/// <summary>Lecture de la notation SAN et conversions UCI.</summary>
public static class San
{
    /// <summary>Trouve le coup légal décrit par une notation SAN, ou null.</summary>
    public static Move? Find(GameState state, string san)
    {
        string text = san.TrimEnd('+', '#', '!', '?');
        var board = state.Board;

        if (text is "O-O" or "O-O-O")
        {
            var castle = text == "O-O" ? MoveType.CastleKS : MoveType.CastleQS;
            return Candidates(state, PieceType.King).FirstOrDefault(m => m.Type == castle && m.IsLegal(board));
        }

        PieceType? promotion = null;
        int equals = text.IndexOf('=');
        if (equals >= 0 && equals + 1 < text.Length)
        {
            promotion = Letter(text[equals + 1]);
            text = text[..equals];
        }

        if (text.Length < 2) return null;
        PieceType piece = Letter(text[0]) ?? PieceType.Pawn;
        string origin = (piece == PieceType.Pawn ? text[..^2] : text[1..^2]).Replace("x", "");
        int column = text[^2] - 'a', row = 8 - (text[^1] - '0');

        return Candidates(state, piece).FirstOrDefault(m =>
            m.ToPos.Row == row && m.ToPos.Column == column
            && m.Type is not (MoveType.CastleKS or MoveType.CastleQS)
            && origin.All(c => char.IsDigit(c) ? m.FromPos.Row == 8 - (c - '0') : m.FromPos.Column == c - 'a')
            && (m as PawnPromotion)?.NewType == promotion
            && m.IsLegal(board));
    }

    private static IEnumerable<Move> Candidates(GameState state, PieceType type)
        => state.Board.PiecePositionsFor(state.CurrentPlayer)
            .Where(pos => state.Board[pos].Type == type)
            .SelectMany(pos => state.Board[pos].GetMoves(pos, state.Board));

    private static PieceType? Letter(char c) => c switch
    {
        'N' => PieceType.Knight,
        'B' => PieceType.Bishop,
        'R' => PieceType.Rook,
        'Q' => PieceType.Queen,
        'K' => PieceType.King,
        _ => null,
    };

    public static string ToUci(Move move)
    {
        string suffix = move is PawnPromotion p
            ? p.NewType switch { PieceType.Knight => "n", PieceType.Bishop => "b", PieceType.Rook => "r", _ => "q" }
            : "";
        return Square(move.FromPos) + Square(move.ToPos) + suffix;
    }

    public static Move? FromUci(GameState state, string uci)
    {
        var from = new Position(8 - (uci[1] - '0'), uci[0] - 'a');
        return state.LegalMovesForPiece(from).FirstOrDefault(m => ToUci(m) == uci);
    }

    private static string Square(Position p) => $"{(char)('a' + p.Column)}{8 - p.Row}";
}
