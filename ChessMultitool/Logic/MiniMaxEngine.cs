using System.Diagnostics;
using ChessLogic.Engine;

namespace ChessLogic;

/// <summary>
/// Moteur d'échecs : negamax alpha-beta (PVS) à approfondissement itératif.
/// La position est convertie une fois en <see cref="SearchBoard"/> (bitboards), puis
/// la recherche n'alloue plus rien.
/// Garder la même instance d'un coup à l'autre conserve la table de transposition.
/// Une instance ne traite qu'une recherche à la fois (les appels concurrents attendent).
/// </summary>
public sealed class MiniMaxEngine
{
    private const int Infinity = 32_000;
    private const int Mate = 30_000;
    private const int MateBound = Mate - 1_000; // au-delà : mat forcé
    private const int MaxPly = 100;
    private const int MovesPerPly = 256;

    private const int BoundUpper = 1, BoundLower = 2, BoundExact = 3;

    private struct TTEntry
    {
        public ulong Key;
        public ushort Move;
        public short Score;
        public byte Depth;
        public byte Bound;
        public byte Age;
    }

    private const int TableSize = 1 << 20; // 16 Mo
    private readonly TTEntry[] _table = new TTEntry[TableSize];
    private byte _age;

    private readonly object _gate = new();
    private readonly SearchBoard _board = new();
    private readonly int[] _moves = new int[(MaxPly + 1) * MovesPerPly];
    private readonly int[] _scores = new int[(MaxPly + 1) * MovesPerPly];
    private readonly int[] _killers = new int[(MaxPly + 1) * 2];
    private readonly int[] _history = new int[2 * 64 * 64];
    private readonly Stopwatch _clock = new();
    private ulong[] _repeatedKeys = Array.Empty<ulong>();

    private int _timeMs;
    private int _rootDepth;
    private int _rootBestMove;
    private bool _stop;
    private CancellationToken _cancellation;
    private long _nodes, _generated, _evaluations;

    private static readonly int[] Reductions = BuildReductions();

    /// <summary>Dernière profondeur entièrement calculée.</summary>
    public int LastDepth { get; private set; }

    /// <summary>Le score annonce-t-il un mat forcé ?</summary>
    public static bool IsMateScore(int score) => Math.Abs(score) >= MateBound;

    private static int[] BuildReductions()
    {
        var table = new int[64 * 64];
        for (int depth = 1; depth < 64; depth++)
        for (int move = 1; move < 64; move++)
            table[depth * 64 + move] = (int)(0.8 + Math.Log(depth) * Math.Log(move) / 2.2);
        return table;
    }

    /// <summary>
    /// Cherche le meilleur coup. timeMs est un maximum : la recherche rend la main plus tôt
    /// quand la réponse est forcée, stable ou qu'un mat est trouvé.
    /// </summary>
    /// <param name="onEvaluated">Reçoit le coup choisi et son score (centi-pions, camp au trait).</param>
    /// <param name="onStats">Reçoit (coups générés, nœuds visités, évaluations).</param>
    public Move? FindBestMove(
        GameState state,
        int depth = 64,
        int timeMs = 1000,
        Action<Move, int>? onEvaluated = null,
        Action<long, long, long>? onStats = null,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _clock.Restart();
            Prepare(state, timeMs, cancellationToken);

            int legalMoves = CountLegalMoves();
            int bestMove = 0, bestScore = 0;
            if (legalMoves > 0)
                bestMove = IterativeDeepening(Math.Min(depth, MaxPly / 2), legalMoves, out bestScore);

            onStats?.Invoke(_generated, _nodes, _evaluations);
            if (bestMove == 0) return null;

            Move result = ToGameMove(bestMove);
            onEvaluated?.Invoke(result, bestScore);
            return result;
        }
    }

    private void Prepare(GameState state, int timeMs, CancellationToken cancellationToken)
    {
        _board.Load(new StateString(state.CurrentPlayer, state.Board).ToString(), state.HalfMoveClock);

        // Une position déjà vue deux fois serait nulle si on y revenait.
        var repeated = state.RepeatedPositions().ToList();
        _repeatedKeys = new ulong[repeated.Count];
        if (repeated.Count > 0)
        {
            var scratch = new SearchBoard();
            for (int i = 0; i < repeated.Count; i++)
            {
                scratch.Load(repeated[i]);
                _repeatedKeys[i] = scratch.Key;
            }
        }

        _timeMs = timeMs;
        _cancellation = cancellationToken;
        _stop = false;
        _nodes = _generated = _evaluations = 0;
        _age++;
        LastDepth = 0;
        Array.Clear(_killers);
        for (int i = 0; i < _history.Length; i++) _history[i] /= 4;
    }

    private int CountLegalMoves()
    {
        int end = _board.Generate(_moves, 0, false), legal = 0;
        _generated += end;
        for (int i = 0; i < end; i++)
        {
            if (!_board.Make(_moves[i])) continue;
            _board.Unmake(_moves[i]);
            legal++;
            _rootBestMove = _moves[i]; // toujours un coup légal de secours
        }
        return legal;
    }

    private int IterativeDeepening(int maxDepth, int legalMoves, out int bestScore)
    {
        bestScore = 0;
        int bestMove = _rootBestMove, stableIterations = 0;

        for (_rootDepth = 1; _rootDepth <= maxDepth; _rootDepth++)
        {
            int score = SearchWithAspiration(_rootDepth, bestScore);

            // Même interrompue, une itération commence par le meilleur coup précédent :
            // un coup qui l'a remplacé est donc réellement meilleur.
            if (_rootBestMove != bestMove) { bestMove = _rootBestMove; stableIterations = 0; }
            else stableIterations++;

            if (_stop) break;

            bestScore = score;
            LastDepth = _rootDepth;

            if (legalMoves == 1) break;
            if (Math.Abs(score) >= MateBound && _rootDepth > Mate - Math.Abs(score)) break;

            // L'itération suivante coûte plus que toutes les précédentes réunies :
            // inutile de l'entamer si elle n'a pas le temps d'aboutir.
            int percent = stableIterations >= 5 ? 35 : stableIterations >= 2 ? 50 : 70;
            if (_clock.ElapsedMilliseconds * 100 >= (long)_timeMs * percent) break;
        }
        return bestMove;
    }

    private int SearchWithAspiration(int depth, int previousScore)
    {
        if (depth < 5 || Math.Abs(previousScore) >= MateBound)
            return Search(depth, -Infinity, Infinity, 0, false);

        int window = 25;
        int alpha = previousScore - window, beta = previousScore + window;
        while (true)
        {
            int score = Search(depth, alpha, beta, 0, false);
            if (_stop) return score;
            window *= 3;
            if (score <= alpha) alpha = window > 500 ? -Infinity : score - window;
            else if (score >= beta) beta = window > 500 ? Infinity : score + window;
            else return score;
        }
    }

    private void CheckTime()
    {
        if ((_nodes & 1023) != 0) return;
        if (_clock.ElapsedMilliseconds >= _timeMs || _cancellation.IsCancellationRequested) _stop = true;
    }

    private bool IsDraw()
    {
        if (_board.HalfMoves >= 100 || Evaluation.InsufficientMaterial(_board)) return true;
        if (_board.HalfMoves < 4) return false; // une répétition demande au moins 4 demi-coups
        foreach (ulong key in _repeatedKeys)
            if (key == _board.Key) return true;
        return _board.IsRepetitionInSearch();
    }

    private int Search(int depth, int alpha, int beta, int ply, bool allowNull)
    {
        bool root = ply == 0;
        bool pvNode = beta - alpha > 1;
        bool inCheck = _board.InCheck;

        if (inCheck && ply < 2 * _rootDepth) depth++;
        if (depth <= 0) return Quiescence(alpha, beta, ply);

        _nodes++;
        CheckTime();
        if (_stop) return 0;

        if (!root)
        {
            if (IsDraw() && !(inCheck && _board.HalfMoves >= 100 && IsMated(ply))) return 0;
            alpha = Math.Max(alpha, ply - Mate);
            beta = Math.Min(beta, Mate - ply - 1);
            if (alpha >= beta) return alpha;
        }
        if (ply >= MaxPly - 1) return Evaluate();

        // ── Table de transposition ───────────────────────────────────────────
        ref TTEntry entry = ref _table[(int)(_board.Key & (TableSize - 1))];
        int ttMove = 0;
        if (entry.Key == _board.Key)
        {
            ttMove = entry.Move;
            if (!pvNode && entry.Depth >= depth)
            {
                int ttScore = FromTable(entry.Score, ply);
                if (entry.Bound == BoundExact
                    || (entry.Bound == BoundLower && ttScore >= beta)
                    || (entry.Bound == BoundUpper && ttScore <= alpha))
                    return ttScore;
            }
        }

        // ── Élagages avant génération des coups ──────────────────────────────
        int staticEval = inCheck ? -Infinity : Evaluate();
        if (!pvNode && !inCheck && Math.Abs(beta) < MateBound)
        {
            // La marge est telle qu'aucune menace courte ne la renverse.
            if (depth <= 6 && staticEval - 80 * depth >= beta) return staticEval;

            // Coup nul : si passer son tour suffit, un vrai coup suffira aussi.
            // Exclu sans pièces, à cause du zugzwang.
            if (allowNull && depth >= 3 && staticEval >= beta && _board.HasNonPawnMaterial(_board.Side))
            {
                int reduction = 3 + depth / 4 + Math.Min((staticEval - beta) / 200, 3);
                _board.MakeNull();
                int score = -Search(depth - reduction, -beta, -beta + 1, ply + 1, false);
                _board.UnmakeNull();
                if (_stop) return 0;
                if (score >= beta) return score >= MateBound ? beta : score;
            }
        }

        if (depth >= 5 && ttMove == 0) depth--; // sans coup candidat, le tri est moins fiable

        // ── Exploration des coups ────────────────────────────────────────────
        int start = ply * MovesPerPly;
        int end = _board.Generate(_moves, start, false);
        _generated += end - start;
        ScoreMoves(start, end, ply, ttMove);

        int side = _board.Side;
        int originalAlpha = alpha, best = -Infinity, bestMove = 0, played = 0;

        for (int i = start; i < end; i++)
        {
            int move = PickNext(i, end);
            bool quiet = SearchBoard.IsQuiet(move);
            bool canPrune = !root && !inCheck && best > -MateBound;

            // Capture perdante à faible profondeur
            if (canPrune && !quiet && depth <= 5 && _scores[i] < 0 && !_board.SeeAtLeast(move, -100 * depth))
                continue;

            if (!_board.Make(move)) continue;
            played++;
            bool givesCheck = _board.InCheck;

            // Coup calme peu prometteur à faible profondeur
            if (canPrune && quiet && !pvNode && !givesCheck
                && ((depth <= 5 && staticEval + 90 + 90 * depth <= alpha)
                    || (depth <= 4 && played > 4 + 3 * depth * depth)))
            {
                _board.Unmake(move);
                continue;
            }

            int score;
            if (played == 1)
            {
                score = -Search(depth - 1, -beta, -alpha, ply + 1, true);
            }
            else
            {
                int reduction = 0;
                if (depth >= 3 && played > 3 && quiet && !inCheck)
                {
                    reduction = Reductions[Math.Min(depth, 63) * 64 + Math.Min(played, 63)];
                    if (pvNode) reduction--;
                    if (givesCheck) reduction--;
                    if (_scores[i] >= KillerScore) reduction--;
                    else reduction -= _scores[i] / 8192;
                    reduction = Math.Clamp(reduction, 0, depth - 2);
                }

                score = -Search(depth - 1 - reduction, -alpha - 1, -alpha, ply + 1, true);
                if (score > alpha && reduction > 0)
                    score = -Search(depth - 1, -alpha - 1, -alpha, ply + 1, true);
                if (score > alpha && score < beta)
                    score = -Search(depth - 1, -beta, -alpha, ply + 1, true);
            }

            _board.Unmake(move);
            if (_stop) return 0;

            if (score <= best) continue;
            best = score;
            if (score <= alpha) continue;

            alpha = score;
            bestMove = move;
            if (root) _rootBestMove = move;
            if (score < beta) continue;

            if (quiet) RewardQuiet(move, start, i, ply, side, depth);
            break;
        }

        if (played == 0)
        {
            // Aucun coup légal (les élagages n'interviennent qu'après un premier coup joué).
            return inCheck ? ply - Mate : 0;
        }

        Store(ref entry, bestMove, best, depth, ply,
            best >= beta ? BoundLower : best > originalAlpha ? BoundExact : BoundUpper);
        return best;
    }

    /// <summary>Le mat prime sur la règle des 50 coups.</summary>
    private bool IsMated(int ply)
    {
        int start = ply * MovesPerPly, end = _board.Generate(_moves, start, false);
        for (int i = start; i < end; i++)
        {
            if (!_board.Make(_moves[i])) continue;
            _board.Unmake(_moves[i]);
            return false;
        }
        return true;
    }

    /// <summary>Prolonge les captures et promotions pour n'évaluer que des positions calmes.</summary>
    private int Quiescence(int alpha, int beta, int ply)
    {
        _nodes++;
        CheckTime();
        if (_stop) return 0;
        if (Evaluation.InsufficientMaterial(_board)) return 0;
        if (ply >= MaxPly - 1) return Evaluate();

        bool inCheck = _board.InCheck;
        int best = -Infinity, standPat = 0;
        if (!inCheck)
        {
            best = standPat = Evaluate();
            if (best >= beta) return best;
            alpha = Math.Max(alpha, best);
        }

        int start = ply * MovesPerPly;
        int end = _board.Generate(_moves, start, !inCheck); // en échec : toutes les parades
        _generated += end - start;
        ScoreMoves(start, end, ply, 0);

        for (int i = start; i < end; i++)
        {
            int move = PickNext(i, end);
            if (!inCheck)
            {
                if (_scores[i] < 0) break; // il ne reste que des captures perdantes
                if (!SearchBoard.IsPromotion(move))
                {
                    int victim = _board.Squares[SearchBoard.To(move)];
                    int gain = victim == SearchBoard.Empty ? 100 : SearchBoard.SeeValue[victim % 6];
                    if (standPat + gain + 200 <= alpha) continue;
                }
            }

            if (!_board.Make(move)) continue;
            int score = -Quiescence(-beta, -alpha, ply + 1);
            _board.Unmake(move);
            if (_stop) return 0;

            if (score <= best) continue;
            best = score;
            if (score >= beta) break;
            alpha = Math.Max(alpha, score);
        }

        return best == -Infinity ? ply - Mate : best; // en échec sans parade : mat
    }

    private int Evaluate()
    {
        _evaluations++;
        return Evaluation.Evaluate(_board);
    }

    // ── Tri des coups ────────────────────────────────────────────────────────
    // Coup de la table > bonnes captures > killers > historique > captures perdantes (< 0)

    private const int TableMoveScore = 1 << 30;
    private const int CaptureScore = 1 << 24;
    private const int KillerScore = 1 << 22;
    private const int HistoryMax = 16_384;

    private void ScoreMoves(int start, int end, int ply, int ttMove)
    {
        int killer1 = _killers[ply * 2], killer2 = _killers[ply * 2 + 1];
        int historyBase = _board.Side * 4096;

        for (int i = start; i < end; i++)
        {
            int move = _moves[i];
            if (move == ttMove) _scores[i] = TableMoveScore;
            else if (!SearchBoard.IsQuiet(move)) _scores[i] = ScoreTactical(move);
            else if (move == killer1) _scores[i] = KillerScore + 1;
            else if (move == killer2) _scores[i] = KillerScore;
            else _scores[i] = HistoryMax + _history[historyBase + (move & 4095)];
        }
    }

    private int ScoreTactical(int move)
    {
        int victim = _board.Squares[SearchBoard.To(move)];
        int attacker = _board.Squares[SearchBoard.From(move)] % 6;
        int gain = victim != SearchBoard.Empty ? SearchBoard.SeeValue[victim % 6]
            : SearchBoard.IsCapture(move) ? 100 : 0;

        if (SearchBoard.IsPromotion(move))
        {
            // Les sous-promotions ne servent qu'exceptionnellement : en dernier.
            if (SearchBoard.PromotionType(move) != SearchBoard.Queen) return gain - CaptureScore;
            gain += 900;
        }

        int order = gain * 8 - attacker;
        return _board.SeeAtLeast(move, 0) ? CaptureScore + order : order - CaptureScore;
    }

    private int PickNext(int from, int end)
    {
        int best = from;
        for (int i = from + 1; i < end; i++)
            if (_scores[i] > _scores[best]) best = i;

        if (best != from)
        {
            (_moves[from], _moves[best]) = (_moves[best], _moves[from]);
            (_scores[from], _scores[best]) = (_scores[best], _scores[from]);
        }
        return _moves[from];
    }

    private void RewardQuiet(int move, int start, int index, int ply, int side, int depth)
    {
        if (_killers[ply * 2] != move)
        {
            _killers[ply * 2 + 1] = _killers[ply * 2];
            _killers[ply * 2] = move;
        }

        int bonus = Math.Min(depth * depth * 16, 1600);
        UpdateHistory(side, move, bonus);
        // Les coups calmes essayés avant celui-ci étaient mal classés.
        for (int i = start; i < index; i++)
            if (SearchBoard.IsQuiet(_moves[i])) UpdateHistory(side, _moves[i], -bonus);
    }

    private void UpdateHistory(int side, int move, int bonus)
    {
        ref int value = ref _history[side * 4096 + (move & 4095)];
        value += bonus - value * Math.Abs(bonus) / HistoryMax;
    }

    // ── Table de transposition ───────────────────────────────────────────────
    // Les scores de mat y sont stockés relativement au nœud, pas à la racine.

    private void Store(ref TTEntry entry, int move, int score, int depth, int ply, int bound)
    {
        bool samePosition = entry.Key == _board.Key;
        if (samePosition && move == 0) move = entry.Move;
        if (bound != BoundExact && entry.Age == _age && entry.Depth > depth + (samePosition ? 3 : 6)) return;

        entry.Key = _board.Key;
        entry.Move = (ushort)move;
        entry.Score = (short)(score >= MateBound ? score + ply : score <= -MateBound ? score - ply : score);
        entry.Depth = (byte)depth;
        entry.Bound = (byte)bound;
        entry.Age = _age;
    }

    private static int FromTable(int score, int ply)
        => score >= MateBound ? score - ply : score <= -MateBound ? score + ply : score;

    // ── Conversion vers les types du jeu ─────────────────────────────────────

    private static Move ToGameMove(int move)
    {
        Position from = ToPosition(SearchBoard.From(move)), to = ToPosition(SearchBoard.To(move));
        if (SearchBoard.IsPromotion(move))
        {
            return new PawnPromotion(from, to, SearchBoard.PromotionType(move) switch
            {
                SearchBoard.Knight => PieceType.Knight,
                SearchBoard.Bishop => PieceType.Bishop,
                SearchBoard.Rook => PieceType.Rook,
                _ => PieceType.Queen,
            });
        }

        return SearchBoard.Flag(move) switch
        {
            SearchBoard.FlagDouble => new DoublePawn(from, to),
            SearchBoard.FlagCastleK => new Castle(MoveType.CastleKS, from),
            SearchBoard.FlagCastleQ => new Castle(MoveType.CastleQS, from),
            SearchBoard.FlagEnPassant => new EnPassant(from, to),
            _ => new NormalMove(from, to),
        };
    }

    private static Position ToPosition(int sq) => new(7 - (sq >> 3), sq & 7);
}
