using System.Net;
using System.Net.Http.Headers;
using ChessLogic.Training;

namespace ChessMultitool.Services;

/// <summary>Accès à l'API publique Lichess.</summary>
public static class LichessService
{
    /// <summary>Parties les plus récentes d'abord, variantes exclues.</summary>
    public static async Task<List<PlayedGame>> GetRecentGamesAsync(string username, int wanted, CancellationToken ct)
    {
        using var client = ChessComService.CreateClient();
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/x-ndjson"));

        string url = $"https://lichess.org/api/games/user/{Uri.EscapeDataString(username)}"
            + $"?max={wanted}&opening=true&perfType=bullet,blitz,rapid,classical,correspondence";
        using var response = await client.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException($"No Lichess player named \"{username}\".");
        response.EnsureSuccessStatusCode();

        string body = await response.Content.ReadAsStringAsync(ct);
        return await Task.Run(() => body.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => LichessGames.Parse(line, username))
            .OfType<PlayedGame>()
            .OrderByDescending(g => g.EndedAt)
            .Take(wanted)
            .ToList(), ct);
    }
}
