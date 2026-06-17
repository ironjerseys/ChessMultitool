using ChessLogic;
using Microsoft.Maui.Storage;

namespace ChessMultitool.Logic;

/// <summary>Un jeu de pièces sélectionnable.</summary>
public sealed record PieceSet(string Id, string DisplayName);

public static class Images
{
    /// <summary>Clé de préférence du jeu de pièces sélectionné.</summary>
    public const string PrefKey = "pref_piece_set";

    /// <summary>Jeu utilisé par défaut.</summary>
    public const string DefaultSetId = "default";

    /// <summary>
    /// Catalogue des jeux de pièces disponibles. L'identifiant correspond au préfixe
    /// des fichiers dans Resources/Images/Pieces/&lt;id&gt;/ (ex: "alpha_wk.png").
    /// </summary>
    public static readonly IReadOnlyList<PieceSet> Sets = BuildCatalog(new[]
    {
        "default", "anarcandy", "california", "cardinal",
        "cburnett", "companion", "cooke",
        "dubrovny", "fantasy", "firi", "fresca", "gioco",
        "governor", "horsey", "kiwen_suwi", "kosal", "leipzig",
        "letter", "maestro", "merida", "mpchess", "papercut",
        "pirouetti", "pixel", "rhosgfx",
        "shapes", "spatial", "staunty", "tatiana",
        "totoy"
    });

    // Cache: setId -> (color,type) -> ImageSource
    private static readonly Dictionary<string, Dictionary<(Player, PieceType), ImageSource>> cache = new();

    /// <summary>Identifiant du jeu de pièces actuellement sélectionné.</summary>
    public static string CurrentSetId
    {
        get
        {
            var id = Preferences.Get(PrefKey, DefaultSetId);
            return Sets.Any(s => s.Id == id) ? id : DefaultSetId;
        }
    }

    /// <summary>Change le jeu de pièces et le persiste.</summary>
    public static void SetCurrentSet(string id)
    {
        if (!Sets.Any(s => s.Id == id)) return;
        Preferences.Set(PrefKey, id);
    }

    /// <summary>Aperçu (roi blanc) d'un jeu de pièces, pour l'UI de sélection.</summary>
    public static string PreviewFile(string setId) => $"{setId}_wk.png";

    public static ImageSource GetImage(Player color, PieceType type)
    {
        if (color != Player.White && color != Player.Black) return null;
        return SourcesFor(CurrentSetId)[(color, type)];
    }

    public static ImageSource GetImage(Piece piece)
    {
        if (piece == null) return null;
        return GetImage(piece.Color, piece.Type);
    }

    private static Dictionary<(Player, PieceType), ImageSource> SourcesFor(string setId)
    {
        if (cache.TryGetValue(setId, out var dict)) return dict;

        dict = new Dictionary<(Player, PieceType), ImageSource>();
        foreach (Player color in new[] { Player.White, Player.Black })
            foreach (PieceType type in Enum.GetValues<PieceType>())
                dict[(color, type)] = ImageSource.FromFile($"{setId}_{Code(color)}{Code(type)}.png");

        cache[setId] = dict;
        return dict;
    }

    private static char Code(Player color) => color == Player.White ? 'w' : 'b';

    private static char Code(PieceType type) => type switch
    {
        PieceType.Pawn => 'p',
        PieceType.Knight => 'n',
        PieceType.Bishop => 'b',
        PieceType.Rook => 'r',
        PieceType.Queen => 'q',
        PieceType.King => 'k',
        _ => '?'
    };

    private static IReadOnlyList<PieceSet> BuildCatalog(string[] ids) =>
        ids.Select(id => new PieceSet(id, Prettify(id))).ToList();

    private static string Prettify(string id)
    {
        var words = id.Split('_', StringSplitOptions.RemoveEmptyEntries)
                      .Select(w => char.ToUpper(w[0]) + w[1..]);
        return string.Join(' ', words);
    }
}
