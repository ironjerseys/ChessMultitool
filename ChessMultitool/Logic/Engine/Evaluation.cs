using System.Numerics;

namespace ChessLogic.Engine;

/// <summary>
/// Évaluation interpolée entre milieu de partie (Mg) et finale (Eg), en centi-pions.
/// Valeurs de pièces et tables par case : PeSTO (Ronald Friederich).
/// </summary>
internal static class Evaluation
{
    /// <summary>Matériel + bonus de case, indexés par pièce * 64 + case, négatifs pour les noirs.</summary>
    public static readonly int[] Mg = new int[13 * 64];
    public static readonly int[] Eg = new int[13 * 64];
    public static readonly int[] PhaseWeight = { 0, 1, 1, 2, 4, 0, 0, 1, 1, 2, 4, 0, 0 };

    private const int Tempo = 12;

    private static readonly int[] PieceMg = { 82, 337, 365, 477, 1025, 0 };
    private static readonly int[] PieceEg = { 94, 281, 297, 512, 936, 0 };

    // Tables lues comme un échiquier vu des blancs : première ligne = 8e rangée.
    private static readonly int[][] TableMg =
    {
        new[] {
              0,   0,   0,   0,   0,   0,  0,   0,
             98, 134,  61,  95,  68, 126, 34, -11,
             -6,   7,  26,  31,  65,  56, 25, -20,
            -14,  13,   6,  21,  23,  12, 17, -23,
            -27,  -2,  -5,  12,  17,   6, 10, -25,
            -26,  -4,  -4, -10,   3,   3, 33, -12,
            -35,  -1, -20, -23, -15,  24, 38, -22,
              0,   0,   0,   0,   0,   0,  0,   0 },
        new[] {
            -167, -89, -34, -49,  61, -97, -15, -107,
             -73, -41,  72,  36,  23,  62,   7,  -17,
             -47,  60,  37,  65,  84, 129,  73,   44,
              -9,  17,  19,  53,  37,  69,  18,   22,
             -13,   4,  16,  13,  28,  19,  21,   -8,
             -23,  -9,  12,  10,  19,  17,  25,  -16,
             -29, -53, -12,  -3,  -1,  18, -14,  -19,
            -105, -21, -58, -33, -17, -28, -19,  -23 },
        new[] {
            -29,   4, -82, -37, -25, -42,   7,  -8,
            -26,  16, -18, -13,  30,  59,  18, -47,
            -16,  37,  43,  40,  35,  50,  37,  -2,
             -4,   5,  19,  50,  37,  37,   7,  -2,
             -6,  13,  13,  26,  34,  12,  10,   4,
              0,  15,  15,  15,  14,  27,  18,  10,
              4,  15,  16,   0,   7,  21,  33,   1,
            -33,  -3, -14, -21, -13, -12, -39, -21 },
        new[] {
             32,  42,  32,  51, 63,  9,  31,  43,
             27,  32,  58,  62, 80, 67,  26,  44,
             -5,  19,  26,  36, 17, 45,  61,  16,
            -24, -11,   7,  26, 24, 35,  -8, -20,
            -36, -26, -12,  -1,  9, -7,   6, -23,
            -45, -25, -16, -17,  3,  0,  -5, -33,
            -44, -16, -20,  -9, -1, 11,  -6, -71,
            -19, -13,   1,  17, 16,  7, -37, -26 },
        new[] {
            -28,   0,  29,  12,  59,  44,  43,  45,
            -24, -39,  -5,   1, -16,  57,  28,  54,
            -13, -17,   7,   8,  29,  56,  47,  57,
            -27, -27, -16, -16,  -1,  17,  -2,   1,
             -9, -26,  -9, -10,  -2,  -4,   3,  -3,
            -14,   2, -11,  -2,  -5,   2,  14,   5,
            -35,  -8,  11,   2,   8,  15,  -3,   1,
             -1, -18,  -9,  10, -15, -25, -31, -50 },
        new[] {
            -65,  23,  16, -15, -56, -34,   2,  13,
             29,  -1, -20,  -7,  -8,  -4, -38, -29,
             -9,  24,   2, -16, -20,   6,  22, -22,
            -17, -20, -12, -27, -30, -25, -14, -36,
            -49,  -1, -27, -39, -46, -44, -33, -51,
            -14, -14, -22, -46, -44, -30, -15, -27,
              1,   7,  -8, -64, -43, -16,   9,   8,
            -15,  36,  12, -54,   8, -28,  24,  14 },
    };

    private static readonly int[][] TableEg =
    {
        new[] {
              0,   0,   0,   0,   0,   0,   0,   0,
            178, 173, 158, 134, 147, 132, 165, 187,
             94, 100,  85,  67,  56,  53,  82,  84,
             32,  24,  13,   5,  -2,   4,  17,  17,
             13,   9,  -3,  -7,  -7,  -8,   3,  -1,
              4,   7,  -6,   1,   0,  -5,  -1,  -8,
             13,   8,   8,  10,  13,   0,   2,  -7,
              0,   0,   0,   0,   0,   0,   0,   0 },
        new[] {
            -58, -38, -13, -28, -31, -27, -63, -99,
            -25,  -8, -25,  -2,  -9, -25, -24, -52,
            -24, -20,  10,   9,  -1,  -9, -19, -41,
            -17,   3,  22,  22,  22,  11,   8, -18,
            -18,  -6,  16,  25,  16,  17,   4, -18,
            -23,  -3,  -1,  15,  10,  -3, -20, -22,
            -42, -20, -10,  -5,  -2, -20, -23, -44,
            -29, -51, -23, -15, -22, -18, -50, -64 },
        new[] {
            -14, -21, -11,  -8, -7,  -9, -17, -24,
             -8,  -4,   7, -12, -3, -13,  -4, -14,
              2,  -8,   0,  -1, -2,   6,   0,   4,
             -3,   9,  12,   9, 14,  10,   3,   2,
             -6,   3,  13,  19,  7,  10,  -3,  -9,
            -12,  -3,   8,  10, 13,   3,  -7, -15,
            -14, -18,  -7,  -1,  4,  -9, -15, -27,
            -23,  -9, -23,  -5, -9, -16,  -5, -17 },
        new[] {
            13, 10, 18, 15, 12,  12,   8,   5,
            11, 13, 13, 11, -3,   3,   8,   3,
             7,  7,  7,  5,  4,  -3,  -5,  -3,
             4,  3, 13,  1,  2,   1,  -1,   2,
             3,  5,  8,  4, -5,  -6,  -8, -11,
            -4,  0, -5, -1, -7, -12,  -8, -16,
            -6, -6,  0,  2, -9,  -9, -11,  -3,
            -9,  2,  3, -1, -5, -13,   4, -20 },
        new[] {
             -9,  22,  22,  27,  27,  19,  10,  20,
            -17,  20,  32,  41,  58,  25,  30,   0,
            -20,   6,   9,  49,  47,  35,  19,   9,
              3,  22,  24,  45,  57,  40,  57,  36,
            -18,  28,  19,  47,  31,  34,  39,  23,
            -16, -27,  15,   6,   9,  17,  10,   5,
            -22, -23, -30, -16, -16, -23, -36, -32,
            -33, -28, -22, -43,  -5, -32, -20, -41 },
        new[] {
            -74, -35, -18, -18, -11,  15,   4, -17,
            -12,  17,  14,  17,  17,  38,  23,  11,
             10,  17,  23,  15,  20,  45,  44,  13,
             -8,  22,  24,  27,  26,  33,  26,   3,
            -18,  -4,  21,  24,  27,  23,   9, -11,
            -19,  -3,  11,  21,  23,  16,   7,  -9,
            -27, -11,   4,  13,  14,   4,  -5, -17,
            -53, -34, -21, -11, -28, -14, -24, -43 },
    };

    // Indexés par le nombre de rangées parcourues par le pion.
    private static readonly int[] PassedMg = { 0, 0, 0, 5, 10, 20, 30, 0 };
    private static readonly int[] PassedEg = { 0, 5, 10, 20, 35, 50, 60, 0 };

    // Mobilité par type (cavalier, fou, tour, dame) : (cases - base) * poids.
    private static readonly int[] MobilityBase = { 0, 4, 6, 7, 13 };
    private static readonly int[] MobilityMg = { 0, 4, 4, 2, 1 };
    private static readonly int[] MobilityEg = { 0, 3, 4, 4, 3 };
    private static readonly int[] KingAttackWeight = { 0, 2, 2, 3, 4 };

    private static readonly ulong[] PassedMask = new ulong[128];
    private static readonly ulong[] AdjacentFiles = new ulong[8];

    static Evaluation()
    {
        for (int type = 0; type < 6; type++)
        for (int sq = 0; sq < 64; sq++)
        {
            Mg[type * 64 + sq] = PieceMg[type] + TableMg[type][sq ^ 56];
            Eg[type * 64 + sq] = PieceEg[type] + TableEg[type][sq ^ 56];
            Mg[(6 + type) * 64 + sq] = -(PieceMg[type] + TableMg[type][sq]);
            Eg[(6 + type) * 64 + sq] = -(PieceEg[type] + TableEg[type][sq]);
        }

        for (int f = 0; f < 8; f++)
        {
            if (f > 0) AdjacentFiles[f] |= Attacks.FileA << (f - 1);
            if (f < 7) AdjacentFiles[f] |= Attacks.FileA << (f + 1);
        }

        for (int sq = 0; sq < 64; sq++)
        {
            ulong files = AdjacentFiles[sq & 7] | (Attacks.FileA << (sq & 7));
            int rank = sq >> 3;
            PassedMask[sq] = rank == 7 ? 0 : files & (~0UL << ((rank + 1) * 8));
            PassedMask[64 + sq] = files & ((1UL << (rank * 8)) - 1);
        }
    }

    /// <summary>Score du point de vue du camp au trait.</summary>
    public static int Evaluate(SearchBoard b)
    {
        int mg = b.ScoreMg, eg = b.ScoreEg;
        AddSide(b, 0, out int whiteMg, out int whiteEg);
        AddSide(b, 1, out int blackMg, out int blackEg);
        mg += whiteMg - blackMg;
        eg += whiteEg - blackEg;

        int phase = Math.Min(b.Phase, 24);
        int score = (mg * phase + eg * (24 - phase)) / 24;

        score = ScaleEndgame(b, score);
        // Fait progresser la partie au lieu de tourner en rond avec un avantage.
        score = score * (200 - Math.Min(b.HalfMoves, 100)) / 200;

        return (b.Side == 0 ? score : -score) + Tempo;
    }

    private static void AddSide(SearchBoard b, int us, out int mg, out int eg)
    {
        mg = eg = 0;
        int o = us * 6, them = us ^ 1;
        ulong occ = b.Occupied;
        ulong ownPawns = b.Pieces[o], enemyPawns = b.Pieces[them * 6];
        ulong enemyPawnAttacks = them == 0
            ? ((enemyPawns & ~Attacks.FileA) << 7) | ((enemyPawns & ~Attacks.FileH) << 9)
            : ((enemyPawns & ~Attacks.FileA) >> 9) | ((enemyPawns & ~Attacks.FileH) >> 7);

        // Pions
        ulong bb = ownPawns;
        while (bb != 0)
        {
            int sq = Attacks.PopLsb(ref bb);
            int file = sq & 7;
            if ((ownPawns & AdjacentFiles[file]) == 0) { mg -= 10; eg -= 12; }
            if ((ownPawns & (Attacks.FileA << file) & PassedMask[us * 64 + sq]) != 0) { mg -= 8; eg -= 16; }
            else if ((enemyPawns & PassedMask[us * 64 + sq]) == 0)
            {
                int advance = us == 0 ? sq >> 3 : 7 - (sq >> 3);
                mg += PassedMg[advance];
                eg += PassedEg[advance];
            }
        }

        // Pièces : mobilité et pression sur le roi adverse
        ulong area = ~(b.Colors[us] | enemyPawnAttacks);
        int enemyKing = b.KingSquare(them);
        ulong kingZone = Attacks.King[enemyKing] | (1UL << enemyKing);
        int attackers = 0, danger = 0;

        for (int type = SearchBoard.Knight; type <= SearchBoard.Queen; type++)
        {
            bb = b.Pieces[o + type];
            while (bb != 0)
            {
                int sq = Attacks.PopLsb(ref bb);
                ulong att = type switch
                {
                    SearchBoard.Knight => Attacks.Knight[sq],
                    SearchBoard.Bishop => Attacks.Bishop(sq, occ),
                    SearchBoard.Rook => Attacks.Rook(sq, occ),
                    _ => Attacks.Bishop(sq, occ) | Attacks.Rook(sq, occ),
                };

                int mobility = BitOperations.PopCount(att & area) - MobilityBase[type];
                mg += mobility * MobilityMg[type];
                eg += mobility * MobilityEg[type];

                ulong zone = att & kingZone;
                if (zone != 0)
                {
                    attackers++;
                    danger += KingAttackWeight[type] * BitOperations.PopCount(zone);
                }

                if (type == SearchBoard.Rook)
                {
                    ulong file = Attacks.FileA << (sq & 7);
                    if ((ownPawns & file) == 0)
                    {
                        bool open = (enemyPawns & file) == 0;
                        mg += open ? 24 : 12;
                        eg += open ? 10 : 6;
                    }
                }
            }
        }

        if (attackers >= 2) mg += Math.Min(danger * danger / 6, 300);
        if (BitOperations.PopCount(b.Pieces[o + SearchBoard.Bishop]) >= 2) { mg += 25; eg += 45; }

        // Bouclier de pions devant un roi resté sur ses deux premières rangées
        int king = b.KingSquare(us);
        int kingRank = us == 0 ? king >> 3 : 7 - (king >> 3);
        if (kingRank <= 1)
        {
            ulong front = Attacks.King[king] & PassedMask[us * 64 + king];
            ulong second = us == 0 ? front << 8 : front >> 8;
            mg += 12 * BitOperations.PopCount(front & ownPawns) + 6 * BitOperations.PopCount(second & ownPawns);
        }
    }

    private static int ScaleEndgame(SearchBoard b, int score)
    {
        int strong = score >= 0 ? 0 : 1, weak = strong ^ 1;
        if (b.Pieces[strong * 6] != 0) return score;

        // Sans pion, un avantage d'une pièce mineure ou moins ne gagne presque jamais.
        int lead = NonPawnMaterial(b, strong) - NonPawnMaterial(b, weak);
        if (lead <= 330) return score / 8;

        // Finale gagnée contre un roi seul : pousser le roi au bord et rapprocher le nôtre.
        if (!b.HasNonPawnMaterial(weak) && b.Pieces[weak * 6] == 0)
        {
            int wk = b.KingSquare(weak), sk = b.KingSquare(strong);
            int edge = Math.Max(3 - (wk & 7), (wk & 7) - 4) + Math.Max(3 - (wk >> 3), (wk >> 3) - 4);
            int distance = Math.Abs((wk & 7) - (sk & 7)) + Math.Abs((wk >> 3) - (sk >> 3));
            int bonus = 20 * edge + 8 * (14 - distance);
            return strong == 0 ? score + bonus : score - bonus;
        }
        return score;
    }

    private static int NonPawnMaterial(SearchBoard b, int side)
    {
        int total = 0;
        for (int type = SearchBoard.Knight; type <= SearchBoard.Queen; type++)
            total += BitOperations.PopCount(b.Pieces[side * 6 + type]) * SearchBoard.SeeValue[type];
        return total;
    }

    /// <summary>Roi contre roi, avec au plus une pièce mineure sur l'échiquier.</summary>
    public static bool InsufficientMaterial(SearchBoard b)
    {
        if (b.Phase > 1) return false;
        return (b.Pieces[SearchBoard.Pawn] | b.Pieces[6 + SearchBoard.Pawn]) == 0;
    }
}
