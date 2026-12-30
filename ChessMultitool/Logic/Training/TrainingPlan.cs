namespace ChessLogic.Training;

/// <summary>Site d'où viennent les parties.</summary>
public enum GameSource { ChessCom, Lichess }

public enum StepKind { Opening, Tactics, Endgame, Review }

/// <summary>Une étape du chemin d'entraînement.</summary>
public sealed class TrainingStep
{
    public StepKind Kind { get; set; }
    /// <summary>Nom du cours d'ouverture, ou thèmes de puzzle Lichess séparés par "|".</summary>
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

    /// <summary>Une étape s'ouvre quand toutes les précédentes sont validées ; une fois validée, elle le reste.</summary>
    public bool IsUnlocked(int index) => Steps[index].Completed || Steps.Take(index).All(s => s.Completed);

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
    private const int Openings = 3, Tactics = 5, Endgames = 3;

    // Complètent le chemin quand les parties ne révèlent pas assez de points faibles.
    private static readonly (string Name, Player Side)[] DefaultOpenings =
    {
        ("Italian Game", Player.White), ("Caro-Kann Defense", Player.Black), ("Queen's Gambit Declined", Player.Black),
    };
    private static readonly string[] DefaultTactics = { "fork", "hangingPiece", "mate", "defensiveMove", "pin" };
    private static readonly string[] DefaultEndgames = { "rookEndgame", "pawnEndgame", "queenEndgame" };

    public static TrainingPlan Build(string username, IReadOnlyList<PlayedGame> games, MistakeReport mistakes)
    {
        var plan = new TrainingPlan
        {
            Username = username,
            GamesScanned = games.Count,
            Rating = games.OrderByDescending(g => g.EndedAt).FirstOrDefault()?.Rating ?? 1000,
        };

        var openings = new Queue<TrainingStep>(PickOpenings(plan, games));
        var tactics = new Queue<TrainingStep>(PickTactics(plan, mistakes));
        var endgames = new Queue<TrainingStep>(PickEndgames(plan, mistakes));
        var themes = tactics.Concat(endgames).Select(s => s.Focus).ToList();

        // Une tactique sur deux étapes environ : c'est là que se perdent la plupart des parties.
        while (openings.Count + tactics.Count + endgames.Count > 0)
            foreach (var queue in new[] { openings, tactics, endgames, tactics })
                if (queue.TryDequeue(out var step)) plan.Steps.Add(step);
        plan.Steps.Add(new TrainingStep { Kind = StepKind.Review, Focus = string.Join('|', themes), Title = "Mixed review" });

        AddTimeTrouble(plan, games);
        AddColorGap(plan, games);
        return plan;
    }

    /// <summary>L'ouverture la plus faible, la plus jouée avec l'autre couleur, puis les suivantes les plus faibles.</summary>
    private static List<TrainingStep> PickOpenings(TrainingPlan plan, IReadOnlyList<PlayedGame> games)
    {
        var groups = games
            .Select(g => (Game: g, Course: OpeningCourses.For(g)))
            .Where(x => x.Course != null)
            .GroupBy(x => (x.Course!.Name, x.Game.Side))
            .Select(g => (g.Key.Name, g.Key.Side, Games: g.Count(), Rate: g.Average(x => x.Game.Points)))
            .ToList();

        // Un mauvais score pèse d'autant plus qu'il repose sur beaucoup de parties.
        var ranked = groups.OrderByDescending(g => g.Games >= MinOpeningGames)
            .ThenByDescending(g => (0.5 - g.Rate) * g.Games / (g.Games + 4)).ToList();
        var otherColor = groups.Where(g => g.Games >= MinOpeningGames && g.Side != ranked[0].Side)
            .OrderByDescending(g => g.Games).Take(1);
        var picked = ranked.Take(1).Concat(otherColor).Concat(ranked).Distinct().Take(Openings).ToList();

        foreach (var (name, side, count, rate) in picked.Where(g => g.Games >= MinOpeningGames))
            AddWeakness(plan, $"{name} as {side}",
                $"{(rate < 0.5 ? "Below par" : "One of your main openings")}: {Percent(rate)} score over {Count(count, "game")}.");

        return picked.Select(g => (g.Name, g.Side)).Concat(DefaultOpenings).Distinct().Take(Openings)
            .Select(o => new TrainingStep { Kind = StepKind.Opening, Focus = o.Name, Side = o.Side, Title = $"{o.Name} as {o.Side}" })
            .ToList();
    }

    private static List<TrainingStep> PickTactics(TrainingPlan plan, MistakeReport mistakes)
    {
        var found = mistakes.Tactics.OrderByDescending(t => t.Value).ToList();
        if (mistakes.Blunders > 0)
        {
            string detail = $"{Count(mistakes.Blunders, "serious mistake")} in {Count(mistakes.Games, "analyzed game")}";
            if (mistakes.MissedWins > 0) detail += $", {mistakes.MissedWins} from a winning position";
            if (found.Count > 0) detail += $". Most common theme: {ThemeName(found[0].Key).ToLowerInvariant()}";
            AddWeakness(plan, "Tactics", detail + ".");
        }
        return ThemeSteps(StepKind.Tactics, found.Select(t => t.Key).Concat(DefaultTactics), Tactics);
    }

    private static List<TrainingStep> PickEndgames(TrainingPlan plan, MistakeReport mistakes)
    {
        var found = mistakes.Endgames
            .Where(e => e.Value.Points < e.Value.Games || e.Value.Blunders > 0)
            .OrderByDescending(e => e.Value.Games - e.Value.Points + e.Value.Blunders)
            .ToList();
        if (found.Count > 0)
        {
            var (theme, stats) = found[0];
            AddWeakness(plan, ThemeName(theme), $"{Percent(stats.Points / stats.Games)} score in "
                + $"{Count(stats.Games, "game")} reaching one, with {Count(stats.Blunders, "serious mistake")}.");
        }
        return ThemeSteps(StepKind.Endgame, found.Select(e => e.Key).Concat(DefaultEndgames), Endgames);
    }

    private static List<TrainingStep> ThemeSteps(StepKind kind, IEnumerable<string> themes, int count)
        => themes.Distinct().Take(count)
            .Select(t => new TrainingStep { Kind = kind, Focus = t, Title = ThemeName(t) }).ToList();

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

    private static void AddWeakness(TrainingPlan plan, string title, string detail)
        => plan.Weaknesses.Add(new Weakness { Title = title, Detail = detail });

    private static string ThemeName(string theme) => theme switch
    {
        "mate" => "Checkmate patterns",
        "hangingPiece" => "Hanging pieces",
        "fork" => "Forks",
        "pin" => "Pins",
        "defensiveMove" => "Finding the defense",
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
