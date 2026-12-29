using System.Text.Json;

namespace ChessLogic.Training;

/// <summary>Lecture des parties exportées par Lichess (une partie JSON par ligne).</summary>
public static class LichessGames
{
    /// <summary>Renvoie null si la ligne ne contient pas une partie standard exploitable.</summary>
    public static PlayedGame? Parse(string line, string username)
    {
        using var document = JsonDocument.Parse(line);
        var game = document.RootElement;

        string moves = Text(game, "moves");
        if (moves.Length == 0 || Text(game, "variant") != "standard") return null;

        var players = game.GetProperty("players");
        bool white = IsPlayer(players.GetProperty("white"), username);
        if (!white && !IsPlayer(players.GetProperty("black"), username)) return null;

        string winner = Text(game, "winner"); // absent en cas de nulle
        double points = winner == "" ? 0.5 : winner == (white ? "white" : "black") ? 1 : 0;
        var me = players.GetProperty(white ? "white" : "black");

        return new PlayedGame
        {
            Side = white ? Player.White : Player.Black,
            Points = points,
            LostOnTime = points == 0 && Text(game, "status") == "outoftime",
            IsBullet = Text(game, "speed") is "bullet" or "ultraBullet",
            Rating = me.TryGetProperty("rating", out var rating) ? rating.GetInt32() : 1000,
            EndedAt = DateTimeOffset.FromUnixTimeMilliseconds(game.GetProperty("lastMoveAt").GetInt64()).UtcDateTime,
            OpeningSlug = game.TryGetProperty("opening", out var opening) ? ToSlug(Text(opening, "name")) : "",
            Moves = moves.Split(' ', StringSplitOptions.RemoveEmptyEntries),
        };
    }

    /// <summary>"Queen's Gambit Declined: Exchange" -> "Queens-Gambit-Declined-Exchange", comme les URL chess.com.</summary>
    private static string ToSlug(string opening)
        => opening.Replace("'", "").Replace(":", "").Replace(",", "").Replace(' ', '-');

    // Une IA ou un joueur anonyme n'a pas de champ "user".
    private static bool IsPlayer(JsonElement player, string username)
        => player.TryGetProperty("user", out var user)
            && string.Equals(Text(user, "name"), username, StringComparison.OrdinalIgnoreCase);

    private static string Text(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) ? value.GetString() ?? "" : "";
}
