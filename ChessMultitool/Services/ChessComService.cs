using System.Net;
using ChessLogic;
using ChessLogic.Training;
using Newtonsoft.Json.Linq;

namespace ChessMultitool.Services;

/// <summary>Accès à l'API publique chess.com.</summary>
public static class ChessComService
{
    private const string PlayerUrl = "https://api.chess.com/pub/player/";
    private const int MaxMonths = 3;

    /// <summary>L'API refuse (403) les requêtes sans User-Agent.</summary>
    public static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; ChessTraining/1.0)");
        return client;
    }

    /// <summary>Parties les plus récentes d'abord, en remontant de quelques mois si besoin.</summary>
    public static async Task<List<PlayedGame>> GetRecentGamesAsync(string username, int wanted, CancellationToken ct)
    {
        using var client = CreateClient();
        string url = $"{PlayerUrl}{Uri.EscapeDataString(username.ToLowerInvariant())}/games/archives";
        using var response = await client.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException($"No chess.com player named \"{username}\".");
        response.EnsureSuccessStatusCode();

        var archives = JObject.Parse(await response.Content.ReadAsStringAsync(ct))["archives"]?
            .Select(a => a.ToString()).Reverse().Take(MaxMonths) ?? Enumerable.Empty<string>();

        var games = new List<PlayedGame>();
        foreach (string archive in archives)
        {
            string json = await client.GetStringAsync(archive, ct);
            games.AddRange(await Task.Run(() => ParseGames(json, username), ct));
            if (games.Count >= wanted) break;
        }
        return games.OrderByDescending(g => g.EndedAt).Take(wanted).ToList();
    }

    private static List<PlayedGame> ParseGames(string json, string username)
    {
        var games = new List<PlayedGame>();
        foreach (var game in JObject.Parse(json)["games"] ?? new JArray())
        {
            string pgn = game["pgn"]?.ToString() ?? "";
            if (pgn.Length == 0 || game["rules"]?.ToString() != "chess") continue; // variantes exclues

            bool white = string.Equals(game["white"]?["username"]?.ToString(), username, StringComparison.OrdinalIgnoreCase);
            var me = game[white ? "white" : "black"];
            string result = me?["result"]?.ToString() ?? "";

            games.Add(new PlayedGame
            {
                Side = white ? Player.White : Player.Black,
                Points = result switch
                {
                    "win" => 1,
                    "agreed" or "repetition" or "stalemate" or "insufficient" or "50move" or "timevsinsufficient" => 0.5,
                    _ => 0,
                },
                LostOnTime = result == "timeout",
                IsBullet = game["time_class"]?.ToString() == "bullet",
                Rating = me?["rating"]?.Value<int>() ?? 1000,
                EndedAt = DateTimeOffset.FromUnixTimeSeconds(game["end_time"]?.Value<long>() ?? 0).UtcDateTime,
                OpeningSlug = PlayedGame.ParseOpeningSlug(pgn),
                Moves = PlayedGame.ParseMoves(pgn),
            });
        }
        return games;
    }
}
