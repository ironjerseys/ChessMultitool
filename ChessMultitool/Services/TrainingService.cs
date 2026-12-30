using ChessLogic;
using ChessLogic.Training;
using Newtonsoft.Json;

namespace ChessMultitool.Services;

/// <summary>Scan d'un joueur, sauvegarde de son chemin et préparation des leçons.</summary>
public static class TrainingService
{
    private const string PlanKey = "training_plan";
    private const int GamesToScan = 100;  // pour les statistiques
    private const int GamesToAnalyze = 20; // relues par le moteur
    private const int PuzzlesPerLesson = 5;
    private static readonly TimeSpan AnalysisBudget = TimeSpan.FromSeconds(20);

    public static TrainingPlan? Load()
    {
        try { return JsonConvert.DeserializeObject<TrainingPlan>(Preferences.Get(PlanKey, "")); }
        catch (JsonException) { return null; }
    }

    public static void Save(TrainingPlan plan) => Preferences.Set(PlanKey, JsonConvert.SerializeObject(plan));

    public static async Task<TrainingPlan> ScanAsync(GameSource source, string username, IProgress<double> progress, CancellationToken ct)
    {
        var games = source == GameSource.Lichess
            ? await LichessService.GetRecentGamesAsync(username, GamesToScan, ct)
            : await ChessComService.GetRecentGamesAsync(username, GamesToScan, ct);
        if (games.Count == 0)
            throw new InvalidOperationException("No recent games found for this player.");

        // Les erreurs en bullet disent peu de chose : on ne les relit qu'à défaut d'autres parties.
        var toAnalyze = games.OrderBy(g => g.IsBullet).Take(GamesToAnalyze).ToList();
        var mistakes = await Task.Run(() => new GameAnalyzer().Analyze(toAnalyze, AnalysisBudget, progress, ct), ct);

        var plan = TrainingPlanner.Build(username, games, mistakes);
        plan.Source = source;
        plan.KeepProgressFrom(Load());
        Save(plan);
        return plan;
    }

    public static async Task<List<LessonExercise>> CreateLessonAsync(TrainingStep step, int rating)
    {
        if (step.Kind == StepKind.Opening)
        {
            var course = OpeningCourses.ByName(step.Focus) ?? OpeningCourses.All[0];
            return course.Lines.Select(line => LessonExercise.FromLine(line, step.Side)).ToList();
        }

        // La révision prend un puzzle par thème, une étape normale cinq du même. Du plus facile au plus dur.
        var puzzles = await PuzzlesService.EnsurePuzzlesCachedAsync(5000);
        var themes = step.Focus.Split('|');
        int perTheme = step.Kind == StepKind.Review ? 1 : PuzzlesPerLesson;
        return themes
            .SelectMany(theme => puzzles
                .Where(p => p.Themes.Contains(theme))
                .OrderBy(p => Math.Abs(p.Rating - rating)) // proches du niveau du joueur, puis tirés au sort
                .Take(PuzzlesPerLesson * 5)
                .OrderBy(_ => Random.Shared.Next())
                .Take(perTheme))
            .DistinctBy(p => p.Id)
            .OrderBy(p => p.Rating)
            .Select(p => LessonExercise.FromPuzzle(step.Title, p.Fen, p.Moves))
            .ToList();
    }
}
