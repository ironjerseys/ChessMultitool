namespace ChessLogic.Training;

public sealed record OpeningLine(string Name, string Moves);

/// <param name="Slugs">Débuts possibles du nom d'ouverture dans les URL chess.com.</param>
public sealed record OpeningCourse(string Name, string[] Slugs, OpeningLine[] Lines);

/// <summary>Lignes principales à travailler pour chaque ouverture.</summary>
public static class OpeningCourses
{
    private const string Torre = "Torre Attack";
    private const string CaroKannKnights = "Caro-Kann Two Knights";

    public static readonly IReadOnlyList<OpeningCourse> All = new[]
    {
        Course("Italian Game", "Italian-Game|Giuoco-Piano",
            ("Giuoco Pianissimo", "e4 e5 Nf3 Nc6 Bc4 Bc5 c3 Nf6 d3 d6 O-O O-O"),
            ("Two Knights, quiet", "e4 e5 Nf3 Nc6 Bc4 Nf6 d3 Be7 O-O O-O Re1 d6"),
            ("Two Knights, 4.Ng5", "e4 e5 Nf3 Nc6 Bc4 Nf6 Ng5 d5 exd5 Na5 Bb5+ c6 dxc6 bxc6")),
        Course("Ruy Lopez", "Ruy-Lopez",
            ("Closed Variation", "e4 e5 Nf3 Nc6 Bb5 a6 Ba4 Nf6 O-O Be7 Re1 b5 Bb3 d6"),
            ("Berlin Defense", "e4 e5 Nf3 Nc6 Bb5 Nf6 O-O Nxe4 d4 Nd6 Bxc6 dxc6 dxe5 Nf5"),
            ("Exchange Variation", "e4 e5 Nf3 Nc6 Bb5 a6 Bxc6 dxc6 O-O f6 d4 exd4 Nxd4 c5")),
        Course("Scotch Game", "Scotch-Game",
            ("Classical Variation", "e4 e5 Nf3 Nc6 d4 exd4 Nxd4 Bc5 Be3 Qf6 c3 Nge7"),
            ("Mieses Variation", "e4 e5 Nf3 Nc6 d4 exd4 Nxd4 Nf6 Nxc6 bxc6 e5 Qe7 Qe2 Nd5"),
            ("Scotch Gambit", "e4 e5 Nf3 Nc6 d4 exd4 Bc4 Nf6 e5 d5 Bb5 Ne4")),
        Course("Four Knights Game", "Four-Knights-Game",
            ("Spanish Variation", "e4 e5 Nf3 Nc6 Nc3 Nf6 Bb5 Bb4 O-O O-O d3 d6"),
            ("Scotch Variation", "e4 e5 Nf3 Nc6 Nc3 Nf6 d4 exd4 Nxd4 Bb4 Nxc6 bxc6 Bd3 d5"),
            ("Italian Variation", "e4 e5 Nf3 Nc6 Nc3 Nf6 Bc4 Nxe4 Nxe4 d5 Bd3 dxe4 Bxe4 Bd6")),
        Course("Vienna Game", "Vienna-Game|Vienna-Gambit",
            ("Vienna Gambit", "e4 e5 Nc3 Nf6 f4 d5 fxe5 Nxe4 Nf3 Be7 d4 O-O"),
            ("Bishop Variation", "e4 e5 Nc3 Nf6 Bc4 Nc6 d3 Bb4 Ne2 d5 exd5 Nxd5"),
            ("Max Lange Defense", "e4 e5 Nc3 Nc6 Bc4 Bc5 d3 Nf6 Nf3 d6")),
        Course("King's Gambit", "Kings-Gambit",
            ("Kieseritzky Gambit", "e4 e5 f4 exf4 Nf3 g5 h4 g4 Ne5 Nf6"),
            ("Modern Defense", "e4 e5 f4 exf4 Nf3 d5 exd5 Nf6 Bc4 Nxd5 O-O Be7"),
            ("Declined", "e4 e5 f4 Bc5 Nf3 d6 Nc3 Nf6 Bc4 Nc6")),
        Course("Petrov Defense", "Petrovs-Defense",
            ("Classical Attack", "e4 e5 Nf3 Nf6 Nxe5 d6 Nf3 Nxe4 d4 d5 Bd3 Nc6"),
            ("Steinitz Attack", "e4 e5 Nf3 Nf6 d4 Nxe4 Bd3 d5 Nxe5 Nd7"),
            ("Nimzowitsch Attack", "e4 e5 Nf3 Nf6 Nxe5 d6 Nf3 Nxe4 Nc3 Nxc3 dxc3 Be7")),
        Course("Philidor Defense", "Philidor-Defense",
            ("Exchange Variation", "e4 e5 Nf3 d6 d4 exd4 Nxd4 Nf6 Nc3 Be7 Be2 O-O"),
            ("Hanham Variation", "e4 e5 Nf3 d6 d4 Nf6 Nc3 Nbd7 Bc4 Be7 O-O O-O"),
            ("3.Bc4", "e4 e5 Nf3 d6 Bc4 Be7 d4 exd4 Nxd4 Nf6 Nc3 O-O")),
        Course("Sicilian Defense", "Sicilian-Defense",
            ("Najdorf Variation", "e4 c5 Nf3 d6 d4 cxd4 Nxd4 Nf6 Nc3 a6 Be2 e5 Nb3 Be7"),
            ("Alapin Variation", "e4 c5 c3 Nf6 e5 Nd5 d4 cxd4 Nf3 Nc6 cxd4 d6"),
            ("Closed Variation", "e4 c5 Nc3 Nc6 g3 g6 Bg2 Bg7 d3 d6 f4 e6")),
        Course("French Defense", "French-Defense",
            ("Advance Variation", "e4 e6 d4 d5 e5 c5 c3 Nc6 Nf3 Qb6 a3 Nh6"),
            ("Winawer Variation", "e4 e6 d4 d5 Nc3 Bb4 e5 c5 a3 Bxc3+ bxc3 Ne7"),
            ("Exchange Variation", "e4 e6 d4 d5 exd5 exd5 Nf3 Nf6 Bd3 Bd6 O-O O-O")),
        Course("Caro-Kann Defense", "Caro-Kann-Defense",
            ("Advance Variation", "e4 c6 d4 d5 e5 Bf5 Nf3 e6 Be2 c5 Be3 cxd4 Nxd4 Ne7"),
            ("Classical Variation", "e4 c6 d4 d5 Nc3 dxe4 Nxe4 Bf5 Ng3 Bg6 h4 h6 Nf3 Nd7"),
            ("Exchange Variation", "e4 c6 d4 d5 exd5 cxd5 Bd3 Nc6 c3 Nf6 Bf4 Bg4"),
            ("Advance with 4.h4", "e4 c6 d4 d5 e5 Bf5 h4 h5 Bg5 Qb6 Bd3 Bxd3 Qxd3 e6"),
            ("Fantasy Variation", "e4 c6 d4 d5 f3 dxe4 fxe4 e5 Nf3 Bg4 Bc4 Nd7")),
        Course(CaroKannKnights, "Caro-Kann-Defense-Two-Knights",
            ("Two Knights, ...Bg4", "e4 c6 Nf3 d5 Nc3 Bg4 h3 Bxf3 Qxf3 e6 d3 Nf6"),
            ("Two Knights, ...dxe4", "e4 c6 Nf3 d5 Nc3 dxe4 Nxe4 Nf6 Nxf6+ exf6 d4 Bd6 Be2 O-O"),
            ("Exchange on d5", "e4 c6 Nf3 d5 exd5 cxd5 d4 Nf6 Nc3 Nc6 Bb5 e6 O-O Bd6")),
        Course("Scandinavian Defense", "Scandinavian-Defense",
            ("Main Line", "e4 d5 exd5 Qxd5 Nc3 Qa5 d4 Nf6 Nf3 c6 Bc4 Bf5"),
            ("Modern Variation", "e4 d5 exd5 Nf6 d4 Nxd5 Nf3 g6 c4 Nb6 Nc3 Bg7"),
            ("3...Qd6", "e4 d5 exd5 Qxd5 Nc3 Qd6 d4 Nf6 Nf3 c6")),
        Course("Pirc Defense", "Pirc-Defense",
            ("Austrian Attack", "e4 d6 d4 Nf6 Nc3 g6 f4 Bg7 Nf3 O-O Bd3 Nc6"),
            ("Classical Variation", "e4 d6 d4 Nf6 Nc3 g6 Nf3 Bg7 Be2 O-O O-O c6"),
            ("150 Attack", "e4 d6 d4 Nf6 Nc3 g6 Be3 Bg7 Qd2 c6 f3 b5")),
        Course("Alekhine's Defense", "Alekhines-Defense|Alekhine-Defense",
            ("Modern Variation", "e4 Nf6 e5 Nd5 d4 d6 Nf3 Bg4 Be2 e6 O-O Be7"),
            ("Exchange Variation", "e4 Nf6 e5 Nd5 d4 d6 c4 Nb6 exd6 cxd6 Nc3 g6"),
            ("Four Pawns Attack", "e4 Nf6 e5 Nd5 d4 d6 c4 Nb6 f4 dxe5 fxe5 Nc6 Be3 Bf5")),
        Course("Queen's Gambit Declined", "Queens-Gambit-Declined",
            ("Orthodox Defense", "d4 d5 c4 e6 Nc3 Nf6 Bg5 Be7 e3 O-O Nf3 h6 Bh4 b6"),
            ("Exchange Variation", "d4 d5 c4 e6 Nc3 Nf6 cxd5 exd5 Bg5 Be7 e3 c6"),
            ("5.Bf4", "d4 d5 c4 e6 Nc3 Nf6 Nf3 Be7 Bf4 O-O e3 c5")),
        Course("Queen's Gambit Accepted", "Queens-Gambit-Accepted",
            ("Classical Defense", "d4 d5 c4 dxc4 Nf3 Nf6 e3 e6 Bxc4 c5 O-O a6"),
            ("Central Variation", "d4 d5 c4 dxc4 e4 e5 Nf3 exd4 Bxc4 Nc6"),
            ("Old Variation", "d4 d5 c4 dxc4 e3 e5 Bxc4 exd4 exd4 Nf6")),
        Course("Slav Defense", "Slav-Defense",
            ("Main Line", "d4 d5 c4 c6 Nf3 Nf6 Nc3 dxc4 a4 Bf5 e3 e6"),
            ("Exchange Variation", "d4 d5 c4 c6 cxd5 cxd5 Nc3 Nf6 Bf4 Nc6 e3 Bf5"),
            ("Quiet Variation", "d4 d5 c4 c6 Nf3 Nf6 e3 Bf5 Nc3 e6")),
        Course("London System", "London-System",
            ("Main Line", "d4 d5 Bf4 Nf6 e3 c5 c3 Nc6 Nd2 e6 Ngf3 Bd6 Bg3 O-O"),
            ("Early ...Qb6", "d4 d5 Bf4 c5 e3 Nc6 c3 Nf6 Nf3 Qb6 Qb3 c4 Qc2 g6"),
            ("Against ...g6", "d4 Nf6 Bf4 g6 e3 Bg7 Nf3 O-O Be2 d6 h3 c5")),
        Course(Torre, "Torre-Attack|Queens-Pawn-Game-Torre-Attack|Queens-Pawn-Game-Krause-Variation",
            ("Against ...d5 and ...Nf6", "d4 d5 Nf3 Nf6 Bg5 h6 Bh4 e6 e3 Be7 Nbd2 O-O Bd3 c5 c3 Nc6"),
            ("Against ...Bf5", "d4 d5 Nf3 Nf6 Bg5 Bf5 e3 e6 c4 c6 Nc3 Nbd7"),
            ("Against ...c5", "d4 d5 Nf3 c5 c3 Nc6 Bf4 Nf6 e3 e6 Nbd2 Bd6 Bg3 O-O"),
            ("Against ...g6", "d4 Nf6 Nf3 g6 Bg5 Bg7 Nbd2 O-O c3 d6 e4 h6 Bh4 c5"),
            ("Against ...e6", "d4 Nf6 Nf3 e6 Bg5 c5 e3 Be7 Nbd2 d5 c3 Nc6 Bd3 O-O")),
        Course("King's Indian Defense", "Kings-Indian-Defense",
            ("Classical Variation", "d4 Nf6 c4 g6 Nc3 Bg7 e4 d6 Nf3 O-O Be2 e5 O-O Nc6"),
            ("Sämisch Variation", "d4 Nf6 c4 g6 Nc3 Bg7 e4 d6 f3 O-O Be3 e5 d5 Nh5"),
            ("Fianchetto Variation", "d4 Nf6 c4 g6 Nf3 Bg7 g3 O-O Bg2 d6 O-O Nbd7")),
        Course("Nimzo-Indian Defense", "Nimzo-Indian-Defense",
            ("Rubinstein Variation", "d4 Nf6 c4 e6 Nc3 Bb4 e3 O-O Bd3 d5 Nf3 c5"),
            ("Classical Variation", "d4 Nf6 c4 e6 Nc3 Bb4 Qc2 O-O a3 Bxc3+ Qxc3 b6"),
            ("Three Knights Variation", "d4 Nf6 c4 e6 Nc3 Bb4 Nf3 b6 Bg5 Bb7 e3 h6")),
        Course("Dutch Defense", "Dutch-Defense",
            ("Leningrad Variation", "d4 f5 g3 Nf6 Bg2 g6 Nf3 Bg7 O-O O-O c4 d6"),
            ("Stonewall Variation", "d4 f5 g3 Nf6 Bg2 e6 Nf3 d5 O-O Bd6 c4 c6"),
            ("Classical Variation", "d4 f5 c4 Nf6 g3 e6 Bg2 Be7 Nf3 O-O O-O d6")),
        Course("English Opening", "English-Opening",
            ("Reversed Sicilian", "c4 e5 Nc3 Nf6 Nf3 Nc6 g3 d5 cxd5 Nxd5 Bg2 Nb6"),
            ("Symmetrical Variation", "c4 c5 Nc3 Nc6 g3 g6 Bg2 Bg7 Nf3 Nf6 O-O O-O"),
            ("Mikenas Attack", "c4 Nf6 Nc3 e6 e4 d5 e5 d4 exf6 dxc3 bxc3 Qxf6")),
    };

    private static OpeningCourse Course(string name, string slugs, params (string Name, string Moves)[] lines)
        => new(name, slugs.Split('|'), lines.Select(l => new OpeningLine(l.Name, l.Moves)).ToArray());

    public static OpeningCourse? ByName(string name) => All.FirstOrDefault(c => c.Name == name);

    public static OpeningCourse? BySlug(string slug)
        // Le système de Londres est souvent rangé sous "Queens-Pawn-Opening-...-London-System".
        => slug.Contains("London-System")
            ? ByName("London System")
            : All.SelectMany(c => c.Slugs, (Course, Slug) => (Course, Slug))
                .Where(x => slug.StartsWith(x.Slug, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Slug.Length) // le plus précis d'abord
                .Select(x => x.Course).FirstOrDefault();

    /// <summary>
    /// Cours correspondant à une partie. Les noms des sites sont trop vagues pour certains systèmes
    /// ("Queen's Pawn Game", "Caro-Kann Defense") : on regarde alors les premiers coups.
    /// </summary>
    public static OpeningCourse? For(PlayedGame game)
    {
        var white = game.Moves.Take(6).Where((_, i) => i % 2 == 0).ToList();
        if (white.Count == 3)
        {
            if (white[0] == "d4" && white.Contains("Nf3") && white.Contains("Bg5")) return ByName(Torre);
            if (white[0] == "e4" && game.Moves[1] == "c6" && white[1] is ("Nf3" or "Nc3") && white[2] != "d4"
                && game.Moves[3] == "d5") return ByName(CaroKannKnights);
        }
        return BySlug(game.OpeningSlug);
    }
}
