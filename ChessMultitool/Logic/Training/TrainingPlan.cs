namespace ChessLogic.Training;

/// <summary>Site d'où viennent les parties.</summary>
public enum GameSource { ChessCom, Lichess }

public enum StepKind { Opening, Tactics, Endgame }

/// <summary>Une étape du chemin d'entraînement.</summary>
public sealed class TrainingStep
{
    public StepKind Kind { get; set; }
    /// <summary>Nom du cours d'ouverture, ou thème de puzzle Lichess.</summary>
    public string Focus { get; set; } = "";
    /// <summary>Camp à jouer (ouvertures uniquement).</summary>
    public Player Side { get; set; }
    public string Title { get; set; } = "";
    public bool Completed { get; set; }
}

/// <summary>Un axe d'amélioration présenté au joueur.</summary>
public sealed class Weakness
{
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
}

/// <summary>Résultat d'un scan : constats et chemin à suivre. Sérialisé tel quel.</summary>
public sealed class TrainingPlan
{
    public GameSource Source { get; set; }
    public string Username { get; set; } = "";
    public int Rating { get; set; }
    public int GamesScanned { get; set; }
    public List<Weakness> Weaknesses { get; set; } = new();
    public List<TrainingStep> Steps { get; set; } = new();

    public bool IsFinished => Steps.All(s => s.Completed);

    /// <summary>Une étape s'ouvre quand toutes les précédentes sont validées.</summary>
    public bool IsUnlocked(int index) => Steps.Take(index).All(s => s.Completed);

    /// <summary>Garde les étapes déjà validées si le même point ressort, sauf si le chemin précédent était fini.</summary>
    public void KeepProgressFrom(TrainingPlan? previous)
    {
        if (previous == null || previous.IsFinished || previous.Source != Source
            || !string.Equals(previous.Username, Username, StringComparison.OrdinalIgnoreCase)) return;
        foreach (var step in Steps)
            step.Completed = previous.Steps.Any(p => p.Completed && p.Kind == step.Kind
                && p.Focus == step.Focus && p.Side == step.Side);
    }
}

/// <summary>Transforme les parties scannées en axes d'amélioration et en chemin.</summary>
public static class TrainingPlanner
{
    private const int MinOpeningGames = 3;

    public static TrainingPlan Build(string username, IReadOnlyList<PlayedGame> games, MistakeReport mistakes)
    {
        var plan = new TrainingPlan
        {
            Username = username,
            GamesScanned = games.Count,
            Rating = games.OrderByDescending(g => g.EndedAt).FirstOrDefault()?.Rating ?? 1000,
        };

        AddOpening(plan, games);
        AddTactics(plan, mistakes);
        AddEndgame(plan, mistakes);
        AddTimeTrouble(plan, games);
        AddColorGap(plan, games);
        return plan;
    }

    private static void AddOpening(TrainingPlan plan, IReadOnlyList<PlayedGame> games)
    {
        var groups = games
            .Select(g => (Game: g, Course: OpeningCourses.BySlug(g.OpeningSlug)))
            .Where(x => x.Course != null)
            .GroupBy(x => (x.Course!.Name, x.Game.Side))
            .Select(g => (g.Key.Name, g.Key.Side, Games: g.Count(), Rate: g.Average(x => x.Game.Points)))
            .ToList();

        // Un mauvais score pèse d'autant plus qu'il repose sur beaucoup de parties.
        var ranked = groups.OrderByDescending(g => (0.5 - g.Rate) * g.Games / (g.Games + 4)).ToList();
        var weakest = ranked.FirstOrDefault(g => g.Games >= MinOpeningGames);
        if (weakest.Name == null) weakest = ranked.FirstOrDefault();

        if (weakest.Name == null)
        {
            AddStep(plan, StepKind.Opening, "Italian Game", Player.White, "Italian Game as White",
                "No recurring opening found in your games, so start with a classic.");
            return;
        }

        AddStep(plan, StepKind.Opening, weakest.Name, weakest.Side, $"{weakest.Name} as {weakest.Side}",
            $"{(weakest.Rate < 0.5 ? "Your weakest opening" : "Your opening with the most room to improve")}: "
            + $"{Percent(weakest.Rate)} score over {Count(weakest.Games, "game")}.");
    }

    private static void AddTactics(TrainingPlan plan, MistakeReport mistakes)
    {
        var worst = mistakes.Tactics.OrderByDescending(t => t.Value).FirstOrDefault();
        string theme = worst.Key ?? "fork";
        string detail = $"{Count(mistakes.Blunders, "serious mistake")} in {Count(mistakes.Games, "analyzed game")}";
        detail += theme switch
        {
            _ when worst.Key == null => ". Keep your tactics sharp.",
            "mate" => $", {worst.Value} allowing a forced mate.",
            "hangingPiece" => $", {worst.Value} leaving material to be captured.",
            _ => $", {worst.Value} allowing a double attack.",
        };
        AddStep(plan, StepKind.Tactics, theme, Player.None, ThemeName(theme), detail);
    }

    private static void AddEndgame(TrainingPlan plan, MistakeReport mistakes)
    {
        var worst = mistakes.Endgames
            .Where(e => e.Value.Points < e.Value.Games || e.Value.Blunders > 0)
            .OrderByDescending(e => e.Value.Games - e.Value.Points + e.Value.Blunders)
            .FirstOrDefault();
        string theme = worst.Key ?? "rookEndgame";
        string detail = worst.Key == null
            ? "No clear weakness in your recent games, so practice the most common endgame."
            : $"{Percent(worst.Value.Points / worst.Value.Games)} score in {Count(worst.Value.Games, "game")} reaching it, "
              + $"with {Count(worst.Value.Blunders, "serious mistake")}.";
        AddStep(plan, StepKind.Endgame, theme, Player.None, ThemeName(theme), detail);
    }

    private static void AddTimeTrouble(TrainingPlan plan, IReadOnlyList<PlayedGame> games)
    {
        int losses = games.Count(g => g.Points == 0), onTime = games.Count(g => g.LostOnTime);
        if (onTime >= 3 && onTime * 4 >= losses)
            plan.Weaknesses.Add(new Weakness
            {
                Title = "Time management",
                Detail = $"{onTime} of your {losses} losses were on time.",
            });
    }

    private static void AddColorGap(TrainingPlan plan, IReadOnlyList<PlayedGame> games)
    {
        var white = games.Where(g => g.Side == Player.White).ToList();
        var black = games.Where(g => g.Side == Player.Black).ToList();
        if (white.Count < 5 || black.Count < 5) return;

        double w = white.Average(g => g.Points), b = black.Average(g => g.Points);
        if (Math.Abs(w - b) < 0.15) return;
        plan.Weaknesses.Add(new Weakness
        {
            Title = w < b ? "Playing White" : "Playing Black",
            Detail = $"{Percent(w)} score as White, {Percent(b)} as Black.",
        });
    }

    private static void AddStep(TrainingPlan plan, StepKind kind, string focus, Player side, string title, string detail)
    {
        plan.Steps.Add(new TrainingStep { Kind = kind, Focus = focus, Side = side, Title = title });
        plan.Weaknesses.Add(new Weakness { Title = title, Detail = detail });
    }

    private static string ThemeName(string theme) => theme switch
    {
        "mate" => "Checkmate patterns",
        "hangingPiece" => "Hanging pieces",
        "fork" => "Forks",
        "queenEndgame" => "Queen endgames",
        "rookEndgame" => "Rook endgames",
        "bishopEndgame" => "Bishop endgames",
        "knightEndgame" => "Knight endgames",
        "pawnEndgame" => "Pawn endgames",
        _ => theme,
    };

    private static string Percent(double rate) => $"{Math.Round(rate * 100)}%";
    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";
}
