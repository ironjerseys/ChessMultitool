namespace ChessLogic.Training;

/// <summary>Suite de coups à retrouver pour un camp ; les coups de l'autre camp sont joués automatiquement.</summary>
public sealed record LessonExercise(string Title, string Fen, IReadOnlyList<string> Moves, Player Side)
{
    public const string InitialFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    /// <summary>Une ligne d'ouverture (coups SAN) à jouer du côté indiqué.</summary>
    public static LessonExercise FromLine(OpeningLine line, Player side)
    {
        var state = ChessLogic.Fen.FromFen(InitialFen);
        var moves = new List<string>();
        foreach (string san in line.Moves.Split(' '))
        {
            var move = San.Find(state, san)
                ?? throw new FormatException($"{line.Name}: coup invalide {san}");
            moves.Add(San.ToUci(move));
            state.MakeMove(move);
        }
        return new LessonExercise(line.Name, InitialFen, moves, side);
    }

    /// <summary>Un puzzle Lichess : le premier coup est celui de l'adversaire.</summary>
    public static LessonExercise FromPuzzle(string title, string fen, string moves)
        => new(title, fen, moves.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            ChessLogic.Fen.FromFen(fen).CurrentPlayer.Opponent());
}

public enum LessonAnswer { Wrong, OtherLine, Correct, ExerciseDone }

/// <summary>
/// Déroulé d'une leçon. Un exercice raté (erreur ou indice) revient à la fin :
/// la leçon est validée quand chacun a été réussi sans aide.
/// </summary>
public sealed class LessonSession
{
    private readonly IReadOnlyList<LessonExercise> all;
    private readonly Queue<LessonExercise> queue;
    private int next; // index du prochain coup dans l'exercice

    public LessonSession(IReadOnlyList<LessonExercise> exercises)
    {
        if (exercises.Count == 0) throw new ArgumentException("Leçon vide", nameof(exercises));
        all = exercises;
        queue = new Queue<LessonExercise>(exercises);
        Load();
    }

    public GameState State { get; private set; } = null!;
    public LessonExercise Current => queue.Peek();
    public int Total => all.Count;
    public int Completed => Total - queue.Count;
    public bool IsDone => queue.Count == 0;
    /// <summary>L'exercice en cours devra être refait.</summary>
    public bool Failed { get; private set; }

    public bool PlayerToMove => next < Current.Moves.Count && State.CurrentPlayer == Current.Side;
    public string ExpectedMove => Current.Moves[next];

    private void Load()
    {
        State = Fen.FromFen(Current.Fen);
        next = 0;
        Failed = false;
    }

    /// <summary>Joue le coup adverse attendu, ou renvoie null si c'est au joueur.</summary>
    public Move? PlayOpponentMove()
    {
        if (next >= Current.Moves.Count || PlayerToMove) return null;
        var move = San.FromUci(State, Current.Moves[next])
            ?? throw new FormatException($"Coup illégal dans l'exercice : {Current.Moves[next]}");
        State.MakeMove(move);
        next++;
        return move;
    }

    public LessonAnswer Answer(Move move)
    {
        string uci = San.ToUci(move);
        if (uci != ExpectedMove && !IsCheckmate(move))
        {
            if (BelongsToOtherLine(uci)) return LessonAnswer.OtherLine;
            Failed = true;
            return LessonAnswer.Wrong;
        }

        State.MakeMove(move);
        next++;
        // Fini s'il ne reste aucun coup à trouver (ou au plus une réponse adverse).
        return State.IsGameOver() || next + 1 >= Current.Moves.Count
            ? LessonAnswer.ExerciseDone
            : LessonAnswer.Correct;
    }

    public void UseHint() => Failed = true;

    /// <summary>Passe à l'exercice suivant après un ExerciseDone.</summary>
    public void Advance()
    {
        var finished = queue.Dequeue();
        if (Failed) queue.Enqueue(finished);
        if (!IsDone) Load();
    }

    /// <summary>Tout mat est une bonne réponse, même si ce n'est pas celui de la solution.</summary>
    private bool IsCheckmate(Move move)
    {
        var copy = new GameState(State.CurrentPlayer, State.Board.Copy());
        copy.MakeMove(move);
        return copy.Result?.Reason == EndReason.Checkmate;
    }

    /// <summary>Le coup est-il celui d'une autre ligne de la leçon, depuis la même position ?</summary>
    private bool BelongsToOtherLine(string uci)
        => all.Any(e => e.Fen == Current.Fen && e.Moves.Count > next && e.Moves[next] == uci
            && e.Moves.Take(next).SequenceEqual(Current.Moves.Take(next)));
}
