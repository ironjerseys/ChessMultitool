using ChessLogic;
using ChessLogic.Training;

namespace ChessMultitool;

/// <summary>Une leçon : lignes d'ouverture à rejouer ou puzzles à résoudre.</summary>
public partial class LessonPage : ContentPage
{
    private static readonly Color Neutral = Color.FromArgb("#CCCCCC");
    private static readonly Color Good = Color.FromArgb("#6BCB77");
    private static readonly Color Bad = Color.FromArgb("#FF6B6B");
    private static readonly TimeSpan OpponentDelay = TimeSpan.FromMilliseconds(450);

    private readonly LessonSession session;
    private readonly Action onCompleted;
    private bool closed;

    public LessonPage(string title, IReadOnlyList<LessonExercise> exercises, Action onCompleted)
    {
        InitializeComponent();
        session = new LessonSession(exercises);
        this.onCompleted = onCompleted;
        Title = title;
        BoardArea.MoveChosen += OnMoveChosen;
        _ = StartExerciseAsync();
    }

    protected override void OnDisappearing()
    {
        closed = true;
        base.OnDisappearing();
    }

    private bool BlackAtBottom => session.Current.Side == Player.Black;

    private async Task StartExerciseAsync()
    {
        TitleLabel.Text = session.Current.Title;
        TurnLabel.Text = $"You play {session.Current.Side}";
        ContinueBtn.IsVisible = false;
        HintBtn.IsVisible = true;
        UpdateProgress();
        BoardArea.Show(session.State, BlackAtBottom);
        await PlayOpponentAsync();
    }

    private void UpdateProgress()
    {
        LessonProgress.Progress = session.Completed / (double)session.Total;
        CountLabel.Text = $"{session.Completed}/{session.Total}";
    }

    /// <summary>Joue la réponse adverse après un court délai, puis rend la main au joueur.</summary>
    private async Task PlayOpponentAsync()
    {
        BoardArea.AcceptsMoves = HintBtn.IsEnabled = false;
        if (!session.PlayerToMove)
        {
            await Task.Delay(OpponentDelay);
            if (closed) return;
            var move = session.PlayOpponentMove();
            BoardArea.Show(session.State, BlackAtBottom, move);
        }
        Feedback("Find the best move.", Neutral);
        BoardArea.AcceptsMoves = HintBtn.IsEnabled = true;
    }

    private async void OnMoveChosen(Move move)
    {
        switch (session.Answer(move))
        {
            case LessonAnswer.Wrong:
                ShowExpectedMove();
                Feedback("Not quite. Play the highlighted move; you'll retry this one later.", Bad);
                break;

            case LessonAnswer.OtherLine:
                Feedback($"Good move, but it leads to another line. Here: {session.Current.Title}.", Neutral);
                break;

            case LessonAnswer.Correct:
                BoardArea.Show(session.State, BlackAtBottom, move);
                await PlayOpponentAsync();
                break;

            case LessonAnswer.ExerciseDone:
                BoardArea.Show(session.State, BlackAtBottom, move);
                BoardArea.AcceptsMoves = false;
                FinishExercise();
                break;
        }
    }

    private void FinishExercise()
    {
        bool failed = session.Failed;
        session.Advance();
        UpdateProgress();
        HintBtn.IsVisible = false;
        ContinueBtn.IsVisible = true;

        if (session.IsDone)
        {
            onCompleted();
            Feedback("Step completed!", Good);
            ContinueBtn.Text = "Back to the path";
        }
        else if (failed) Feedback("Got it. It will come back at the end.", Neutral);
        else Feedback("Well done!", Good);
    }

    private void OnHintClicked(object sender, EventArgs e)
    {
        session.UseHint();
        ShowExpectedMove();
        Feedback("Play the highlighted move; you'll retry this one later.", Neutral);
    }

    private void ShowExpectedMove()
    {
        if (San.FromUci(session.State, session.ExpectedMove) is Move expected)
            BoardArea.ShowHint(expected.FromPos, expected.ToPos);
    }

    private async void OnContinueClicked(object sender, EventArgs e)
    {
        if (session.IsDone) await Navigation.PopAsync();
        else await StartExerciseAsync();
    }

    private async void OnCloseClicked(object sender, EventArgs e) => await Navigation.PopAsync();

    private void Feedback(string text, Color color)
    {
        FeedbackLabel.Text = text;
        FeedbackLabel.TextColor = color;
    }
}
