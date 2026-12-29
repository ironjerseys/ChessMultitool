using System.Numerics;
using System.Runtime.CompilerServices;

namespace ChessLogic.Engine;

/// <summary>
/// Position compacte réservée à la recherche. Aucune allocation pendant la recherche.
/// Pièce = couleur * 6 + type (0..11), 12 = case vide.
/// Coup sur 16 bits : départ (6) | arrivée (6) | drapeau (4).
/// </summary>
internal sealed class SearchBoard
{
    public const int Pawn = 0, Knight = 1, Bishop = 2, Rook = 3, Queen = 4, King = 5, Empty = 12;

    // Bit 4 du drapeau = capture, bit 8 = promotion (2 bits bas : C, F, T, D).
    public const int FlagQuiet = 0, FlagDouble = 1, FlagCastleK = 2, FlagCastleQ = 3,
                     FlagCapture = 4, FlagEnPassant = 5, FlagPromotion = 8;

    private const int MaxHistory = 1024;

    public readonly ulong[] Pieces = new ulong[12];
    public readonly ulong[] Colors = new ulong[2];
    public readonly byte[] Squares = new byte[64];

    public int Side;
    public int EpSquare = -1;
    public int HalfMoves;
    public ulong Key;
    public int ScoreMg, ScoreEg, Phase; // point de vue des blancs, tenus à jour à chaque coup
    private int _castling; // 1 = K, 2 = Q, 4 = k, 8 = q

    private struct Undo
    {
        public ulong Key;
        public int Mg, Eg, Phase, Castling, Ep, HalfMoves, Captured;
    }

    private readonly Undo[] _undo = new Undo[MaxHistory];
    private int _undoCount;

    private static readonly ulong[] PieceKeys = new ulong[12 * 64];
    private static readonly ulong[] CastlingKeys = new ulong[16];
    private static readonly ulong[] EpKeys = new ulong[8];
    private static readonly ulong SideKey;
    private static readonly byte[] CastlingMask = new byte[64];

    static SearchBoard()
    {
        ulong seed = 0x9E3779B97F4A7C15UL;
        ulong Next() // SplitMix64
        {
            seed += 0x9E3779B97F4A7C15UL;
            ulong z = seed;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        for (int i = 0; i < PieceKeys.Length; i++) PieceKeys[i] = Next();
        for (int i = 0; i < CastlingKeys.Length; i++) CastlingKeys[i] = Next();
        for (int i = 0; i < EpKeys.Length; i++) EpKeys[i] = Next();
        SideKey = Next();

        Array.Fill(CastlingMask, (byte)15);
        CastlingMask[4] = 15 & ~3;   // e1
        CastlingMask[7] = 15 & ~1;   // h1
        CastlingMask[0] = 15 & ~2;   // a1
        CastlingMask[60] = 15 & ~12; // e8
        CastlingMask[63] = 15 & ~4;  // h8
        CastlingMask[56] = 15 & ~8;  // a8
    }

    public ulong Occupied
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Colors[0] | Colors[1];
    }

    public static int From(int move) => move & 63;
    public static int To(int move) => (move >> 6) & 63;
    public static int Flag(int move) => move >> 12;
    public static bool IsCapture(int move) => (move & (FlagCapture << 12)) != 0;
    public static bool IsPromotion(int move) => (move & (FlagPromotion << 12)) != 0;
    public static bool IsQuiet(int move) => (move & ((FlagCapture | FlagPromotion) << 12)) == 0;
    public static int PromotionType(int move) => Knight + (Flag(move) & 3);
    private static int Encode(int from, int to, int flag) => from | (to << 6) | (flag << 12);

    // ── Chargement ───────────────────────────────────────────────────────────

    /// <summary>Charge une position FEN (les 4 premiers champs suffisent).</summary>
    public void Load(string fen, int halfMoves = 0)
    {
        Array.Clear(Pieces);
        Array.Clear(Colors);
        Array.Fill(Squares, (byte)Empty);
        Key = 0;
        ScoreMg = ScoreEg = Phase = 0;
        _undoCount = 0;
        _castling = 0;
        EpSquare = -1;
        HalfMoves = halfMoves;

        var parts = fen.Split(' ');
        int row = 7, col = 0;
        foreach (char ch in parts[0])
        {
            if (ch == '/') { row--; col = 0; }
            else if (ch is >= '1' and <= '8') col += ch - '0';
            else
            {
                int type = "pnbrqk".IndexOf(char.ToLowerInvariant(ch));
                Put((char.IsUpper(ch) ? 0 : 6) + type, row * 8 + col++);
            }
        }

        if (Pieces[King] == 0 || Pieces[6 + King] == 0)
            throw new ArgumentException("Les deux rois doivent être présents", nameof(fen));

        Side = parts[1] == "w" ? 0 : 1;
        if (Side == 1) Key ^= SideKey;

        if (parts[2].Contains('K')) _castling |= 1;
        if (parts[2].Contains('Q')) _castling |= 2;
        if (parts[2].Contains('k')) _castling |= 4;
        if (parts[2].Contains('q')) _castling |= 8;
        Key ^= CastlingKeys[_castling];

        if (parts[3] != "-") SetEp((parts[3][1] - '1') * 8 + parts[3][0] - 'a');
    }

    /// <summary>N'enregistre la case en passant que si un pion du camp au trait peut la prendre.</summary>
    private void SetEp(int sq)
    {
        if ((Attacks.Pawn[(Side ^ 1) * 64 + sq] & Pieces[Side * 6 + Pawn]) == 0) return;
        EpSquare = sq;
        Key ^= EpKeys[sq & 7];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Put(int piece, int sq)
    {
        int index = piece * 64 + sq;
        ulong bit = 1UL << sq;
        Pieces[piece] |= bit;
        Colors[piece >= 6 ? 1 : 0] |= bit;
        Squares[sq] = (byte)piece;
        Key ^= PieceKeys[index];
        ScoreMg += Evaluation.Mg[index];
        ScoreEg += Evaluation.Eg[index];
        Phase += Evaluation.PhaseWeight[piece];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Remove(int piece, int sq)
    {
        int index = piece * 64 + sq;
        ulong bit = 1UL << sq;
        Pieces[piece] ^= bit;
        Colors[piece >= 6 ? 1 : 0] ^= bit;
        Squares[sq] = Empty;
        Key ^= PieceKeys[index];
        ScoreMg -= Evaluation.Mg[index];
        ScoreEg -= Evaluation.Eg[index];
        Phase -= Evaluation.PhaseWeight[piece];
    }

    // ── Jouer / annuler ──────────────────────────────────────────────────────

    private ref Undo PushUndo(int captured)
    {
        ref Undo u = ref _undo[_undoCount++];
        u.Key = Key;
        u.Mg = ScoreMg;
        u.Eg = ScoreEg;
        u.Phase = Phase;
        u.Castling = _castling;
        u.Ep = EpSquare;
        u.HalfMoves = HalfMoves;
        u.Captured = captured;
        return ref u;
    }

    private void RestoreState(in Undo u)
    {
        Key = u.Key;
        ScoreMg = u.Mg;
        ScoreEg = u.Eg;
        Phase = u.Phase;
        _castling = u.Castling;
        EpSquare = u.Ep;
        HalfMoves = u.HalfMoves;
    }

    /// <summary>Joue un coup pseudo-légal. Renvoie false (coup annulé) s'il laisse le roi en échec.</summary>
    public bool Make(int move)
    {
        int from = From(move), to = To(move), flag = Flag(move);
        int us = Side, piece = Squares[from];
        int captureSq = flag == FlagEnPassant ? to ^ 8 : to;
        int captured = Squares[captureSq];

        PushUndo(captured);

        if (EpSquare >= 0) { Key ^= EpKeys[EpSquare & 7]; EpSquare = -1; }

        if (captured != Empty) Remove(captured, captureSq);
        Remove(piece, from);
        Put((flag & FlagPromotion) != 0 ? us * 6 + PromotionType(move) : piece, to);

        if (flag == FlagCastleK) { Remove(us * 6 + Rook, to + 1); Put(us * 6 + Rook, to - 1); }
        else if (flag == FlagCastleQ) { Remove(us * 6 + Rook, to - 2); Put(us * 6 + Rook, to + 1); }

        int castling = _castling & CastlingMask[from] & CastlingMask[to];
        if (castling != _castling)
        {
            Key ^= CastlingKeys[_castling] ^ CastlingKeys[castling];
            _castling = castling;
        }

        HalfMoves = captured != Empty || piece == us * 6 + Pawn ? 0 : HalfMoves + 1;
        Side = us ^ 1;
        Key ^= SideKey;
        if (flag == FlagDouble) SetEp(to ^ 8);

        if (IsAttacked(KingSquare(us), us ^ 1))
        {
            Unmake(move);
            return false;
        }
        return true;
    }

    public void Unmake(int move)
    {
        int from = From(move), to = To(move), flag = Flag(move);
        Side ^= 1;
        int us = Side;
        ref Undo u = ref _undo[--_undoCount];

        int piece = (flag & FlagPromotion) != 0 ? us * 6 + Pawn : Squares[to];
        Remove(Squares[to], to);
        Put(piece, from);
        if (u.Captured != Empty) Put(u.Captured, flag == FlagEnPassant ? to ^ 8 : to);

        if (flag == FlagCastleK) { Remove(us * 6 + Rook, to - 1); Put(us * 6 + Rook, to + 1); }
        else if (flag == FlagCastleQ) { Remove(us * 6 + Rook, to + 1); Put(us * 6 + Rook, to - 2); }

        RestoreState(u);
    }

    public void MakeNull()
    {
        PushUndo(Empty);
        if (EpSquare >= 0) { Key ^= EpKeys[EpSquare & 7]; EpSquare = -1; }
        Side ^= 1;
        Key ^= SideKey;
        HalfMoves = 0; // interdit de détecter une répétition à travers un coup nul
    }

    public void UnmakeNull()
    {
        Side ^= 1;
        RestoreState(_undo[--_undoCount]);
    }

    /// <summary>La position courante est-elle déjà apparue depuis la racine de la recherche ?</summary>
    public bool IsRepetitionInSearch()
    {
        int oldest = Math.Max(0, _undoCount - HalfMoves);
        for (int i = _undoCount - 4; i >= oldest; i -= 2)
            if (_undo[i].Key == Key) return true;
        return false;
    }

    // ── Attaques ─────────────────────────────────────────────────────────────

    public int KingSquare(int side) => BitOperations.TrailingZeroCount(Pieces[side * 6 + King]);

    public bool InCheck => IsAttacked(KingSquare(Side), Side ^ 1);

    public bool IsAttacked(int sq, int by)
    {
        int b = by * 6;
        if ((Attacks.Knight[sq] & Pieces[b + Knight]) != 0) return true;
        if ((Attacks.Pawn[(by ^ 1) * 64 + sq] & Pieces[b + Pawn]) != 0) return true;
        if ((Attacks.King[sq] & Pieces[b + King]) != 0) return true;
        ulong occ = Occupied, queens = Pieces[b + Queen];
        return (Attacks.Bishop(sq, occ) & (Pieces[b + Bishop] | queens)) != 0
            || (Attacks.Rook(sq, occ) & (Pieces[b + Rook] | queens)) != 0;
    }

    private ulong AttackersTo(int sq, ulong occ)
    {
        return (Attacks.Pawn[64 + sq] & Pieces[Pawn])
             | (Attacks.Pawn[sq] & Pieces[6 + Pawn])
             | (Attacks.Knight[sq] & (Pieces[Knight] | Pieces[6 + Knight]))
             | (Attacks.King[sq] & (Pieces[King] | Pieces[6 + King]))
             | (Attacks.Bishop(sq, occ) & (Pieces[Bishop] | Pieces[6 + Bishop] | Pieces[Queen] | Pieces[6 + Queen]))
             | (Attacks.Rook(sq, occ) & (Pieces[Rook] | Pieces[6 + Rook] | Pieces[Queen] | Pieces[6 + Queen]));
    }

    public static readonly int[] SeeValue = { 100, 320, 330, 500, 950, 20000, 0 };

    /// <summary>
    /// Échange statique : l'échange déclenché par ce coup rapporte-t-il au moins threshold ?
    /// </summary>
    public bool SeeAtLeast(int move, int threshold)
    {
        int from = From(move), to = To(move), flag = Flag(move);
        if (flag is FlagCastleK or FlagCastleQ) return threshold <= 0;

        int victim = flag == FlagEnPassant ? Pawn : Squares[to] == Empty ? 6 : Squares[to] % 6;
        int attacker = Squares[from] % 6;
        int balance = SeeValue[victim] - threshold;
        if (IsPromotion(move))
        {
            attacker = PromotionType(move);
            balance += SeeValue[attacker] - SeeValue[Pawn];
        }
        if (balance < 0) return false;
        balance -= SeeValue[attacker];
        if (balance >= 0) return true;

        ulong occ = (Occupied ^ (1UL << from)) | (1UL << to);
        if (flag == FlagEnPassant) occ ^= 1UL << (to ^ 8);

        ulong diagonal = Pieces[Bishop] | Pieces[6 + Bishop] | Pieces[Queen] | Pieces[6 + Queen];
        ulong straight = Pieces[Rook] | Pieces[6 + Rook] | Pieces[Queen] | Pieces[6 + Queen];
        ulong attackers = AttackersTo(to, occ) & occ;
        int side = Side ^ 1;

        while (true)
        {
            ulong own = attackers & Colors[side];
            if (own == 0) break;

            int type = Pawn;
            while ((own & Pieces[side * 6 + type]) == 0) type++;

            // Le roi ne peut pas reprendre sur une case encore défendue.
            if (type == King && (attackers & Colors[side ^ 1]) != 0) break;

            ulong candidates = own & Pieces[side * 6 + type];
            occ ^= candidates & (0 - candidates);
            if (type is Pawn or Bishop or Queen) attackers |= Attacks.Bishop(to, occ) & diagonal;
            if (type is Rook or Queen) attackers |= Attacks.Rook(to, occ) & straight;
            attackers &= occ;

            side ^= 1;
            balance = -balance - 1 - SeeValue[type];
            if (balance >= 0) break;
        }

        return side != Side; // le camp qui ne peut plus reprendre perd l'échange
    }

    // ── Génération de coups ──────────────────────────────────────────────────

    /// <summary>Génère les coups pseudo-légaux à partir de l'index start et renvoie l'index de fin.</summary>
    public int Generate(int[] list, int start, bool tacticalOnly)
    {
        int n = start, us = Side, o = us * 6;
        ulong occ = Occupied, empty = ~occ;
        // Une position importée peut laisser le roi adverse en prise : on ne le capture jamais.
        ulong enemies = Colors[us ^ 1] & ~Pieces[(us ^ 1) * 6 + King];

        n = GeneratePawns(list, n, us, empty, enemies, tacticalOnly);

        ulong targets = tacticalOnly ? enemies : enemies | empty;
        for (int type = Knight; type <= King; type++)
        {
            ulong bb = Pieces[o + type];
            while (bb != 0)
            {
                int from = Attacks.PopLsb(ref bb);
                ulong att = targets & type switch
                {
                    Knight => Attacks.Knight[from],
                    Bishop => Attacks.Bishop(from, occ),
                    Rook => Attacks.Rook(from, occ),
                    Queen => Attacks.Bishop(from, occ) | Attacks.Rook(from, occ),
                    _ => Attacks.King[from],
                };
                while (att != 0)
                {
                    int to = Attacks.PopLsb(ref att);
                    list[n++] = Encode(from, to, Squares[to] == Empty ? FlagQuiet : FlagCapture);
                }
            }
        }

        return tacticalOnly ? n : GenerateCastling(list, n, us, occ);
    }

    private int GeneratePawns(int[] list, int n, int us, ulong empty, ulong enemies, bool tacticalOnly)
    {
        ulong pawns = Pieces[us * 6 + Pawn];
        int up = us == 0 ? 8 : -8;
        ulong lastRank = us == 0 ? 0xFF00000000000000UL : 0xFFUL;
        ulong thirdRank = us == 0 ? 0xFF0000UL : 0xFF0000000000UL;

        ulong single = (us == 0 ? pawns << 8 : pawns >> 8) & empty;
        ulong promotions = single & lastRank;
        while (promotions != 0)
        {
            int to = Attacks.PopLsb(ref promotions);
            n = AddPromotions(list, n, to - up, to, FlagPromotion);
        }

        if (!tacticalOnly)
        {
            ulong pushes = single & ~lastRank;
            while (pushes != 0)
            {
                int to = Attacks.PopLsb(ref pushes);
                list[n++] = Encode(to - up, to, FlagQuiet);
            }
            ulong stepped = single & thirdRank;
            ulong doubles = (us == 0 ? stepped << 8 : stepped >> 8) & empty;
            while (doubles != 0)
            {
                int to = Attacks.PopLsb(ref doubles);
                list[n++] = Encode(to - 2 * up, to, FlagDouble);
            }
        }

        while (pawns != 0)
        {
            int from = Attacks.PopLsb(ref pawns);
            ulong att = Attacks.Pawn[us * 64 + from];
            ulong caps = att & enemies;
            while (caps != 0)
            {
                int to = Attacks.PopLsb(ref caps);
                if (((1UL << to) & lastRank) != 0) n = AddPromotions(list, n, from, to, FlagPromotion | FlagCapture);
                else list[n++] = Encode(from, to, FlagCapture);
            }
            if (EpSquare >= 0 && (att & (1UL << EpSquare)) != 0)
                list[n++] = Encode(from, EpSquare, FlagEnPassant);
        }
        return n;
    }

    private static int AddPromotions(int[] list, int n, int from, int to, int flag)
    {
        for (int p = 3; p >= 0; p--) list[n++] = Encode(from, to, flag | p);
        return n;
    }

    private int GenerateCastling(int[] list, int n, int us, ulong occ)
    {
        int rights = (_castling >> (us * 2)) & 3;
        if (rights == 0) return n;

        int k = us * 56 + 4, them = us ^ 1;
        if (IsAttacked(k, them)) return n;
        // La case d'arrivée du roi est vérifiée par Make.
        if ((rights & 1) != 0 && (occ & (0x60UL << (us * 56))) == 0 && !IsAttacked(k + 1, them))
            list[n++] = Encode(k, k + 2, FlagCastleK);
        if ((rights & 2) != 0 && (occ & (0x0EUL << (us * 56))) == 0 && !IsAttacked(k - 1, them))
            list[n++] = Encode(k, k - 2, FlagCastleQ);
        return n;
    }

    public bool HasNonPawnMaterial(int side)
        => (Colors[side] & ~(Pieces[side * 6 + Pawn] | Pieces[side * 6 + King])) != 0;

    /// <summary>Compte les feuilles de l'arbre légal (validation du générateur).</summary>
    public long Perft(int depth)
    {
        if (depth == 0) return 1;
        var moves = new int[256];
        int count = Generate(moves, 0, false);
        long nodes = 0;
        for (int i = 0; i < count; i++)
        {
            if (!Make(moves[i])) continue;
            nodes += Perft(depth - 1);
            Unmake(moves[i]);
        }
        return nodes;
    }
}
