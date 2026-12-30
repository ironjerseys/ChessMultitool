using ChessLogic;
using ChessMultitool.Logic;

namespace ChessMultitool;

/// <summary>Échiquier interactif : affiche une position et signale les coups légaux choisis par l'utilisateur.</summary>
public class BoardView : ContentView
{
    private static readonly Color TargetColor = new(0.49f, 1f, 0.49f, 0.6f);
    private static readonly Color LastMoveColor = Color.FromArgb("#D7FF3C").WithAlpha(0.5f);
    private static readonly Color HintColor = new(1f, 0.84f, 0f, 0.6f);

    private readonly Image[,] pieces = new Image[8, 8];
    private readonly BoxView[,] highlights = new BoxView[8, 8];
    private readonly Grid promotionLayer = new() { IsVisible = false, ZIndex = 3 };

    private GameState? state;
    private Position? selected;
    private bool flipped;

    /// <summary>Un coup légal a été choisi. La vue ne le joue pas elle-même.</summary>
    public event Action<Move>? MoveChosen;

    /// <summary>Autorise l'utilisateur à déplacer les pièces.</summary>
    public bool AcceptsMoves { get; set; }

    public BoardView()
    {
        var background = new Image { Aspect = Aspect.Fill, InputTransparent = true };
        background.SetDynamicResource(Image.SourceProperty, "BoardImageSource");

        var highlightGrid = CreateLayer(1);
        var pieceGrid = CreateLayer(2);
        for (int r = 0; r < 8; r++)
            for (int c = 0; c < 8; c++)
            {
                // BackgroundColor et non Color : le style global des BoxView impose un fond gris opaque.
                highlightGrid.Add(highlights[r, c] = new BoxView { BackgroundColor = Colors.Transparent }, c, r);
                pieceGrid.Add(pieces[r, c] = new Image { Aspect = Aspect.AspectFit }, c, r);
            }

        var root = new Grid { BackgroundColor = Colors.Transparent, Children = { background, highlightGrid, pieceGrid, promotionLayer } };
        var tap = new TapGestureRecognizer();
        tap.Tapped += OnTapped;
        root.GestureRecognizers.Add(tap);
        Content = root;

        // Garde un plateau carré, comme sur les autres pages.
        HeightRequest = 360;
        SizeChanged += (_, _) => Dispatcher.Dispatch(() =>
        {
            if (Width > 0 && Math.Abs(HeightRequest - Width) > 0.5) HeightRequest = Width;
        });
    }

    private static Grid CreateLayer(int zIndex)
    {
        var grid = new Grid { RowSpacing = 0, ColumnSpacing = 0, InputTransparent = true, ZIndex = zIndex };
        for (int i = 0; i < 8; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }
        return grid;
    }

    /// <summary>Affiche une position, en surlignant le dernier coup s'il est fourni.</summary>
    public void Show(GameState position, bool blackAtBottom, Move? lastMove = null)
    {
        state = position;
        flipped = blackAtBottom;
        selected = null;
        promotionLayer.IsVisible = false;
        for (int r = 0; r < 8; r++)
            for (int c = 0; c < 8; c++)
            {
                var (row, col) = Orient(r, c);
                pieces[r, c].Source = Images.GetImage(position.Board[row, col]);
            }
        ClearHighlights();
        if (lastMove != null) Highlight(LastMoveColor, lastMove.FromPos, lastMove.ToPos);
    }

    public void ShowHint(params Position[] squares)
    {
        ClearHighlights();
        Highlight(HintColor, squares);
    }

    private void Highlight(Color color, params Position[] squares)
    {
        foreach (var square in squares)
        {
            var (r, c) = Orient(square.Row, square.Column);
            highlights[r, c].BackgroundColor = color;
        }
    }

    private void ClearHighlights()
    {
        foreach (var box in highlights) box.BackgroundColor = Colors.Transparent;
    }

    private (int row, int col) Orient(int row, int col) => flipped ? (7 - row, 7 - col) : (row, col);

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (!AcceptsMoves || state == null || promotionLayer.IsVisible || Width <= 0) return;
        if (e.GetPosition(this) is not Point point) return;

        double square = Width / 8;
        var (row, col) = Orient(Math.Clamp((int)(point.Y / square), 0, 7), Math.Clamp((int)(point.X / square), 0, 7));
        var target = new Position(row, col);

        if (!state.Board.IsEmpty(target) && state.Board[target].Color == state.CurrentPlayer)
        {
            selected = target;
            ClearHighlights();
            Highlight(TargetColor, state.LegalMovesForPiece(target).Select(m => m.ToPos).ToArray());
            return;
        }

        if (selected == null) return;
        var moves = state.LegalMovesForPiece(selected).Where(m => m.ToPos == target).ToList();
        selected = null;
        ClearHighlights();

        if (moves.Count == 1) MoveChosen?.Invoke(moves[0]);
        else if (moves.Count > 1) AskPromotion(moves.OfType<PawnPromotion>().ToList());
    }

    private void AskPromotion(List<PawnPromotion> choices)
    {
        var menu = new PromotionMenu(state!.CurrentPlayer)
        {
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };
        menu.PieceSelected += type =>
        {
            promotionLayer.IsVisible = false;
            MoveChosen?.Invoke(choices.First(m => m.NewType == type));
        };
        promotionLayer.Children.Clear();
        promotionLayer.Children.Add(menu);
        promotionLayer.IsVisible = true;
    }
}
