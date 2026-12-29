using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace ChessLogic.Engine;

/// <summary>
/// Tables d'attaques sur bitboards (a1 = bit 0, h8 = bit 63).
/// Les pièces glissantes utilisent la "hyperbola quintessence" : pas de grosses
/// tables à charger en cache, ce qui convient bien aux processeurs mobiles.
/// </summary>
internal static class Attacks
{
    public const ulong FileA = 0x0101010101010101UL;
    public const ulong FileH = 0x8080808080808080UL;

    public static readonly ulong[] Knight = new ulong[64];
    public static readonly ulong[] King = new ulong[64];
    /// <summary>Cases attaquées par un pion, indexées par couleur * 64 + case (0 = blanc, 1 = noir).</summary>
    public static readonly ulong[] Pawn = new ulong[128];

    // Lignes passant par une case, sans la case elle-même.
    private static readonly ulong[] FileMask = new ulong[64];
    private static readonly ulong[] DiagMask = new ulong[64];
    private static readonly ulong[] AntiMask = new ulong[64];

    /// <summary>Attaques sur une rangée, indexées par (occupation des 6 cases centrales) * 8 + colonne.</summary>
    private static readonly byte[] RankAttacks = new byte[64 * 8];

    static Attacks()
    {
        int[] knightDr = { 1, 2, 2, 1, -1, -2, -2, -1 };
        int[] knightDf = { 2, 1, -1, -2, -2, -1, 1, 2 };
        int[] kingDr = { 1, 1, 1, 0, 0, -1, -1, -1 };
        int[] kingDf = { -1, 0, 1, -1, 1, -1, 0, 1 };

        for (int sq = 0; sq < 64; sq++)
        {
            int r = sq >> 3, f = sq & 7;
            for (int i = 0; i < 8; i++)
            {
                Knight[sq] |= Bit(r + knightDr[i], f + knightDf[i]);
                King[sq] |= Bit(r + kingDr[i], f + kingDf[i]);
            }

            Pawn[sq] = Bit(r + 1, f - 1) | Bit(r + 1, f + 1);
            Pawn[64 + sq] = Bit(r - 1, f - 1) | Bit(r - 1, f + 1);

            for (int d = -7; d <= 7; d++)
            {
                if (d == 0) continue;
                FileMask[sq] |= Bit(r + d, f);
                DiagMask[sq] |= Bit(r + d, f + d);
                AntiMask[sq] |= Bit(r + d, f - d);
            }
        }

        for (int inner = 0; inner < 64; inner++)
        for (int f = 0; f < 8; f++)
        {
            int occ = inner << 1, att = 0;
            for (int t = f + 1; t < 8; t++) { att |= 1 << t; if ((occ & (1 << t)) != 0) break; }
            for (int t = f - 1; t >= 0; t--) { att |= 1 << t; if ((occ & (1 << t)) != 0) break; }
            RankAttacks[inner * 8 + f] = (byte)att;
        }
    }

    private static ulong Bit(int r, int f)
        => r is >= 0 and < 8 && f is >= 0 and < 8 ? 1UL << (r * 8 + f) : 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Line(int sq, ulong occ, ulong mask)
    {
        ulong forward = occ & mask;
        ulong reverse = BinaryPrimitives.ReverseEndianness(forward);
        forward -= 1UL << sq;
        reverse -= 1UL << (sq ^ 56);
        return (forward ^ BinaryPrimitives.ReverseEndianness(reverse)) & mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Bishop(int sq, ulong occ)
        => Line(sq, occ, DiagMask[sq]) | Line(sq, occ, AntiMask[sq]);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Rook(int sq, ulong occ)
    {
        int shift = sq & 56;
        int inner = (int)(occ >> (shift + 1)) & 63;
        return Line(sq, occ, FileMask[sq]) | ((ulong)RankAttacks[inner * 8 + (sq & 7)] << shift);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int PopLsb(ref ulong bb)
    {
        int sq = BitOperations.TrailingZeroCount(bb);
        bb &= bb - 1;
        return sq;
    }
}
