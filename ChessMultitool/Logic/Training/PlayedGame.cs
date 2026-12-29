using System.Text.RegularExpressions;

namespace ChessLogic.Training;

/// <summary>Une partie terminée, vue du côté du joueur analysé.</summary>
public sealed class PlayedGame
{
    public Player Side { get; init; }
    /// <summary>1 = gagnée, 0.5 = nulle, 0 = perdue.</summary>
    public double Points { get; init; }
    public bool LostOnTime { get; init; }
    public bool IsBullet { get; init; }
    public int Rating { get; init; }
    public DateTime EndedAt { get; init; }
    /// <summary>Nom d'ouverture tel que dans l'URL chess.com, ex : "Caro-Kann-Defense-Advance-Variation".</summary>
    public string OpeningSlug { get; init; } = "";
    public IReadOnlyList<string> Moves { get; init; } = Array.Empty<string>();

    /// <summary>Extrait les coups SAN d'un PGN (sans en-têtes, horloges ni numéros).</summary>
    public static List<string> ParseMoves(string pgn)
    {
        string body = Regex.Replace(pgn, @"^\s*\[.*\]\s*$", "", RegexOptions.Multiline);
        body = Regex.Replace(body, @"\{[^}]*\}", " ");
        body = Regex.Replace(body, @"\d+\.+", " ");
        return body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t is not ("1-0" or "0-1" or "1/2-1/2" or "*") && t[0] != '$')
            .ToList();
    }

    public static string ParseOpeningSlug(string pgn)
    {
        var match = Regex.Match(pgn, "\\[ECOUrl \"[^\"]*/([^\"/]+)\"\\]");
        return match.Success ? match.Groups[1].Value : "";
    }
}
