using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 싱글 모드 AI ("보통" 한 가지).
/// 실제 기물을 건드리지 않고 보드를 숫자로 복사해 두 수(내 수 → 상대 응수)를 읽고,
/// 그 뒤에 이어지는 처치(잡기)만 조금 더 따라가 본다. 이동·공격 범위는 MoveRules와 같다.
/// </summary>
public static class ChessAI
{
    const int Size = MoveRules.Size;
    const float KingDead = 100000f;
    const int SearchDepth = 2;     // AI 수 + 상대 응수
    const int CaptureDepth = 4;    // 그 뒤로 따라가 보는 처치 수
    const float RandomSpread = 0.15f; // 거의 같은 점수의 수 중에서는 무작위로 고른다

    // 기물 가치 (일반 체스 기준). 체력이 깎이면 가치도 조금 줄어든다.
    static readonly float[] Value = { 1f, 3f, 3f, 5f, 9f, 0f }; // PieceType 순서: Pawn, Knight, Bishop, Rook, Queen, King
    const float KingHpValue = 1.5f; // 킹 체력 1의 가치

    public struct Move
    {
        public Vector2Int from, to;
        public ActionKind kind;
    }

    /// <summary>숫자로만 된 보드 복사본. type이 -1이면 빈 칸.</summary>
    class Sim
    {
        public readonly int[] type = new int[Size * Size];
        public readonly bool[] white = new bool[Size * Size];
        public readonly int[] hp = new int[Size * Size];
        public readonly int[] max = new int[Size * Size];
        public readonly int[] atk = new int[Size * Size];
        public bool whiteKingDead, blackKingDead;
        public int queenHp, queenAtk;

        public Sim Clone()
        {
            var s = new Sim();
            System.Array.Copy(type, s.type, type.Length);
            System.Array.Copy(white, s.white, white.Length);
            System.Array.Copy(hp, s.hp, hp.Length);
            System.Array.Copy(max, s.max, max.Length);
            System.Array.Copy(atk, s.atk, atk.Length);
            s.whiteKingDead = whiteKingDead;
            s.blackKingDead = blackKingDead;
            s.queenHp = queenHp;
            s.queenAtk = queenAtk;
            return s;
        }
    }

    static int Idx(Vector2Int s) => s.x * Size + s.y;

    static Sim FromBoard(ChessPiece[,] board, ChessPiece queenPrefab)
    {
        var s = new Sim
        {
            queenHp = queenPrefab != null ? queenPrefab.maxHealth : 5,
            queenAtk = queenPrefab != null ? queenPrefab.attack : 3,
        };
        for (int i = 0; i < s.type.Length; i++) s.type[i] = -1;
        for (int x = 0; x < Size; x++)
        for (int y = 0; y < Size; y++)
        {
            var p = board[x, y];
            if (p == null || p.isDead) continue;
            int i = x * Size + y;
            s.type[i] = (int)p.type;
            s.white[i] = p.isWhite;
            s.hp[i] = p.health;
            s.max[i] = Mathf.Max(1, p.maxHealth);
            s.atk[i] = p.attack;
        }
        return s;
    }

    // ================= 수 고르기 =================

    /// <summary>지금 보드에서 white 쪽이 둘 수를 고른다. 둘 수가 없으면 false.</summary>
    public static bool ChooseMove(ChessPiece[,] board, bool white, ChessPiece queenPrefab, out Move best)
    {
        var root = FromBoard(board, queenPrefab);
        var moves = Generate(root, white);
        best = default;
        if (moves.Count == 0) return false;
        Order(root, moves);

        var scores = new float[moves.Count];
        float top = float.NegativeInfinity;
        for (int i = 0; i < moves.Count; i++)
        {
            var child = root.Clone();
            Apply(child, moves[i]);
            scores[i] = -Search(child, !white, SearchDepth - 1, float.NegativeInfinity, float.PositiveInfinity);
            if (scores[i] > top) top = scores[i];
        }

        // 가장 좋은 수와 거의 같은 수들 중에서 무작위로 (매번 똑같이 두지 않게)
        var candidates = new List<int>();
        for (int i = 0; i < moves.Count; i++)
            if (scores[i] >= top - RandomSpread) candidates.Add(i);
        best = moves[candidates[Random.Range(0, candidates.Count)]];
        return true;
    }

    /// <summary>white 쪽 입장에서 본 형세 (남은 기물·체력). 양수면 유리.</summary>
    public static float Evaluate(ChessPiece[,] board, bool white, ChessPiece queenPrefab)
        => Evaluate(FromBoard(board, queenPrefab), white);

    static float Search(Sim s, bool side, int depth, float alpha, float beta)
    {
        if (s.whiteKingDead || s.blackKingDead) return Terminal(s, side, depth);
        if (depth <= 0) return Captures(s, side, CaptureDepth, alpha, beta);

        var moves = Generate(s, side);
        if (moves.Count == 0) return 0f; // 둘 수 없으면 무승부
        Order(s, moves);

        float best = float.NegativeInfinity;
        foreach (var m in moves)
        {
            var child = s.Clone();
            Apply(child, m);
            float v = -Search(child, !side, depth - 1, -beta, -alpha);
            if (v > best) best = v;
            if (v > alpha) alpha = v;
            if (alpha >= beta) break;
        }
        return best;
    }

    /// <summary>처치(잡고 이동)만 이어서 따라가 본다. 아무것도 안 하는 편이 낫다면 그 점수를 쓴다.</summary>
    static float Captures(Sim s, bool side, int depth, float alpha, float beta)
    {
        if (s.whiteKingDead || s.blackKingDead) return Terminal(s, side, depth);
        float stand = Evaluate(s, side);
        if (depth <= 0 || stand >= beta) return stand;
        if (stand > alpha) alpha = stand;

        var moves = Generate(s, side);
        Order(s, moves);
        foreach (var m in moves)
        {
            if (m.kind != ActionKind.KillAndMove) continue;
            var child = s.Clone();
            Apply(child, m);
            float v = -Captures(child, !side, depth - 1, -beta, -alpha);
            if (v > alpha) alpha = v;
            if (alpha >= beta) break;
        }
        return alpha;
    }

    /// <summary>킹이 쓰러진 상태. 더 빨리 이기고, 더 늦게 지는 쪽을 고른다.</summary>
    static float Terminal(Sim s, bool side, int depth)
    {
        bool myKingDead = side ? s.whiteKingDead : s.blackKingDead;
        return myKingDead ? -KingDead - depth : KingDead + depth;
    }

    static float Evaluate(Sim s, bool side)
    {
        if (s.whiteKingDead || s.blackKingDead) return Terminal(s, side, 0);
        float score = 0f;
        for (int i = 0; i < s.type.Length; i++)
        {
            int t = s.type[i];
            if (t < 0) continue;
            float v;
            if (t == (int)PieceType.King) v = s.hp[i] * KingHpValue;
            else
            {
                v = Value[t] * (0.6f + 0.4f * s.hp[i] / s.max[i]);
                int x = i / Size, y = i % Size;
                if (t == (int)PieceType.Pawn) v += 0.05f * (s.white[i] ? y - 1 : 6 - y);          // 앞으로 나간 폰
                else if (t == (int)PieceType.Knight || t == (int)PieceType.Bishop)
                    v += 0.1f - 0.03f * (Mathf.Abs(x - 3.5f) + Mathf.Abs(y - 3.5f));               // 가운데 쪽 나이트·비숍
            }
            score += s.white[i] == side ? v : -v;
        }
        return score;
    }

    // ================= 수 만들기 / 실행 (MoveRules와 같은 규칙) =================

    static readonly Vector2Int[] Ortho = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
    static readonly Vector2Int[] Diag = { new(1, 1), new(1, -1), new(-1, 1), new(-1, -1) };
    static readonly Vector2Int[] All =
        { new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1) };
    static readonly Vector2Int[] KnightJumps =
        { new(1, 2), new(2, 1), new(2, -1), new(1, -2), new(-1, -2), new(-2, -1), new(-2, 1), new(-1, 2) };

    static List<Move> Generate(Sim s, bool side)
    {
        var list = new List<Move>(48);
        for (int i = 0; i < s.type.Length; i++)
        {
            if (s.type[i] < 0 || s.white[i] != side) continue;
            var from = new Vector2Int(i / Size, i % Size);
            switch ((PieceType)s.type[i])
            {
                case PieceType.Pawn: Pawn(s, from, list); break;
                case PieceType.Knight: Steps(s, from, KnightJumps, list); break;
                case PieceType.King: Steps(s, from, All, list); break;
                case PieceType.Bishop: Slides(s, from, Diag, list); break;
                case PieceType.Rook: Slides(s, from, Ortho, list); break;
                case PieceType.Queen: Slides(s, from, All, list); break;
            }
        }
        return list;
    }

    static void AddAttack(Sim s, Vector2Int from, Vector2Int to, List<Move> list)
    {
        int a = Idx(from), t = Idx(to);
        list.Add(new Move { from = from, to = to, kind = s.atk[a] >= s.hp[t] ? ActionKind.KillAndMove : ActionKind.RangedAttack });
    }

    static void Pawn(Sim s, Vector2Int from, List<Move> list)
    {
        bool w = s.white[Idx(from)];
        int dir = w ? 1 : -1;
        var one = from + new Vector2Int(0, dir);
        if (MoveRules.InBounds(one) && s.type[Idx(one)] < 0)
        {
            list.Add(new Move { from = from, to = one, kind = ActionKind.Move });
            var two = from + new Vector2Int(0, dir * 2);
            if (from.y == (w ? 1 : 6) && MoveRules.InBounds(two) && s.type[Idx(two)] < 0)
                list.Add(new Move { from = from, to = two, kind = ActionKind.Move });
        }
        foreach (int dx in new[] { -1, 1 })
        {
            var d = from + new Vector2Int(dx, dir);
            if (!MoveRules.InBounds(d)) continue;
            int t = Idx(d);
            if (s.type[t] >= 0 && s.white[t] != w) AddAttack(s, from, d, list);
        }
    }

    static void Steps(Sim s, Vector2Int from, Vector2Int[] offsets, List<Move> list)
    {
        bool w = s.white[Idx(from)];
        foreach (var o in offsets)
        {
            var to = from + o;
            if (!MoveRules.InBounds(to)) continue;
            int t = Idx(to);
            if (s.type[t] < 0) list.Add(new Move { from = from, to = to, kind = ActionKind.Move });
            else if (s.white[t] != w) AddAttack(s, from, to, list);
        }
    }

    static void Slides(Sim s, Vector2Int from, Vector2Int[] dirs, List<Move> list)
    {
        bool w = s.white[Idx(from)];
        foreach (var d in dirs)
        {
            var to = from + d;
            while (MoveRules.InBounds(to))
            {
                int t = Idx(to);
                if (s.type[t] < 0) list.Add(new Move { from = from, to = to, kind = ActionKind.Move });
                else
                {
                    if (s.white[t] != w) AddAttack(s, from, to, list);
                    break;
                }
                to += d;
            }
        }
    }

    static void Apply(Sim s, Move m)
    {
        int f = Idx(m.from), t = Idx(m.to);
        if (m.kind == ActionKind.RangedAttack)
        {
            s.hp[t] = Mathf.Max(0, s.hp[t] - s.atk[f]);
            return;
        }
        if (m.kind == ActionKind.KillAndMove && s.type[t] == (int)PieceType.King)
        {
            if (s.white[t]) s.whiteKingDead = true; else s.blackKingDead = true;
        }
        s.type[t] = s.type[f]; s.white[t] = s.white[f]; s.hp[t] = s.hp[f]; s.max[t] = s.max[f]; s.atk[t] = s.atk[f];
        s.type[f] = -1;

        // 프로모션: AI는 항상 퀸, 상대도 퀸으로 가정한다. 새 기물은 체력이 가득 찬다.
        if (s.type[t] == (int)PieceType.Pawn && m.to.y == (s.white[t] ? Size - 1 : 0))
        {
            s.type[t] = (int)PieceType.Queen;
            s.hp[t] = s.max[t] = s.queenHp;
            s.atk[t] = s.queenAtk;
        }
    }

    /// <summary>처치 → 원거리 공격 → 이동 순으로, 처치는 비싼 기물을 먼저 본다 (가지치기가 잘 되게).</summary>
    static void Order(Sim s, List<Move> moves)
    {
        float Key(Move m)
        {
            int t = Idx(m.to);
            if (m.kind == ActionKind.KillAndMove) return 100f + (s.type[t] == (int)PieceType.King ? 1000f : Value[s.type[t]] * 10f) - Value[s.type[Idx(m.from)]];
            if (m.kind == ActionKind.RangedAttack) return 50f + (s.type[t] == (int)PieceType.King ? 20f : Value[s.type[t]]);
            return 0f;
        }
        moves.Sort((a, b) => Key(b).CompareTo(Key(a)));
    }
}
