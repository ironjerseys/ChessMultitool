using System.Diagnostics;

namespace ChessLogic.Training;

/// <summary>Erreurs relevées par le moteur sur un ensemble de parties.</summary>
public sealed class MistakeReport
{
    public int Games { get; set; }
    public int Blunders { get; set; }
    /// <summary>Gaffes commises dans une position gagnante.</summary>
    public int MissedWins { get; set; }
    /// <summary>Thème tactique (nom Lichess) -> nombre de gaffes : motif manqué, ou motif qui les punit.</summary>
    public Dictionary<string, int> Tactics { get; } = new();
    /// <summary>Type de finale (nom Lichess) -> parties l'ayant atteint.</summary>
    public Dictionary<string, EndgameStats> Endgames { get; } = new();
}

public sealed class EndgameStats
{
    public int Games { get; set; }
    public double Points { get; set; }
    public int Blunders { get; set; }
}

/// <summary>Rejoue les parties avec le moteur pour repérer les gaffes et leur nature.</summary>
public sealed class GameAnalyzer
{
    private const int Depth = 6;
    private const int MsPerPosition = 40;
    private const int FirstPly = 6; // les tout premiers coups relèvent de l'ouverture
    private const int BlunderLoss = 200;
    private const int Winning = 200;

    private readonly MiniMaxEngine engine = new();

    /// <summary>Analyse les parties dans l'ordre donné, jusqu'à épuisement du temps imparti.</summary>
    public MistakeReport Analyze(IReadOnlyList<PlayedGame> games, TimeSpan budget,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var report = new MistakeReport();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < games.Count && clock.Elapsed < budget; i++)
        {
            AnalyzeGame(games[i], report, ct);
            progress?.Report((i + 1) / (double)games.Count);
        }
        return report;
    }

    private void AnalyzeGame(PlayedGame game, MistakeReport report, CancellationToken ct)
    {
        var state = new GameState(Player.White, Board.Initial());
        int? before = null; // évaluation avant le coup du joueur, de son point de vue
        Move? missed = null; // meilleur coup dans cette même position
        string? endgame = null;
        int endgameBlunders = 0;

        for (int ply = 0; ply < game.Moves.Count; ply++)
        {
            ct.ThrowIfCancellationRequested();
            var move = San.Find(state, game.Moves[ply]);
            if (move == null) break; // PGN illisible : on garde ce qui précède

            bool playerMoves = state.CurrentPlayer == game.Side;
            if (playerMoves && ply >= FirstPly) before ??= Evaluate(state, out missed);
            var previous = playerMoves ? new GameState(state.CurrentPlayer, state.Board.Copy()) : null;
            state.MakeMove(move);
            endgame = EndgameType(state.Board) ?? endgame;

            if (ply < FirstPly) continue;
            if (!playerMoves) { before = null; continue; }

            int after = -Evaluate(state, out Move? reply);
            // Une position déjà perdue, ou qui reste gagnante, n'apprend pas grand-chose.
            if (before - after < BlunderLoss || before < -400 || after > 400) continue;

            report.Blunders++;
            bool missedWin = before >= Winning;
            if (missedWin) report.MissedWins++;
            if (EndgameType(state.Board) != null) { endgameBlunders++; continue; }

            // Gain manqué : c'est le coup à trouver qui compte ; sinon, la punition adverse.
            string? theme = missedWin
                ? missed == null ? null : Classify(previous!, missed, mate: before >= 1000)
                : reply == null ? null : Classify(state, reply, mate: after <= -1000);
            if (theme != null)
                report.Tactics[theme] = report.Tactics.GetValueOrDefault(theme) + 1;
        }

        report.Games++;
        if (endgame == null) return;
        if (!report.Endgames.TryGetValue(endgame, out var stats))
            report.Endgames[endgame] = stats = new EndgameStats();
        stats.Games++;
        stats.Points += game.Points;
        stats.Blunders += endgameBlunders;
    }

    /// <summary>Score du point de vue du camp au trait, borné à ±999 ; ±1000 = mat forcé.</summary>
    private int Evaluate(GameState state, out Move? best)
    {
        int score = 0;
        best = engine.FindBestMove(state, Depth, MsPerPosition, (_, s) => score = s);
        if (best == null) return state.Board.IsInCheck(state.CurrentPlayer) ? -1000 : 0;
        if (MiniMaxEngine.IsMateScore(score)) return score > 0 ? 1000 : -1000;
        return Math.Clamp(score, -999, 999);
    }

    /// <summary>Motif tactique du coup fort dans la position.</summary>
    private static string? Classify(GameState state, Move strong, bool mate)
    {
        if (mate) return "mate";
        if (!state.Board.IsEmpty(strong.ToPos)) return "hangingPiece";
        return IsFork(state, strong) ? "fork" : null;
    }

    private static bool IsFork(GameState state, Move reply)
    {
        var board = state.Board.Copy();
        reply.Execute(board);
        var attacker = board[reply.ToPos];
        return attacker.GetMoves(reply.ToPos, board)
            .Select(m => board[m.ToPos])
            .Count(target => target != null && target.Color != attacker.Color
                && (target.Type == PieceType.King || Value(target.Type) > Value(attacker.Type))) >= 2;
    }

    /// <summary>Type de finale au sens des thèmes Lichess, ou null si ce n'en est pas une.</summary>
    public static string? EndgameType(Board board)
    {
        int queens = 0, rooks = 0, bishops = 0, knights = 0;
        foreach (var pos in board.PiecePositions())
        {
            switch (board[pos].Type)
            {
                case PieceType.Queen: queens++; break;
                case PieceType.Rook: rooks++; break;
                case PieceType.Bishop: bishops++; break;
                case PieceType.Knight: knights++; break;
            }
        }

        if (queens * 9 + rooks * 5 + (bishops + knights) * 3 > 20) return null;
        if (queens > 0) return "queenEndgame";
        if (rooks > 0) return "rookEndgame";
        if (bishops > 0) return "bishopEndgame";
        return knights > 0 ? "knightEndgame" : "pawnEndgame";
    }

    private static int Value(PieceType type) => type switch
    {
        PieceType.Pawn => 1,
        PieceType.Knight or PieceType.Bishop => 3,
        PieceType.Rook => 5,
        PieceType.Queen => 9,
        _ => 0,
    };
}
