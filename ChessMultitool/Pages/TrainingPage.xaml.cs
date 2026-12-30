using ChessLogic.Training;
using ChessMultitool.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ChessMultitool;

/// <summary>Page d'accueil : scan du joueur, axes d'amélioration et chemin d'étapes à valider dans l'ordre.</summary>
public partial class TrainingPage : ContentPage
{
    private static readonly Color Gold = Color.FromArgb("#C8963E");
    private static readonly Color Green = Color.FromArgb("#6BCB77");
    private static readonly Color Dark = Color.FromArgb("#111111");
    private static readonly Color LockedFill = Color.FromArgb("#1E1E1E");
    private static readonly Color LockedText = Color.FromArgb("#777777");

    /// <summary>Décalage horizontal des étapes successives, pour dessiner un chemin sinueux.</summary>
    private static readonly int[] Offsets = { 0, 70, 0, -70 };

    /// <summary>Étapes à venir : visibles sur le chemin, pas encore jouables.</summary>
    private static readonly string[] ComingSoon = { "Middlegame plans", "Time management" };

    private TrainingPlan? plan;
    private CancellationTokenSource? scanCts;
    private bool opening;
    private GameSource source;

    public TrainingPage() : this(null) { }

    /// <param name="username">Joueur chess.com ; s'il diffère du dernier joueur scanné, lance son scan.</param>
    public TrainingPage(string? username)
    {
        InitializeComponent();
        plan = TrainingService.Load();
        bool newPlayer = !string.IsNullOrWhiteSpace(username)
            && !(plan?.Source == GameSource.ChessCom
                && string.Equals(username, plan.Username, StringComparison.OrdinalIgnoreCase));
        SelectSource(newPlayer ? GameSource.ChessCom : plan?.Source ?? GameSource.ChessCom);
        UsernameEntry.Text = newPlayer ? username : plan?.Username ?? "";
        if (newPlayer) Loaded += OnLoadedScan;
    }

    private void OnChessComClicked(object sender, EventArgs e) => SelectSource(GameSource.ChessCom);

    private void OnLichessClicked(object sender, EventArgs e) => SelectSource(GameSource.Lichess);

    private void SelectSource(GameSource selected)
    {
        source = selected;
        Style(ChessComBtn, GameSource.ChessCom);
        Style(LichessBtn, GameSource.Lichess);

        void Style(Button button, GameSource value)
        {
            bool active = value == source;
            button.BackgroundColor = LockedFill;
            button.TextColor = active ? Gold : Color.FromArgb("#AAAAAA");
            button.BorderColor = active ? Gold : Colors.Transparent;
            button.BorderWidth = active ? 1 : 0;
            SemanticProperties.SetDescription(button, active ? $"{button.Text}, selected" : button.Text);
        }
    }

    private static string SiteName(GameSource site) => site == GameSource.Lichess ? "Lichess" : "Chess.com";

    private void OnLoadedScan(object? sender, EventArgs e)
    {
        Loaded -= OnLoadedScan;
        OnScanClicked(this, EventArgs.Empty);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        BackBtn.IsVisible = Navigation.NavigationStack.Count > 1; // ouverte depuis Stats, pas comme accueil
        ReloadPlan();
        ShowPlan();
    }

    /// <summary>Une leçon a pu être validée, ou un autre joueur scanné depuis la page Stats.</summary>
    private void ReloadPlan()
    {
        if (scanCts != null || TrainingService.Load() is not TrainingPlan saved) return;
        bool otherPlayer = saved.Source != plan?.Source || saved.Username != plan?.Username;
        if (otherPlayer)
        {
            SelectSource(saved.Source);
            UsernameEntry.Text = saved.Username;
        }
        plan = saved;
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        scanCts?.Cancel();
        await Navigation.PopAsync();
    }

    private async void OnScanClicked(object sender, EventArgs e)
    {
        string username = UsernameEntry.Text?.Trim() ?? "";
        if (scanCts != null) return;
        if (username.Length == 0)
        {
            StatusLabel.Text = $"Enter your {SiteName(source)} username first.";
            return;
        }

        using var cts = new CancellationTokenSource();
        scanCts = cts;
        var site = source;
        SetScanInputsEnabled(false);
        PlanContainer.IsVisible = false;
        ScanProgress.Progress = 0;
        ScanProgress.IsVisible = true;
        StatusLabel.Text = "Downloading your recent games…";
        try
        {
            var progress = new Progress<double>(value =>
            {
                ScanProgress.Progress = value;
                if (scanCts != null) StatusLabel.Text = "Looking for your mistakes…";
            });
            plan = await TrainingService.ScanAsync(site, username, progress, cts.Token);
            scanCts = null;
            StatusLabel.Text = $"Based on {plan.Username}'s last {plan.GamesScanned} games on {SiteName(site)}.";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (InvalidOperationException ex) { StatusLabel.Text = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            StatusLabel.Text = $"{SiteName(site)} can't be reached. Check your connection and try again.";
        }
        finally
        {
            scanCts = null;
            ScanProgress.IsVisible = false;
            SetScanInputsEnabled(true);
            ShowPlan();
        }
    }

    private void SetScanInputsEnabled(bool enabled)
        => ScanBtn.IsEnabled = UsernameEntry.IsEnabled = ChessComBtn.IsEnabled = LichessBtn.IsEnabled = enabled;

    private void ShowPlan()
    {
        if (plan == null || scanCts != null) return;
        PlanContainer.IsVisible = true;
        ScanBtn.Text = "Rescan";

        WeaknessList.Children.Clear();
        foreach (var weakness in plan.Weaknesses)
            WeaknessList.Children.Add(CreateWeaknessCard(weakness));

        int done = plan.Steps.Count(s => s.Completed);
        PathStatusLabel.Text = plan.IsFinished
            ? "Path complete! Play a few games, then rescan to get a new one."
            : $"{plan.Username} ({SiteName(plan.Source)}): {done} of {plan.Steps.Count} steps completed.";
        DrawPath(plan);
    }

    private static View CreateWeaknessCard(Weakness weakness) => new Border
    {
        BackgroundColor = Color.FromArgb("#1A1A1A"),
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 12 },
        Padding = new Thickness(16, 12),
        Content = new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label { Text = weakness.Title, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#EEEEEE") },
                new Label { Text = weakness.Detail, FontSize = 13, TextColor = Color.FromArgb("#AAAAAA") }
            }
        }
    };

    private void DrawPath(TrainingPlan current)
    {
        PathContainer.Children.Clear();
        int total = current.Steps.Count + ComingSoon.Length;
        for (int i = 0; i < total; i++)
        {
            if (i < current.Steps.Count)
            {
                var step = current.Steps[i];
                bool unlocked = current.IsUnlocked(i);
                PathContainer.Children.Add(CreateNode(i, step.Title, Icon(step.Kind), step.Completed, unlocked, step));
            }
            else
            {
                PathContainer.Children.Add(CreateNode(i, ComingSoon[i - current.Steps.Count], "♜", false, false, null));
            }

            if (i < total - 1)
                AddConnector(i, i < current.Steps.Count && current.Steps[i].Completed);
        }
    }

    private static string Icon(StepKind kind) => kind switch
    {
        StepKind.Opening => "♞",
        StepKind.Tactics => "♛",
        StepKind.Review => "★",
        _ => "♚"
    };

    private View CreateNode(int index, string title, string icon, bool completed, bool unlocked, TrainingStep? step)
    {
        string subtitle = step == null ? "Coming soon"
            : completed ? "Completed, tap to practice"
            : unlocked ? "Tap to start"
            : "Complete the previous step";

        var circle = new Border
        {
            WidthRequest = 84,
            HeightRequest = 84,
            HorizontalOptions = LayoutOptions.Center,
            BackgroundColor = completed ? Green : unlocked ? Gold : LockedFill,
            Stroke = completed || unlocked ? Colors.Transparent : Color.FromArgb("#333333"),
            StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = 42 },
            Content = new Label
            {
                Text = completed ? "✓" : icon,
                FontSize = 38,
                TextColor = completed || unlocked ? Dark : LockedText,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            }
        };

        var node = new VerticalStackLayout
        {
            Spacing = 4,
            WidthRequest = 180,
            HorizontalOptions = LayoutOptions.Center,
            TranslationX = Offsets[index % Offsets.Length],
            Children =
            {
                circle,
                new Label
                {
                    Text = title, FontSize = 15, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 6, 0, 0),
                    TextColor = completed || unlocked ? Color.FromArgb("#EEEEEE") : LockedText,
                    HorizontalTextAlignment = TextAlignment.Center
                },
                new Label
                {
                    Text = subtitle, FontSize = 12, HorizontalTextAlignment = TextAlignment.Center,
                    TextColor = unlocked && !completed ? Gold : LockedText
                }
            }
        };
        SemanticProperties.SetDescription(node, $"{title}. {subtitle}");

        if (step != null && unlocked)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await OpenLessonAsync(step);
            node.GestureRecognizers.Add(tap);
        }
        return node;
    }

    /// <summary>Pointillés entre une étape et la suivante.</summary>
    private void AddConnector(int index, bool completed)
    {
        double from = Offsets[index % Offsets.Length], to = Offsets[(index + 1) % Offsets.Length];
        const int dots = 3;
        for (int d = 1; d <= dots; d++)
            PathContainer.Children.Add(new BoxView
            {
                WidthRequest = 8,
                HeightRequest = 8,
                CornerRadius = 4,
                Color = completed ? Green : Color.FromArgb("#333333"),
                BackgroundColor = Colors.Transparent, // sinon le style global dessine un carré gris derrière
                HorizontalOptions = LayoutOptions.Center,
                Margin = new Thickness(0, d == 1 ? 12 : 5, 0, d == dots ? 12 : 5),
                TranslationX = from + (to - from) * d / (dots + 1)
            });
    }

    private async Task OpenLessonAsync(TrainingStep step)
    {
        if (opening || plan == null) return;
        opening = true;
        try
        {
            var current = plan;
            var exercises = await TrainingService.CreateLessonAsync(step, current.Rating);
            if (exercises.Count == 0)
            {
                StatusLabel.Text = "This lesson couldn't be loaded.";
                return;
            }
            await Navigation.PushAsync(new LessonPage(step.Title, exercises, () =>
            {
                step.Completed = true;
                TrainingService.Save(current);
            }));
        }
        finally { opening = false; }
    }
}
