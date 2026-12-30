using ChessLogic;
using ChessLogic.Training;
using Xunit;

namespace ChessMultitool.Tests;

public sealed class TrainingTests
{
    [Theory]
    [InlineData("Caro-Kann-Defense-Advance-Variation-3...Bf5", "Caro-Kann Defense")]
    [InlineData("Queens-Pawn-Opening-Accelerated-London-System", "London System")]
    [InlineData("Semi-Slav-Defense", null)]
    [InlineData("Alekhine-Defense", "Alekhine's Defense")]
    public void BySlug_FindsCourse(string slug, string? expected)
        => Assert.Equal(expected, OpeningCourses.BySlug(slug)?.Name);

    [Fact]
    public void ParsePgn_KeepsOnlyMoves()
    {
        const string pgn = "[Event \"Live Chess\"]\n[ECOUrl \"https://www.chess.com/openings/Caro-Kann-Defense\"]\n\n"
            + "1. e4 {[%clk 0:03:00]} 1... c6 {[%clk 0:02:59.1]} 2. d4 {[%clk 0:02:58]} 2... d5 {[%clk 0:02:57]} 1-0\n";

        Assert.Equal(new[] { "e4", "c6", "d4", "d5" }, PlayedGame.ParseMoves(pgn));
        Assert.Equal("Caro-Kann-Defense", PlayedGame.ParseOpeningSlug(pgn));
    }

    [Theory]
    [InlineData("4k3/8/8/8/8/2N3N1/8/4K3 w - -", "Nge4", "g3e4")]
    [InlineData("4k3/8/8/R7/8/8/8/R3K3 w - -", "R1a3", "a1a3")]
    [InlineData("3rk3/4P3/8/8/8/8/8/4K3 w - -", "exd8=N", "e7d8n")]
    [InlineData("4k3/8/8/8/8/8/8/R3K3 w Q -", "O-O-O", "e1c1")]
    public void San_ResolvesAmbiguityPromotionAndCastling(string fen, string san, string uci)
        => Assert.Equal(uci, San.ToUci(San.Find(Fen.FromFen(fen), san)!));

    [Fact]
    public void Analyzer_FindsBlunderAllowingMate()
    {
        var game = new PlayedGame { Side = Player.White, Moves = "a3 e5 h3 d5 a4 Bc5 f3 Nf6 g4 Bxg1 Rxg1 Nxg4 hxg4 Qh4+".Split(' ') };
        var report = new GameAnalyzer().Analyze(new[] { game }, TimeSpan.FromSeconds(20));

        Assert.Equal(1, report.Games);
        Assert.True(report.Blunders >= 1);
    }

    [Fact]
    public void Planner_PicksWeakestOpening_AndOrdersSteps()
    {
        var games = Repeat(6, "Caro-Kann-Defense", Player.Black, 0)
            .Concat(Repeat(6, "Italian-Game", Player.White, 1)).ToList();
        var mistakes = new MistakeReport { Games = 5, Blunders = 7 };
        mistakes.Tactics["hangingPiece"] = 4;
        mistakes.Tactics["fork"] = 2;
        mistakes.Endgames["pawnEndgame"] = new EndgameStats { Games = 3, Points = 0 };

        var plan = TrainingPlanner.Build("someone", games, mistakes);

        Assert.Equal(12, plan.Steps.Count);
        Assert.Equal(new[] { StepKind.Opening, StepKind.Tactics, StepKind.Endgame, StepKind.Tactics }, plan.Steps.Take(4).Select(s => s.Kind));
        Assert.Equal(new[] { "Caro-Kann Defense", "hangingPiece", "pawnEndgame", "fork", "Italian Game" }, plan.Steps.Take(5).Select(s => s.Focus));
        Assert.Equal(StepKind.Review, plan.Steps[^1].Kind);
        Assert.Equal(Player.Black, plan.Steps[0].Side);
        Assert.Contains(plan.Weaknesses, w => w.Title == "Playing Black");
        Assert.Equal(new[] { true, false, false }, Enumerable.Range(0, 3).Select(plan.IsUnlocked));

        plan.Steps[0].Completed = true;
        Assert.True(plan.IsUnlocked(1));

        var rescan = TrainingPlanner.Build("Someone", games, mistakes);
        rescan.KeepProgressFrom(plan);
        Assert.Equal(new[] { true, false, false }, rescan.Steps.Take(3).Select(s => s.Completed));
    }

    [Fact]
    public void KeepProgress_IgnoresPlanFromAnotherSite()
    {
        var games = Repeat(5, "French-Defense", Player.Black, 0).ToList();
        var chessCom = TrainingPlanner.Build("someone", games, new MistakeReport());
        chessCom.Steps[0].Completed = true;
        var lichess = TrainingPlanner.Build("someone", games, new MistakeReport());
        lichess.Source = GameSource.Lichess;

        lichess.KeepProgressFrom(chessCom);

        Assert.DoesNotContain(lichess.Steps, s => s.Completed);
    }

    private const string LichessLoss = """
        {"variant":"standard","speed":"blitz","lastMoveAt":1798555799593,"status":"outoftime","winner":"white",
        "players":{"white":{"user":{"name":"Other","id":"other"},"rating":1900},"black":{"user":{"name":"SomeOne","id":"someone"},"rating":1832}},
        "opening":{"eco":"D35","name":"Queen's Gambit Declined: Exchange Variation"},"moves":"d4 d5 c4 e6"}
        """;

    [Fact]
    public void Lichess_ParsesGameFromPlayerSide()
    {
        var game = LichessGames.Parse(LichessLoss, "someone")!;

        Assert.Equal((Player.Black, 0.0, true, false, 1832),
            (game.Side, game.Points, game.LostOnTime, game.IsBullet, game.Rating));
        Assert.Equal("Queen's Gambit Declined", OpeningCourses.BySlug(game.OpeningSlug)!.Name);
        Assert.Equal(new[] { "d4", "d5", "c4", "e6" }, game.Moves);
    }

    [Fact]
    public void Lichess_HandlesDrawsAnonymousOpponentsAndVariants()
    {
        const string draw = """{"variant":"standard","speed":"rapid","lastMoveAt":1,"status":"draw","players":{"white":{"user":{"name":"me"}},"black":{"aiLevel":3}},"moves":"e4 e5"}""";

        Assert.Equal(0.5, LichessGames.Parse(draw, "Me")!.Points);
        Assert.Null(LichessGames.Parse(draw.Replace("standard", "atomic"), "me"));
        Assert.Null(LichessGames.Parse(draw, "stranger"));
    }

    [Fact]
    public void Planner_WithoutData_StillGivesTwelveDistinctSteps()
    {
        var plan = TrainingPlanner.Build("x", Array.Empty<PlayedGame>(), new MistakeReport());

        Assert.Equal(12, plan.Steps.Select(s => (s.Kind, s.Focus, s.Side)).Distinct().Count());
        Assert.All(plan.Steps.Where(s => s.Kind == StepKind.Opening), s => Assert.NotNull(OpeningCourses.ByName(s.Focus)));
        Assert.Empty(plan.Weaknesses);
    }

    [Theory]
    [InlineData("d4 d5 Nf3 Nc6 Bg5 f6", "Queens-Pawn-Game-Chigorin-Variation", "Torre Attack")]
    [InlineData("d4 d5 Bf4 Nf6 Nf3 e6", "Queens-Pawn-Game-Accelerated-London-System", "London System")]
    [InlineData("e4 c6 Nf3 d5 exd5 cxd5", "Caro-Kann-Defense", "Caro-Kann Two Knights")]
    [InlineData("e4 c6 Nc3 d5 d4 dxe4", "Caro-Kann-Defense", "Caro-Kann Defense")]
    [InlineData("e4 c6", "Caro-Kann-Defense-Two-Knights-Attack", "Caro-Kann Two Knights")]
    public void For_UsesMovesWhenTheNameIsTooVague(string moves, string slug, string expected)
        => Assert.Equal(expected, OpeningCourses.For(new PlayedGame { Moves = moves.Split(' '), OpeningSlug = slug })?.Name);

    [Fact]
    public void Planner_PicksWeakest_ThenOtherColor_ThenNextWeakest()
    {
        var games = Repeat(6, "Slav-Defense", Player.Black, 0)
            .Concat(Repeat(12, "Caro-Kann-Defense", Player.Black, 1))
            .Concat(Repeat(5, "French-Defense", Player.Black, 0.2))
            .Concat(Repeat(9, "Torre-Attack", Player.White, 1)).ToList();

        var openings = TrainingPlanner.Build("x", games, new MistakeReport()).Steps.Where(s => s.Kind == StepKind.Opening);

        Assert.Equal(new[] { "Slav Defense", "Torre Attack", "French Defense" }, openings.Select(s => s.Focus));
    }

    [Fact]
    public void CompletedStep_StaysUnlockedWhenItsPlaceChanges()
    {
        var plan = TrainingPlanner.Build("x", Array.Empty<PlayedGame>(), new MistakeReport());
        plan.Steps[4].Completed = true;

        Assert.True(plan.IsUnlocked(4));
        Assert.False(plan.IsUnlocked(3));
    }

    [Fact]
    public void Session_FailedExerciseComesBack_ThenLessonCompletes()
    {
        var lines = OpeningCourses.ByName("Caro-Kann Defense")!.Lines;
        var session = new LessonSession(lines.Select(l => LessonExercise.FromLine(l, Player.Black)).ToList());

        session.PlayOpponentMove();
        Assert.Equal(LessonAnswer.Wrong, session.Answer(San.Find(session.State, "a6")!));
        PlayExercise(session);
        Assert.Equal(0, session.Completed);

        for (int i = 0; i < lines.Length; i++) PlayExercise(session);
        Assert.True(session.IsDone);
    }

    [Fact]
    public void Session_AcceptsMoveOfAnotherLineWithoutFailing()
    {
        var lines = OpeningCourses.ByName("Caro-Kann Defense")!.Lines;
        var session = new LessonSession(lines.Select(l => LessonExercise.FromLine(l, Player.White)).ToList());
        foreach (string san in new[] { "e4", "d4" })
        {
            session.Answer(San.Find(session.State, san)!);
            session.PlayOpponentMove();
        }

        Assert.Equal(LessonAnswer.OtherLine, session.Answer(San.Find(session.State, "Nc3")!));
        Assert.False(session.Failed);
    }

    [Fact]
    public void Session_AcceptsAnyCheckmate()
    {
        // Solution prévue Ta8#, mais Tb8# mate aussi.
        var exercise = LessonExercise.FromPuzzle("Mate", "7k/5ppp/8/8/8/8/8/RR4K1 b - - 0 1", "h8g8 a1a8");
        var session = new LessonSession(new[] { exercise });
        session.PlayOpponentMove();

        Assert.Equal(LessonAnswer.ExerciseDone, session.Answer(San.Find(session.State, "Rb8")!));
    }

    private static void PlayExercise(LessonSession session)
    {
        while (true)
        {
            session.PlayOpponentMove();
            if (session.Answer(San.FromUci(session.State, session.ExpectedMove)!) != LessonAnswer.ExerciseDone) continue;
            session.Advance();
            return;
        }
    }

    private static IEnumerable<PlayedGame> Repeat(int n, string slug, Player side, double points)
        => Enumerable.Range(0, n).Select(_ => new PlayedGame { OpeningSlug = slug, Side = side, Points = points, Rating = 900 });
}

/// <summary>Classe séparée pour s'exécuter en parallèle des autres tests.</summary>
public sealed class OpeningCourseTests
{
    public static IEnumerable<object[]> AllLines()
        => OpeningCourses.All.SelectMany(c => c.Lines.Select(l => new object[] { c.Name, l.Name }));

    [Theory]
    [MemberData(nameof(AllLines))]
    public void OpeningLines_AreLegalAndPlayable(string course, string lineName)
    {
        var line = OpeningCourses.ByName(course)!.Lines.Single(l => l.Name == lineName);
        var state = new GameState(Player.White, Board.Initial());
        foreach (string uci in LessonExercise.FromLine(line, Player.White).Moves)
            state.MakeMove(San.FromUci(state, uci)!);

        // Aucune ligne enseignée ne doit mener à une position perdante (gambits compris).
        int score = 0;
        new MiniMaxEngine().FindBestMove(state, depth: 7, timeMs: 5_000, onEvaluated: (_, s) => score = s);
        Assert.InRange(score, -170, 170);
    }
}
