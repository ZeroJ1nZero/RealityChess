using System;

// 서버(Server/server.js)와 주고받는 JSON 메시지. 모든 종류를 한 클래스에 담아 JsonUtility로 읽는다.

[Serializable]
public class NetUser
{
    public string name;
    public int wins, losses, draws;
    public int rank;

    public int Games => wins + losses + draws;
    public string WinRateText => Games == 0 ? "-" : $"{Math.Round(100.0 * wins / Games)}%";
    public string RecordText => $"{wins}승 {losses}패 {draws}무";
}

[Serializable]
public class NetClocks { public float white, black; }

[Serializable]
public class NetRecords { public NetUser white, black; }

[Serializable]
public class NetMove { public int fx, fy, tx, ty, promo = -1; }

[Serializable]
public class NetMsg
{
    public string t;
    public string msg;

    // 로그인
    public bool created;
    public NetUser user;

    // 방 / 대전 시작·재개
    public string code;
    public string color;          // "white" | "black"
    public string white, black;   // 닉네임
    public float clockMs;
    public NetClocks clocks;
    public string turn;
    public NetMove[] moves;
    public bool oppAway;
    public string drawOffer;      // 다시 연결: 답을 기다리는 무승부 요청을 한 쪽 ("white" | "black" | 비어 있음)
    public bool drawBlocked;      // 다시 연결: 거절당해 아직 다시 요청할 수 없음

    // 수 (move)
    public int fx, fy, tx, ty, promo = -1;

    // 끝 (end)
    public string winner;         // "white" | "black" | 비어 있으면 무승부
    public string reason;         // king | nomoves | timeout | leave | disconnect | resign | draw
    public NetRecords records;
    public bool saved;

    // 상대 연결
    public int seconds;

    // 랭킹
    public NetUser[] rows;
    public int total;
    public NetUser me;

    public bool IsWhite => color == "white";
    public bool? WinnerWhite => winner == "white" ? true : winner == "black" ? false : (bool?)null;
}

/// <summary>보내는 메시지. 쓰지 않는 칸은 서버가 무시한다.</summary>
[Serializable]
public class NetOut
{
    public string t;
    public string name, pin, code;
    public int fx, fy, tx, ty, promo = -1;
    public int clockMs;
    public string winner, reason;
    public bool accept;           // draw_reply: 무승부 요청 수락 여부
}
