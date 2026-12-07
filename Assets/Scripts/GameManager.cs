using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public enum GameState { Menu, Playing, Animating, Promotion, GameOver }

/// <summary>같은 화면 대전 / 싱글 모드(AI 상대) / 온라인 대전.</summary>
public enum GameMode { Local, Single, Online }

/// <summary>
/// 보드 상태, 입력, 룰 진행을 담당한다.
/// 프리팹·머티리얼 참조는 RealityChess/프로젝트 자동 구성 메뉴가 채워 준다.
/// </summary>
public class GameManager : MonoBehaviour
{
    [Header("기물 프리팹 (Assets/Prefabs)")]
    public ChessPiece pawnPrefab;
    public ChessPiece knightPrefab;
    public ChessPiece bishopPrefab;
    public ChessPiece rookPrefab;
    public ChessPiece queenPrefab;
    public ChessPiece kingPrefab;

    [Header("머티리얼")]
    public Material whitePieceMaterial;
    public Material blackPieceMaterial;
    public Material tileMaterial;
    public Material frameMaterial;

    [Header("보드 색")]
    public Color lightTileColor = new Color(0.93f, 0.86f, 0.72f);
    public Color darkTileColor = new Color(0.55f, 0.38f, 0.25f);
    public Color selectedColor = new Color(1f, 0.85f, 0.2f);
    public Color moveColor = new Color(0.3f, 0.85f, 0.4f);
    public Color killColor = new Color(0.95f, 0.2f, 0.2f);
    public Color rangedColor = new Color(1f, 0.55f, 0.1f);
    public Color hoverColor = Color.white;

    [Header("시간제한 (체스 시계)")]
    [Tooltip("각자 갖는 전체 시간(초). 자기 차례에만 줄어들고, 0이 되면 패배.")]
    public float timePerPlayer = 300f;
    [Tooltip("남은 시간이 이 값(초) 이하이면 빨간색으로 표시.")]
    public float lowTimeWarning = 30f;
    public float whiteTimeLeft = 300f;
    public float blackTimeLeft = 300f;

    [Header("싱글 모드 AI")]
    [Tooltip("AI가 수를 두기 전에 기다리는 시간(초, 최소~최대 사이 무작위).")]
    public Vector2 aiThinkSeconds = new Vector2(0.8f, 1.6f);
    [Tooltip("AI가 무승부 요청을 받아들이는 기준: AI 형세(기물 가치·체력)가 이만큼 이상 불리할 때만 수락. 폰 1개 ≈ 1.")]
    public float aiDrawAcceptBehind = 2f;

    [Header("연출")]
    public float moveDuration = 0.35f;
    public float attackDuration = 0.3f;

    [Header("연결")]
    public Camera mainCamera;
    public UIManager ui;
    public SoundManager sound;
    public EndingFX endingFx;
    public NetClient net;

    public GameState State { get; private set; } = GameState.Menu;
    public bool WhiteTurn { get; private set; } = true;
    public ChessPiece Selected => selected;

    public GameMode Mode { get; private set; } = GameMode.Local;
    /// <summary>온라인 대전 중인지.</summary>
    public bool Online => Mode == GameMode.Online;
    /// <summary>싱글 모드(AI 상대)인지.</summary>
    public bool Single => Mode == GameMode.Single;
    /// <summary>온라인·싱글에서 내가 백인지 (싱글은 항상 백).</summary>
    public bool MyWhite { get; private set; }
    public string WhiteName { get; private set; }
    public string BlackName { get; private set; }
    /// <summary>같은 화면 대전은 언제나 true, 그 밖에는 내 차례일 때만.</summary>
    public bool MyTurn => Mode == GameMode.Local || WhiteTurn == MyWhite;

    // ---------- 항복 / 무승부 요청 ----------
    readonly bool[] drawBlocked = new bool[2]; // [0] 백, [1] 흑: 요청이 거절된 뒤 한 수를 두기 전까지 다시 요청할 수 없다
    bool drawPending;                           // 내 무승부 요청이 답을 기다리는 중
    bool drawDialogOpen;                        // 온라인: 상대의 요청에 답하는 창이 떠 있음
    float aiMoveAt = -1f;                       // 싱글: AI가 수를 둘 시각
    static int SideIndex(bool white) => white ? 0 : 1;

    readonly Queue<NetMsg> remoteMoves = new Queue<NetMsg>();
    NetMsg serverEnd;              // 서버가 알려 준 최종 결과 (전적 포함)
    bool endingStarted;            // 승부 연출/결과 화면이 이미 시작됨
    bool pendingSend;              // 프로모션을 고른 뒤 보낼 내 수
    Vector2Int pendingFrom, pendingTo;
    float resumeDeadline = -1f;    // 다시 연결한 뒤 이어 두기 응답을 기다리는 시한
    Vector3 cameraHomePos;
    Quaternion cameraHomeRot;

    readonly ChessPiece[,] board = new ChessPiece[MoveRules.Size, MoveRules.Size];
    readonly List<ChessPiece> pieces = new List<ChessPiece>();
    Renderer[,] tiles;
    MaterialPropertyBlock tileBlock;
    Transform piecesRoot;

    ChessPiece selected;
    List<ChessAction> selectedActions = new List<ChessAction>();
    Vector2Int hoverSquare = new Vector2Int(-1, -1);
    ChessPiece pendingPromotion;

    static readonly PieceType[] BackRank =
    {
        PieceType.Rook, PieceType.Knight, PieceType.Bishop, PieceType.Queen,
        PieceType.King, PieceType.Bishop, PieceType.Knight, PieceType.Rook
    };

    public static Vector3 SquareToWorld(Vector2Int s) => new Vector3(s.x, 0f, s.y);

    void Start()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        if (ui == null) ui = GetComponent<UIManager>();
        if (sound == null) sound = GetComponent<SoundManager>();
        if (endingFx == null) endingFx = GetComponent<EndingFX>();
        if (endingFx == null) endingFx = gameObject.AddComponent<EndingFX>();
        endingFx.Init(mainCamera);
        cameraHomePos = mainCamera.transform.position;
        cameraHomeRot = mainCamera.transform.rotation;

        if (net == null) net = GetComponent<NetClient>();
        if (net == null) net = gameObject.AddComponent<NetClient>();
        net.OnMessage += OnNetMessage;

        ui.Build(this, sound, net);
        BuildBoard();
        SetupPieces();       // 메뉴 뒤 배경으로 보이는 초기 배치
        ui.ShowMenu();

        // 전에 로그인한 적이 있으면 조용히 로그인한다 → 대전 중에 창을 닫았다가 30초 안에 다시 열면 이어서 둔다
        net.TryAutoLogin();
    }

    // ================= 게임 흐름 =================

    /// <summary>같은 화면 대전 (한 화면에서 둘이 번갈아 둔다, 전적에 반영하지 않음).</summary>
    public void StartGame()
    {
        Mode = GameMode.Local;
        BeginBoard(timePerPlayer);
        ui.ShowGame();
        ui.SetPlayers(null, null, true);
        RefreshTurnUi();
    }

    /// <summary>싱글 모드: 내가 백, AI가 흑. 내 시계만 흐르고 전적에 반영하지 않는다.</summary>
    public void StartSingle()
    {
        Mode = GameMode.Single;
        MyWhite = true;
        BeginBoard(timePerPlayer);
        ui.ShowGame();
        ui.SetPlayers("나", "AI (보통)", true, markMe: false);
        RefreshTurnUi();
    }

    /// <summary>결과 화면의 "다시 하기": 같은 모드로 새 판을 연다.</summary>
    public void Restart()
    {
        if (Single) StartSingle();
        else StartGame();
    }

    void BeginBoard(float seconds)
    {
        StopAllCoroutines();
        ClearEnding();
        Deselect();
        SetupPieces();
        remoteMoves.Clear();
        serverEnd = null;
        endingStarted = false;
        pendingSend = false;
        pendingPromotion = null;
        resumeDeadline = -1f;
        drawBlocked[0] = drawBlocked[1] = false;
        drawPending = drawDialogOpen = false;
        aiMoveAt = -1f;
        WhiteTurn = true;
        whiteTimeLeft = blackTimeLeft = seconds;
        SetCameraSide(!Online || MyWhite);
        State = GameState.Playing;
    }

    void SetCameraSide(bool whiteSide)
    {
        if (whiteSide) { endingFx.SetHome(cameraHomePos, cameraHomeRot); return; }
        // 보드 가운데(3.5, 3.5)를 축으로 반 바퀴 돌린 자리
        var center = new Vector3(3.5f, 0f, 3.5f);
        var flip = Quaternion.Euler(0f, 180f, 0f);
        endingFx.SetHome(center + flip * (cameraHomePos - center), flip * cameraHomeRot);
    }

    void RefreshTurnUi()
    {
        ui.UpdateTurn(WhiteTurn, Mode == GameMode.Local ? null : (bool?)MyTurn, Single);
        ui.UpdateClocks(whiteTimeLeft, blackTimeLeft, WhiteTurn, lowTimeWarning);
    }

    /// <summary>자기 차례에만 시간이 줄어든다. 애니메이션·프로모션 중에는 멈춘다
    /// (같은 화면 대전·싱글은 게임 방법을 보거나 무승부 요청의 답을 기다리는 동안에도 멈춤. 싱글의 AI 시계는 흐르지 않는다).</summary>
    void TickClock()
    {
        if (State != GameState.Playing || (!Online && (ui.IsHowToOpen || drawPending))) return;
        if (Single && !WhiteTurn) return;

        if (WhiteTurn) whiteTimeLeft = Mathf.Max(0f, whiteTimeLeft - Time.deltaTime);
        else blackTimeLeft = Mathf.Max(0f, blackTimeLeft - Time.deltaTime);
        ui.UpdateClocks(whiteTimeLeft, blackTimeLeft, WhiteTurn, lowTimeWarning);

        if ((WhiteTurn ? whiteTimeLeft : blackTimeLeft) > 0f) return;
        if (!Online)
            StartTimeoutEnding(WhiteTurn);
        else if (MyTurn)
        {
            // 내 시간이 다 됨 → 서버에 알리고 바로 연출. 상대 시간은 서버가 판정해 알려 준다.
            net.Send("timeout");
            StartTimeoutEnding(WhiteTurn);
        }
    }

    void StartTimeoutEnding(bool loserWhite)
    {
        if (endingStarted) return;
        endingStarted = true;
        StartCoroutine(TimeoutEnding(loserWhite));
    }

    // ================= 온라인 =================

    /// <summary>서버의 start(새 대전) / resume(끊겼다 돌아옴) 메시지로 대전을 연다.</summary>
    void StartOnline(NetMsg m)
    {
        Mode = GameMode.Online;
        MyWhite = m.IsWhite;
        WhiteName = m.white;
        BlackName = m.black;
        float seconds = m.clockMs > 0 ? m.clockMs / 1000f : timePerPlayer;
        BeginBoard(seconds);

        // 끊긴 동안의 수까지 연출 없이 그대로 다시 놓는다
        if (m.moves != null) foreach (var mv in m.moves) ApplyInstant(mv);
        WhiteTurn = m.turn != "black";
        if (m.clocks != null)
        {
            whiteTimeLeft = m.clocks.white / 1000f;
            blackTimeLeft = m.clocks.black / 1000f;
        }

        ui.ShowGame();
        ui.SetPlayers(WhiteName, BlackName, MyWhite);
        RefreshTurnUi();
        ui.HideBanner();
        if (m.oppAway) ui.ShowBanner("상대의 연결이 끊겼습니다. 돌아오기를 기다리는 중…", 30f);
        if (m.t == "start") sound.PlayWin();

        // 다시 연결: 답을 기다리던 무승부 요청을 이어 간다
        string myColor = MyWhite ? "white" : "black";
        drawBlocked[SideIndex(MyWhite)] = m.drawBlocked;
        if (m.drawOffer == myColor) drawPending = true;
        else if (!string.IsNullOrEmpty(m.drawOffer)) ShowDrawOfferDialog();
    }

    void OnNetMessage(NetMsg m)
    {
        switch (m.t)
        {
            case "start":
            case "resume":
                StartOnline(m);
                break;

            case "move":
                if (Online) remoteMoves.Enqueue(m);
                break;

            case "end":
                if (!Online) break;
                serverEnd = m;
                ui.HideBanner();
                ui.SetGameOverRecord(RecordText(m));
                break;

            case "opp_away":
                if (Online && !endingStarted)
                    ui.ShowBanner($"상대의 연결이 끊겼습니다. {m.seconds}초 안에 돌아오지 않으면 내가 이깁니다.", m.seconds);
                break;

            case "opp_back":
                if (Online) ui.ShowBanner("상대가 다시 연결했습니다.", 0f, 2f);
                break;

            case "disconnected":
                if (Online && !endingStarted)
                    ui.ShowBanner("서버 연결이 끊겼습니다. 다시 연결하는 중… (30초 안에 돌아오지 못하면 패배)", 30f);
                break;

            case "login_ok":
                // 대전 중에 다시 연결됨 → 서버가 곧 resume 을 보낸다. 안 오면 그 사이 대전이 끝난 것.
                if (Online && !endingStarted) resumeDeadline = Time.unscaledTime + 4f;
                break;

            case "draw_offer":
                if (Online && !endingStarted) ShowDrawOfferDialog();
                break;

            case "draw_cancel":
                if (Online && drawDialogOpen)
                {
                    drawDialogOpen = false;
                    ui.CloseConfirm();
                    ui.ShowBanner("상대가 무승부 요청을 거두고 수를 두었습니다.", 0f, 3f);
                }
                break;

            case "draw_declined":
                if (!Online || endingStarted) break;
                drawPending = false;
                drawBlocked[SideIndex(MyWhite)] = true;
                ui.ShowBanner("상대가 거절했습니다. 한 수를 둔 다음에 다시 요청할 수 있습니다.", 0f, 3f);
                break;

            case "draw_fail":
                if (!Online || endingStarted) break;
                drawPending = false;
                ui.ShowBanner(m.msg, 0f, 3f);
                break;

            case "kicked":
                if (Online && !endingStarted)
                {
                    ui.HideBanner();
                    endingStarted = true;
                    FinishGame(null, "다른 곳에서 같은 닉네임으로 로그인해 이 화면의 대전이 끊겼습니다.", "결과는 새로 로그인한 곳에서 이어집니다.");
                }
                break;
        }
    }

    /// <summary>상대 수를 차례대로 실행하고, 서버의 결과를 연출이 끝난 뒤에 반영한다.</summary>
    void UpdateOnline()
    {
        if (!Online) return;

        if (resumeDeadline > 0f && Time.unscaledTime > resumeDeadline)
        {
            resumeDeadline = -1f;
            if (!endingStarted && serverEnd == null)
            {
                ui.HideBanner();
                endingStarted = true;
                FinishGame(null, "연결이 끊긴 동안 대전이 끝났습니다.", "결과는 랭킹 화면에서 확인할 수 있습니다.");
            }
        }

        if (State != GameState.Playing) return;

        if (remoteMoves.Count > 0 && !MyTurn)
        {
            var m = remoteMoves.Dequeue();
            if (m.clocks != null)
            {
                whiteTimeLeft = m.clocks.white / 1000f;
                blackTimeLeft = m.clocks.black / 1000f;
            }
            var from = new Vector2Int(m.fx, m.fy);
            var p = MoveRules.InBounds(from) ? board[from.x, from.y] : null;
            if (p != null && p.isWhite == WhiteTurn && FindAction(p, new Vector2Int(m.tx, m.ty), out var a))
                StartCoroutine(Execute(p, a, m.promo));
            else
                Debug.LogWarning($"[Online] 상대 수를 놓을 수 없습니다: ({m.fx},{m.fy})→({m.tx},{m.ty})");
            return;
        }

        if (serverEnd != null && !endingStarted && remoteMoves.Count == 0)
            ApplyServerEnd(serverEnd);
    }

    void ApplyServerEnd(NetMsg m)
    {
        bool? winnerWhite = m.WinnerWhite;
        string loser = winnerWhite == null ? "" : (winnerWhite.Value ? BlackName : WhiteName);
        switch (m.reason)
        {
            case "timeout":
                StartTimeoutEnding(m.winner == "black");
                return;
            case "leave":
                endingStarted = true;
                FinishGame(winnerWhite, $"{loser}님이 대전에서 나갔습니다.");
                return;
            case "resign":
                endingStarted = true;
                FinishGame(winnerWhite, winnerWhite == MyWhite ? "상대가 항복했습니다." : "항복했습니다.");
                return;
            case "draw":
                endingStarted = true;
                FinishGame(null, "무승부 요청을 수락했습니다.");
                return;
            case "disconnect":
                endingStarted = true;
                FinishGame(winnerWhite, $"{loser}님의 연결이 끊긴 뒤 30초 안에 돌아오지 않았습니다.");
                return;
            case "king":
                endingStarted = true;
                FinishGame(winnerWhite, $"{PieceInfo.Side(!winnerWhite.GetValueOrDefault())} 킹의 체력이 0이 되었습니다.");
                return;
            default:
                endingStarted = true;
                FinishGame(winnerWhite, "둘 수 있는 수가 없습니다.");
                return;
        }
    }

    string RecordText(NetMsg m)
    {
        if (!m.saved || m.records == null) return "<color=#ff8080>전적 저장에 실패했습니다.</color>";
        var mine = MyWhite ? m.records.white : m.records.black;
        if (mine == null) return "";
        return $"내 전적: <b>{mine.RecordText}</b>  (승률 {mine.WinRateText})";
    }

    void SendMove(Vector2Int from, Vector2Int to, int promo)
    {
        // 답을 받기 전에 수를 두면 서버가 내 무승부 요청을 취소한다
        if (drawPending) { drawPending = false; ui.HideBanner(); }
        int clock = Mathf.RoundToInt((MyWhite ? whiteTimeLeft : blackTimeLeft) * 1000f);
        net.Send(new NetOut { t = "move", fx = from.x, fy = from.y, tx = to.x, ty = to.y, promo = promo, clockMs = clock });
    }

    void ReportResult(bool? whiteWins, string reason)
    {
        if (!Online) return;
        net.Send(new NetOut { t = "result", winner = whiteWins == null ? "" : (whiteWins.Value ? "white" : "black"), reason = reason });
    }

    /// <summary>온라인 대전에서 나가기 (끝나기 전이면 기권 = 패배).</summary>
    public void LeaveOnline()
    {
        if (Online && !endingStarted) net.Send("leave");
        if (Online) Mode = GameMode.Local;
        ui.HideBanner();
    }

    // ================= 항복 / 무승부 요청 =================

    /// <summary>항복할 수 있는지 (기물이 움직이는 중이거나 승부가 난 뒤에는 안 됨).</summary>
    public bool CanResign => (State == GameState.Playing || State == GameState.Promotion) && !endingStarted;

    /// <summary>무승부를 요청할 수 있는지: 자기 차례이고, 답을 기다리는 중이 아니고, 거절당한 뒤 한 수를 뒀을 때.</summary>
    public bool CanOfferDraw => State == GameState.Playing && !endingStarted && MyTurn && !drawPending
                                && !drawBlocked[SideIndex(WhiteTurn)];

    /// <summary>항복 (확인 창을 거친 뒤 호출). 싱글은 내가, 같은 화면 대전은 지금 차례인 쪽이, 온라인은 내가 진다.</summary>
    public void Resign()
    {
        if (!CanResign) return;
        bool loserWhite = Mode == GameMode.Local ? WhiteTurn : MyWhite;
        ui.HidePromotion();
        pendingPromotion = null;
        pendingSend = false;
        drawPending = false;
        if (Online) net.Send("resign");
        endingStarted = true;
        FinishGame(!loserWhite, Mode == GameMode.Local ? $"{PieceInfo.Side(loserWhite)}이 항복했습니다." : "항복했습니다.");
    }

    public void OfferDraw()
    {
        if (!CanOfferDraw) return;
        Deselect();
        bool side = WhiteTurn;
        drawPending = true;
        switch (Mode)
        {
            case GameMode.Local:
                ui.Confirm($"<b>{PieceInfo.Side(!side)}</b>, 무승부에 동의합니까?\n<size=24>({PieceInfo.Side(side)}이 무승부를 요청했습니다)</size>",
                    "수락", () =>
                    {
                        drawPending = false;
                        if (!CanResign) return;
                        endingStarted = true;
                        FinishGame(null, "무승부 요청을 수락했습니다.");
                    },
                    "거절", () => DrawDeclined(side, $"{PieceInfo.Side(!side)}이 거절했습니다. 한 수를 둔 다음에 다시 요청할 수 있습니다."));
                break;

            case GameMode.Single:
                ui.ShowBanner("AI가 무승부 요청을 생각하는 중…");
                StartCoroutine(AiDrawReply());
                break;

            case GameMode.Online:
                net.Send("draw_offer");
                ui.ShowBanner("무승부를 요청했습니다. 상대의 답을 기다리는 중…");
                break;
        }
    }

    void DrawDeclined(bool side, string message)
    {
        drawPending = false;
        drawBlocked[SideIndex(side)] = true;
        ui.ShowBanner(message, 0f, 3f);
    }

    /// <summary>싱글: AI는 자기 형세가 불리할 때만(남은 기물·체력) 무승부를 받아들인다.</summary>
    IEnumerator AiDrawReply()
    {
        yield return new WaitForSeconds(1f);
        if (!drawPending || endingStarted) yield break;
        float ai = ChessAI.Evaluate(board, false, queenPrefab);
        if (ai <= -aiDrawAcceptBehind)
        {
            drawPending = false;
            endingStarted = true;
            FinishGame(null, "AI가 무승부 요청을 수락했습니다.");
        }
        else DrawDeclined(true, "AI가 거절했습니다. 한 수를 둔 다음에 다시 요청할 수 있습니다.");
    }

    /// <summary>온라인: 상대의 무승부 요청에 답하는 창.</summary>
    void ShowDrawOfferDialog()
    {
        drawDialogOpen = true;
        ui.Confirm("상대가 <b>무승부</b>를 요청했습니다.\n<size=24>수락하면 무승부로 끝나고 두 사람 모두 1무가 기록됩니다.</size>",
            "수락", () => { drawDialogOpen = false; net.Send(new NetOut { t = "draw_reply", accept = true }); },
            "거절", () => { drawDialogOpen = false; net.Send(new NetOut { t = "draw_reply", accept = false }); });
    }

    /// <summary>싱글: AI 차례면 잠시 생각한 뒤 수를 둔다.</summary>
    void UpdateSingle()
    {
        if (!Single || State != GameState.Playing || WhiteTurn || endingStarted) { aiMoveAt = -1f; return; }
        if (ui.IsHowToOpen) return;
        if (aiMoveAt < 0f) { aiMoveAt = Time.time + Random.Range(aiThinkSeconds.x, aiThinkSeconds.y); return; }
        if (Time.time < aiMoveAt) return;
        aiMoveAt = -1f;

        if (ChessAI.ChooseMove(board, false, queenPrefab, out var m))
        {
            var p = board[m.from.x, m.from.y];
            if (p != null && FindAction(p, m.to, out var a))
            {
                StartCoroutine(Execute(p, a, (int)PieceType.Queen)); // AI 프로모션은 항상 퀸
                return;
            }
        }
        Debug.LogWarning("[AI] 둘 수 있는 수를 찾지 못했습니다.");
    }

    /// <summary>재접속 때 이미 둔 수를 연출 없이 바로 반영한다.</summary>
    void ApplyInstant(NetMove mv)
    {
        var from = new Vector2Int(mv.fx, mv.fy);
        var to = new Vector2Int(mv.tx, mv.ty);
        var p = MoveRules.InBounds(from) ? board[from.x, from.y] : null;
        if (p == null || !FindAction(p, to, out var a))
        {
            Debug.LogWarning($"[Online] 기록된 수를 놓을 수 없습니다: ({mv.fx},{mv.fy})→({mv.tx},{mv.ty})");
            WhiteTurn = !WhiteTurn;
            return;
        }
        switch (a.kind)
        {
            case ActionKind.Move:
                MoveOnBoard(p, to);
                p.transform.position = SquareToWorld(to);
                break;
            case ActionKind.KillAndMove:
                a.target.isDead = true;
                pieces.Remove(a.target);
                board[to.x, to.y] = null;
                Destroy(a.target.gameObject);
                MoveOnBoard(p, to);
                p.transform.position = SquareToWorld(to);
                break;
            case ActionKind.RangedAttack:
                a.target.TakeDamage(p.attack);
                break;
        }
        if (ReachedLastRank(p)) ReplacePiece(p, mv.promo >= 0 ? (PieceType)mv.promo : PieceType.Queen);
        WhiteTurn = !WhiteTurn;
    }

    bool FindAction(ChessPiece p, Vector2Int to, out ChessAction action)
    {
        foreach (var a in MoveRules.GetActions(p, board))
            if (a.to == to) { action = a; return true; }
        action = default;
        return false;
    }

    static bool ReachedLastRank(ChessPiece p) => p.type == PieceType.Pawn && p.square.y == (p.isWhite ? 7 : 0);

    static bool WillPromote(ChessPiece p, ChessAction a) =>
        p.type == PieceType.Pawn && a.kind != ActionKind.RangedAttack && a.to.y == (p.isWhite ? 7 : 0);

    // ================= 승부 연출 =================

    void ClearEnding()
    {
        endingFx.ResetAll();
        ui.SetCinematic(false);
    }

    /// <summary>시간 초과: 모래시계가 나타났다 사라지며 진 쪽 기물이 파티클과 함께 사라진다.</summary>
    IEnumerator TimeoutEnding(bool loserWhite)
    {
        State = GameState.Animating;
        Deselect();
        ui.SetCinematic(true);
        sound.PlayClick();
        yield return ui.HourglassIn();
        StartCoroutine(ui.HourglassOut());
        yield return VanishSide(loserWhite);
        ui.SetCinematic(false);
        FinishGame(!loserWhite, $"{PieceInfo.Side(loserWhite)}의 시간이 다 되었습니다.");
    }

    /// <summary>킹 처치: 클로즈업 → 눈빛 → 킹 반갈 → 이동 → 진 쪽 기물이 사라진다.</summary>
    IEnumerator KingKillEnding(ChessPiece attacker, ChessPiece king, Vector2Int to)
    {
        ui.SetCinematic(true, hideHud: true);
        Quaternion facing = attacker.transform.rotation;

        yield return endingFx.KingSlice(attacker, king, sound);

        MoveOnBoard(attacker, to);
        sound.PlayMove();
        StartCoroutine(endingFx.ReturnCamera());
        StartCoroutine(endingFx.TurnTo(attacker.transform, facing, endingFx.cameraReturnDuration));
        yield return attacker.MoveTo(SquareToWorld(to), Mathf.Max(moveDuration, endingFx.cameraReturnDuration));
        yield return new WaitForSeconds(0.15f);

        yield return VanishSide(!attacker.isWhite);
        ui.SetCinematic(false);
        FinishGame(attacker.isWhite, $"{PieceInfo.Side(!attacker.isWhite)} 킹의 체력이 0이 되었습니다.");
    }

    /// <summary>한쪽 기물을 모두 파티클과 함께 사라지게 한다 (자기 진영 뒷줄 가운데에서 가까운 순서로).</summary>
    IEnumerator VanishSide(bool white)
    {
        var list = new List<ChessPiece>();
        foreach (var p in pieces)
            if (p != null && !p.isDead && p.isWhite == white) list.Add(p);
        var center = new Vector3(3.5f, 0f, white ? 0f : 7f);
        list.Sort((a, b) => Vector3.Distance(a.transform.position, center).CompareTo(Vector3.Distance(b.transform.position, center)));

        if (list.Count > 0) sound.PlayHit();
        foreach (var p in list)
        {
            pieces.Remove(p);
            if (board[p.square.x, p.square.y] == p) board[p.square.x, p.square.y] = null;
            StartCoroutine(endingFx.Vanish(p));
            yield return new WaitForSeconds(endingFx.vanishStagger);
        }
        yield return new WaitForSeconds(endingFx.vanishDuration + 0.8f);
    }

    public void ReturnToMenu()
    {
        LeaveOnline();
        StopAllCoroutines();
        ClearEnding();
        SetCameraSide(true);
        Deselect();
        SetupPieces();
        pendingPromotion = null;
        State = GameState.Menu;
        ui.ShowMenu();
    }

    /// <summary>온라인 대전이 끝난 뒤 로비로 돌아간다.</summary>
    public void ReturnToLobby()
    {
        ReturnToMenu();
        ui.ShowOnline();
    }

    void EndTurn()
    {
        drawBlocked[SideIndex(WhiteTurn)] = false; // 한 수를 뒀으니 다시 무승부를 요청할 수 있다
        WhiteTurn = !WhiteTurn;
        State = GameState.Playing;
        RefreshTurnUi();

        if (!HasAnyAction(WhiteTurn))
        {
            endingStarted = true;
            ReportResult(null, "nomoves");
            FinishGame(null, $"{PieceInfo.Side(WhiteTurn)}이 둘 수 있는 수가 없습니다.");
        }
    }

    void FinishGame(bool? whiteWins, string reason, string recordOverride = null)
    {
        State = GameState.GameOver;
        endingStarted = true;
        Deselect();
        sound.PlayWin();
        string title = whiteWins == null ? "무승부" : $"{PieceInfo.Side(whiteWins.Value)} 승리!";
        string record = null;
        drawPending = drawDialogOpen = false;
        // 온라인·싱글은 내 입장에서 보여 준다
        if (Mode != GameMode.Local && whiteWins != null) title = whiteWins.Value == MyWhite ? "승리!" : "패배";
        if (Online) record = recordOverride ?? (serverEnd != null ? RecordText(serverEnd) : "전적 저장 중…");
        ui.ShowGameOver(title, reason, Mode, record);
    }

    bool HasAnyAction(bool white)
    {
        foreach (var p in pieces)
            if (p != null && !p.isDead && p.isWhite == white && MoveRules.GetActions(p, board).Count > 0)
                return true;
        return false;
    }

    // ================= 보드 / 기물 생성 =================

    void BuildBoard()
    {
        tileBlock = new MaterialPropertyBlock();
        tiles = new Renderer[MoveRules.Size, MoveRules.Size];
        var root = new GameObject("Board").transform;

        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "Frame";
        Destroy(frame.GetComponent<Collider>());
        frame.transform.SetParent(root);
        frame.transform.position = new Vector3(3.5f, -0.35f, 3.5f);
        frame.transform.localScale = new Vector3(8.8f, 0.5f, 8.8f);
        if (frameMaterial) frame.GetComponent<Renderer>().sharedMaterial = frameMaterial;

        for (int x = 0; x < MoveRules.Size; x++)
        for (int y = 0; y < MoveRules.Size; y++)
        {
            var t = GameObject.CreatePrimitive(PrimitiveType.Cube);
            t.name = $"Tile {(char)('a' + x)}{y + 1}";
            t.transform.SetParent(root);
            t.transform.position = new Vector3(x, -0.1f, y);
            t.transform.localScale = new Vector3(1f, 0.2f, 1f);
            var r = t.GetComponent<Renderer>();
            if (tileMaterial) r.sharedMaterial = tileMaterial;
            tiles[x, y] = r;
        }

        piecesRoot = new GameObject("Pieces").transform;
        RefreshHighlights();
    }

    void SetupPieces()
    {
        foreach (var p in pieces) if (p != null) Destroy(p.gameObject);
        pieces.Clear();
        System.Array.Clear(board, 0, board.Length);

        for (int x = 0; x < 8; x++)
        {
            Spawn(BackRank[x], true, new Vector2Int(x, 0));
            Spawn(PieceType.Pawn, true, new Vector2Int(x, 1));
            Spawn(PieceType.Pawn, false, new Vector2Int(x, 6));
            Spawn(BackRank[x], false, new Vector2Int(x, 7));
        }
    }

    ChessPiece Prefab(PieceType t)
    {
        switch (t)
        {
            case PieceType.Pawn: return pawnPrefab;
            case PieceType.Knight: return knightPrefab;
            case PieceType.Bishop: return bishopPrefab;
            case PieceType.Rook: return rookPrefab;
            case PieceType.Queen: return queenPrefab;
            default: return kingPrefab;
        }
    }

    ChessPiece Spawn(PieceType t, bool white, Vector2Int sq)
    {
        var p = Instantiate(Prefab(t), piecesRoot);
        p.Init(white, white ? whitePieceMaterial : blackPieceMaterial, sq, SquareToWorld(sq));
        board[sq.x, sq.y] = p;
        pieces.Add(p);
        ui.CreateHealthLabel(p, mainCamera);
        return p;
    }

    // ================= 입력 =================

    void Update()
    {
        TickClock();
        UpdateOnline();
        UpdateSingle();
        ui.SetGameActions(CanResign, CanOfferDraw);

        if (State != GameState.Playing)
        {
            if (hoverSquare.x >= 0) { hoverSquare = new Vector2Int(-1, -1); RefreshHighlights(); }
            ui.HideTooltip();
            return;
        }

        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        var sq = overUI ? new Vector2Int(-1, -1) : MouseSquare();
        if (sq != hoverSquare) { hoverSquare = sq; RefreshHighlights(); }

        UpdateTooltip();

        if (!overUI && Input.GetMouseButtonDown(0)) HandleClick(sq);
        if (Input.GetMouseButtonDown(1)) Deselect();
    }

    Vector2Int MouseSquare()
    {
        var ray = mainCamera.ScreenPointToRay(Input.mousePosition);
        if (Physics.Raycast(ray, out var hit, 200f))
        {
            var piece = hit.collider.GetComponentInParent<ChessPiece>();
            if (piece != null && !piece.isDead) return piece.square;
            var s = new Vector2Int(Mathf.RoundToInt(hit.point.x), Mathf.RoundToInt(hit.point.z));
            if (MoveRules.InBounds(s)) return s;
        }
        return new Vector2Int(-1, -1);
    }

    void HandleClick(Vector2Int sq)
    {
        if (!MoveRules.InBounds(sq)) { Deselect(); return; }

        if (selected != null)
        {
            foreach (var a in selectedActions)
                if (a.to == sq) { StartCoroutine(Execute(selected, a)); return; }
        }

        var p = board[sq.x, sq.y];
        if (!MyTurn || (drawPending && !Online)) { Deselect(); return; }   // 상대(온라인·AI) 차례이거나 무승부 답을 기다리는 중
        if (p != null && p.isWhite == WhiteTurn && p != selected) Select(p);
        else Deselect();
    }

    void Select(ChessPiece p)
    {
        selected = p;
        selectedActions = MoveRules.GetActions(p, board);
        sound.PlaySelect();
        ui.ShowSelected(p);
        RefreshHighlights();
    }

    void Deselect()
    {
        selected = null;
        selectedActions.Clear();
        ui?.ShowSelected(null);
        if (tiles != null) RefreshHighlights();
    }

    bool TryGetAction(Vector2Int sq, out ChessAction action)
    {
        foreach (var a in selectedActions)
            if (a.to == sq) { action = a; return true; }
        action = default;
        return false;
    }

    // ================= 미리보기 / 하이라이트 =================

    void UpdateTooltip()
    {
        if (selected != null && TryGetAction(hoverSquare, out var a) && a.IsAttack)
            ui.ShowTooltip(BuildPreview(selected, a), Input.mousePosition);
        else
            ui.HideTooltip();
    }

    string BuildPreview(ChessPiece attacker, ChessAction a)
    {
        var t = a.target;
        string who = $"{PieceInfo.Name(attacker.type)}(공격 {attacker.attack}) → {PieceInfo.Name(t.type)}(체력 {t.health})";
        if (a.kind == ActionKind.KillAndMove)
        {
            string s = $"<b><color=#ff6b6b>처치 후 이동</color></b>\n{who}\n예상 데미지 {attacker.attack} · 체력 {t.health} → 0\n상대를 처치하고 그 칸으로 이동합니다.";
            if (t.type == PieceType.King) s += "\n<b><color=#ffd166>킹 처치 → 승리!</color></b>";
            return s;
        }
        int after = Mathf.Max(0, t.health - attacker.attack);
        return $"<b><color=#ffa94d>원거리 공격 (이동 없음)</color></b>\n{who}\n예상 데미지 {attacker.attack} · 체력 {t.health} → {after}\n공격한 기물은 제자리에 남습니다.";
    }

    void RefreshHighlights()
    {
        for (int x = 0; x < MoveRules.Size; x++)
        for (int y = 0; y < MoveRules.Size; y++)
        {
            var sq = new Vector2Int(x, y);
            Color c = (x + y) % 2 == 0 ? darkTileColor : lightTileColor;

            if (selected != null)
            {
                if (sq == selected.square) c = Color.Lerp(c, selectedColor, 0.7f);
                else if (TryGetAction(sq, out var a))
                {
                    Color h = a.kind == ActionKind.Move ? moveColor
                            : a.kind == ActionKind.KillAndMove ? killColor : rangedColor;
                    c = Color.Lerp(c, h, 0.65f);
                }
            }
            if (sq == hoverSquare && State == GameState.Playing) c = Color.Lerp(c, hoverColor, 0.3f);

            tileBlock.SetColor("_Color", c);
            tileBlock.SetColor("_BaseColor", c);
            tiles[x, y].SetPropertyBlock(tileBlock);
        }
    }

    // ================= 행동 실행 =================

    /// <param name="remotePromo">-2: 내가 둔 수. 그 밖: 상대(온라인)가 둔 수와 프로모션 기물 (-1이면 없음).</param>
    IEnumerator Execute(ChessPiece piece, ChessAction a, int remotePromo = -2)
    {
        bool remote = remotePromo != -2;
        State = GameState.Animating;
        Deselect();
        ui.HideTooltip();

        if (Online && !remote)
        {
            // 프로모션이 있으면 기물을 고른 뒤에 한 번에 보낸다
            if (WillPromote(piece, a)) { pendingSend = true; pendingFrom = piece.square; pendingTo = a.to; }
            else SendMove(piece.square, a.to, -1);
        }

        switch (a.kind)
        {
            case ActionKind.Move:
                MoveOnBoard(piece, a.to);
                sound.PlayMove();
                yield return piece.MoveTo(SquareToWorld(a.to), moveDuration);
                break;

            case ActionKind.KillAndMove:
            {
                var target = a.target;
                target.TakeDamage(piece.attack);
                pieces.Remove(target);
                board[target.square.x, target.square.y] = null;
                if (target.type == PieceType.King)
                {
                    endingStarted = true;
                    ReportResult(piece.isWhite, "king");
                    yield return KingKillEnding(piece, target, a.to);
                    yield break;
                }
                sound.PlayKill();
                StartCoroutine(target.Die(attackDuration));
                MoveOnBoard(piece, a.to);
                yield return piece.MoveTo(SquareToWorld(a.to), moveDuration);
                break;
            }

            case ActionKind.RangedAttack:
            {
                var target = a.target;
                target.TakeDamage(piece.attack);
                sound.PlayHit();
                StartCoroutine(target.HitFlash(attackDuration));
                yield return piece.Lunge(target.transform.position, attackDuration);
                break;
            }
        }

        if (ReachedLastRank(piece))
        {
            pendingPromotion = piece;
            State = GameState.Promotion;
            if (remote)
            {
                Promote(remotePromo >= 0 ? (PieceType)remotePromo : PieceType.Queen);
                yield break;
            }
            ui.ShowPromotion(piece.isWhite, new[] { queenPrefab, rookPrefab, bishopPrefab, knightPrefab });
            yield break;
        }

        EndTurn();
    }

    void MoveOnBoard(ChessPiece p, Vector2Int to)
    {
        board[p.square.x, p.square.y] = null;
        board[to.x, to.y] = p;
        p.square = to;
    }

    /// <summary>프로모션 버튼에서 호출. 새 기물은 체력이 가득 찬 상태로 시작한다.</summary>
    public void Promote(PieceType type)
    {
        if (State != GameState.Promotion || pendingPromotion == null) return;
        var old = pendingPromotion;
        pendingPromotion = null;

        if (pendingSend)
        {
            pendingSend = false;
            SendMove(pendingFrom, pendingTo, (int)type);
        }

        ReplacePiece(old, type);
        sound.PlayKill();
        ui.HidePromotion();
        EndTurn();
    }

    ChessPiece ReplacePiece(ChessPiece old, PieceType type)
    {
        pieces.Remove(old);
        board[old.square.x, old.square.y] = null;
        Destroy(old.gameObject);
        return Spawn(type, old.isWhite, old.square);
    }
}
