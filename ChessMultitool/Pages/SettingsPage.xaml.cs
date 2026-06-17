using System.ComponentModel;
using System.Runtime.CompilerServices;
using ChessMultitool.Logic;
using ChessMultitool.Services;
using Microsoft.Maui.Controls;

namespace ChessMultitool;

public partial class SettingsPage : ContentPage
{
    private readonly Dictionary<string, Border> themeMap = new();
    private readonly List<PieceSetOption> pieceOptions = new();

    public SettingsPage()
    {
        InitializeComponent();
        themeMap["board_brown.png"]       = ThemeBrown;
        themeMap["board_green.png"]       = ThemeGreen;
        themeMap["board_blue.png"]        = ThemeBlue;
        themeMap["board_wood.png"]        = ThemeWood;
        themeMap["board_gray.png"]        = ThemeGray;
        themeMap["board_black_white.png"] = ThemeClassic;
        themeMap["board_purple.png"]      = ThemePurple;

        BuildPieceOptions();
        InitVibrationSwitch();

#if DEBUG
        ShareLogsBtn.IsVisible = true;
#else
        ShareLogsBtn.IsVisible = false;
#endif
    }

    /// <summary>Partage les journaux de debug (visible uniquement en build DEBUG).</summary>
    private async void OnShareLogsClicked(object sender, EventArgs e)
    {
#if DEBUG
        try
        {
            await DebugLogShareService.ShareAsync();
        }
        catch
        {
            // debug-only : silencieux
        }
#endif
    }

    private void BuildPieceOptions()
    {
        foreach (var set in Images.Sets)
            pieceOptions.Add(new PieceSetOption(set.Id, set.DisplayName));
        BindableLayout.SetItemsSource(PieceSetContainer, pieceOptions);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        var current = Preferences.Get("pref_board_image", "board_brown.png");
        HighlightSelected(current);
        HighlightSelectedPieceSet(Images.CurrentSetId);
    }

    private void OnPieceSetTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is not string id) return;
        Images.SetCurrentSet(id);
        HighlightSelectedPieceSet(id);

        if (Application.Current?.MainPage is AppShell shell && shell.CurrentPage is ChessGame game)
            game.RefreshPieces();
    }

    private void HighlightSelectedPieceSet(string id)
    {
        foreach (var option in pieceOptions)
            option.IsSelected = option.Id == id;
    }

    private void InitVibrationSwitch()
    {
        VibrationSwitch.IsToggled = Preferences.Get("pref_vibration_moves", true);
    }

    private void OnThemeTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is not string file) return;
        Application.Current.Resources["BoardImageSource"] = file;
        App.SaveBoard(file);
        HighlightSelected(file);
    }

    private void HighlightSelected(string theme)
    {
        foreach (var kvp in themeMap)
            kvp.Value.Stroke = kvp.Key == theme
                ? Color.FromArgb("#C8963E")
                : Colors.Transparent;
    }

    private void OnVibrationToggled(object sender, ToggledEventArgs e)
    {
        Preferences.Set("pref_vibration_moves", e.Value);
        if (Application.Current?.MainPage is AppShell shell && shell.CurrentPage is ChessGame game)
        {
            game.SetVibrationEnabled(e.Value);
        }
    }

}

/// <summary>Élément de la grille de sélection des jeux de pièces.</summary>
public sealed class PieceSetOption : INotifyPropertyChanged
{
    private static readonly Color SelectedColor = Color.FromArgb("#C8963E");
    private bool isSelected;

    public PieceSetOption(string id, string displayName)
    {
        Id = id;
        DisplayName = displayName;
        Preview = Images.PreviewFile(id);
    }

    public string Id { get; }
    public string DisplayName { get; }
    public string Preview { get; }

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (isSelected == value) return;
            isSelected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BorderColor));
        }
    }

    public Color BorderColor => isSelected ? SelectedColor : Colors.Transparent;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
