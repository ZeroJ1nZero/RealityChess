using UnityEngine;

/// <summary>기물 종류.</summary>
public enum PieceType { Pawn, Knight, Bishop, Rook, Queen, King }

/// <summary>기물 이름 등 표시용 정보.</summary>
public static class PieceInfo
{
    public static string Name(PieceType t)
    {
        switch (t)
        {
            case PieceType.Pawn: return "폰";
            case PieceType.Knight: return "나이트";
            case PieceType.Bishop: return "비숍";
            case PieceType.Rook: return "룩";
            case PieceType.Queen: return "퀸";
            default: return "킹";
        }
    }

    public static string Side(bool white) => white ? "백" : "흑";

    public static Color SideColor(bool white) =>
        white ? new Color(1f, 0.96f, 0.86f) : new Color(0.55f, 0.75f, 1f);
}
