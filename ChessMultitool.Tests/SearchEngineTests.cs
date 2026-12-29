using System.Diagnostics;
using ChessLogic;
using ChessLogic.Engine;
using Xunit;

namespace ChessMultitool.Tests;

public sealed class SearchEngineTests
{
    // Valeurs de référence : https://www.chessprogramming.org/Perft_Results
    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq -", 4, 197281)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq -", 3, 97862)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - -", 5, 674624)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq -", 4, 422333)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ -", 3, 62379)]
    public void Perft_MatchesReference_AndRestoresPosition(string fen, int depth, long expected)
    {
        var board = new SearchBoard();
        board.Load(fen);
        var before = (board.Key, board.ScoreMg, board.ScoreEg, board.Phase, board.Occupied);

        Assert.Equal(expected, board.Perft(depth));
        Assert.Equal(before, (board.Key, board.ScoreMg, board.ScoreEg, board.Phase, board.Occupied));
    }

    [Theory]
    [InlineData("r1bqkbnr/pppp1ppp/2n5/4p3/3P4/5N2/PPP1PPPP/RNBQKB1R b KQkq -", "rnbqkb1r/ppp1pppp/5n2/3p4/4P3/2N5/PPPP1PPP/R1BQKBNR w KQkq -")]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - -", "8/4p1p1/8/1r3P1K/kp5R/3P4/2P5/8 b - -")]
    [InlineData("4k3/8/8/8/8/8/8/R3K3 w - -", "r3k3/8/8/8/8/8/8/4K3 b - -")]
    public void Evaluation_IsSymmetricBetweenColors(string fen, string mirrored)
    {
        var a = new SearchBoard();
        var b = new SearchBoard();
        a.Load(fen);
        b.Load(mirrored);

        Assert.Equal(Evaluation.Evaluate(a), Evaluation.Evaluate(b));
    }

    [Theory]
    [InlineData("6k1/5ppp/8/8/8/8/5PPP/R5K1 w - - 0 1", "a1a8")]                               // mat en 1
    [InlineData("2rr3k/pp3pp1/1nnqbN1p/3pN3/2pP4/2P3Q1/PPB4P/R4RK1 w - - 0 1", "g3g6")]        // mat en 2
    [InlineData("rnbqkb1r/pppp1ppp/8/4P3/6n1/7P/PPPNPPP1/R1BQKBNR b KQkq - 0 1", "g4e3")]      // gagne la dame
    public void FindBestMove_SolvesTactics(string fen, string expected)
    {
        var best = new MiniMaxEngine().FindBestMove(Fen.FromFen(fen), depth: 8, timeMs: 10_000);

        Assert.Equal(expected, Uci(best!));
    }

    [Fact]
    public void FindBestMove_WhenWinning_AvoidsThirdRepetition()
    {
        // Les blancs ont une tour de plus ; Tb1 donnerait la nulle par triple répétition.
        var state = Fen.FromFen("7k/6pp/8/8/8/8/6PP/1R5K w - - 0 1");
        for (int i = 0; i < 2; i++)
        {
            Play(state, "b1a1");
            Play(state, "h8g8");
            Play(state, "a1b1");
            Play(state, "g8h8");
        }
        Assert.Contains(state.RepeatedPositions(), p => p.StartsWith("6k1/6pp/8/8/8/8/6PP/R6K"));

        var best = new MiniMaxEngine().FindBestMove(state, depth: 6, timeMs: 10_000)!;
        state.MakeMove(best);

        Assert.True(!state.IsGameOver() || state.Result.Reason == EndReason.Checkmate);
    }

    private static void Play(GameState state, string uci)
        => state.MakeMove(state.AllLegalMovesFor(state.CurrentPlayer).First(m => Uci(m) == uci));

    [Fact]
    public void FindBestMove_ConvertsRookEndgameToCheckmate()
    {
        var engine = new MiniMaxEngine();
        var state = Fen.FromFen("8/8/8/3k4/8/8/8/R3K3 w - - 0 1");

        for (int ply = 0; ply < 80 && !state.IsGameOver(); ply++)
            state.MakeMove(engine.FindBestMove(state, depth: 10, timeMs: 10_000)!);

        Assert.True(state.IsGameOver());
        Assert.Equal(EndReason.Checkmate, state.Result.Reason);
    }

    [Fact]
    public void FindBestMove_AlwaysPlaysLegalMovesInSelfPlay()
    {
        var engine = new MiniMaxEngine();
        var state = new GameState(Player.White, Board.Initial());

        for (int ply = 0; ply < 60 && !state.IsGameOver(); ply++)
        {
            var move = engine.FindBestMove(state, depth: 4, timeMs: 10_000)!;
            Assert.Contains(move, state.AllLegalMovesFor(state.CurrentPlayer), new SameMove());
            state.MakeMove(move);
        }
    }

    [Fact]
    public void FindBestMove_RespectsTimeLimitAndCancellation()
    {
        var engine = new MiniMaxEngine();
        var state = new GameState(Player.White, Board.Initial());

        var clock = Stopwatch.StartNew();
        Assert.NotNull(engine.FindBestMove(state, timeMs: 200));
        Assert.True(clock.ElapsedMilliseconds < 1_000, $"{clock.ElapsedMilliseconds} ms");

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        clock.Restart();
        Assert.NotNull(engine.FindBestMove(state, timeMs: 10_000, cancellationToken: cts.Token));
        Assert.True(clock.ElapsedMilliseconds < 1_000, $"{clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void FindBestMove_ReturnsNullWhenCheckmated()
    {
        var state = Fen.FromFen("R5k1/5ppp/8/8/8/8/8/6K1 b - - 0 1");

        Assert.Null(new MiniMaxEngine().FindBestMove(state, timeMs: 100));
    }

    private static string Uci(Move m)
    {
        static string Sq(Position p) => $"{(char)('a' + p.Column)}{8 - p.Row}";
        return Sq(m.FromPos) + Sq(m.ToPos);
    }

    private sealed class SameMove : IEqualityComparer<Move>
    {
        public bool Equals(Move? a, Move? b)
            => a!.FromPos == b!.FromPos && a.ToPos == b.ToPos && a.Type == b.Type;
        public int GetHashCode(Move m) => HashCode.Combine(m.FromPos, m.ToPos, m.Type);
    }
}
