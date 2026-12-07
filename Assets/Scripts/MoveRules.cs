using System.Collections.Generic;
using UnityEngine;

public enum ActionKind
{
    Move,          // 빈 칸으로 이동
    KillAndMove,   // 공격력 >= 상대 체력: 처치 후 그 칸으로 이동
    RangedAttack   // 공격력 <  상대 체력: 제자리에서 데미지만
}

public struct ChessAction
{
    public Vector2Int to;
    public ActionKind kind;
    public ChessPiece target;
    public bool IsAttack => kind != ActionKind.Move;
}

/// <summary>
/// 이동·공격 범위는 일반 체스와 같다. 체크/체크메이트, 캐슬링, 앙파상은 없다.
/// </summary>
public static class MoveRules
{
    public const int Size = 8;

    static readonly Vector2Int[] Ortho = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
    static readonly Vector2Int[] Diag = { new(1, 1), new(1, -1), new(-1, 1), new(-1, -1) };
    static readonly Vector2Int[] All =
        { new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1) };
    static readonly Vector2Int[] KnightJumps =
        { new(1, 2), new(2, 1), new(2, -1), new(1, -2), new(-1, -2), new(-2, -1), new(-2, 1), new(-1, 2) };

    public static bool InBounds(Vector2Int s) => s.x >= 0 && s.x < Size && s.y >= 0 && s.y < Size;

    public static List<ChessAction> GetActions(ChessPiece p, ChessPiece[,] board)
    {
        var list = new List<ChessAction>();
        switch (p.type)
        {
            case PieceType.Pawn: Pawn(p, board, list); break;
            case PieceType.Knight: Steps(p, board, KnightJumps, list); break;
            case PieceType.King: Steps(p, board, All, list); break;
            case PieceType.Bishop: Slides(p, board, Diag, list); break;
            case PieceType.Rook: Slides(p, board, Ortho, list); break;
            case PieceType.Queen: Slides(p, board, All, list); break;
        }
        return list;
    }

    public static ChessAction Attack(ChessPiece attacker, ChessPiece target)
    {
        return new ChessAction
        {
            to = target.square,
            target = target,
            kind = attacker.attack >= target.health ? ActionKind.KillAndMove : ActionKind.RangedAttack
        };
    }

    static ChessPiece At(ChessPiece[,] b, Vector2Int s) => b[s.x, s.y];

    static void Pawn(ChessPiece p, ChessPiece[,] b, List<ChessAction> list)
    {
        int dir = p.isWhite ? 1 : -1;
        int startRank = p.isWhite ? 1 : 6;

        var one = p.square + new Vector2Int(0, dir);
        if (InBounds(one) && At(b, one) == null)
        {
            list.Add(new ChessAction { to = one, kind = ActionKind.Move });
            var two = p.square + new Vector2Int(0, dir * 2);
            if (p.square.y == startRank && InBounds(two) && At(b, two) == null)
                list.Add(new ChessAction { to = two, kind = ActionKind.Move });
        }

        foreach (int dx in new[] { -1, 1 })
        {
            var d = p.square + new Vector2Int(dx, dir);
            if (!InBounds(d)) continue;
            var t = At(b, d);
            if (t != null && t.isWhite != p.isWhite) list.Add(Attack(p, t));
        }
    }

    static void Steps(ChessPiece p, ChessPiece[,] b, Vector2Int[] offsets, List<ChessAction> list)
    {
        foreach (var o in offsets)
        {
            var s = p.square + o;
            if (!InBounds(s)) continue;
            var t = At(b, s);
            if (t == null) list.Add(new ChessAction { to = s, kind = ActionKind.Move });
            else if (t.isWhite != p.isWhite) list.Add(Attack(p, t));
        }
    }

    static void Slides(ChessPiece p, ChessPiece[,] b, Vector2Int[] dirs, List<ChessAction> list)
    {
        foreach (var d in dirs)
        {
            var s = p.square + d;
            while (InBounds(s))
            {
                var t = At(b, s);
                if (t == null) list.Add(new ChessAction { to = s, kind = ActionKind.Move });
                else
                {
                    if (t.isWhite != p.isWhite) list.Add(Attack(p, t));
                    break;
                }
                s += d;
            }
        }
    }
}
