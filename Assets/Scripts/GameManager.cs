using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public enum GameState { Menu, Playing, Animating, Promotion, GameOver }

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

    // ---------- 온라인 대전 ----------
    /// <summary>온라인 대전 중인지 (같은 화면 대전이면 false).</summary>
    public bool Online { get; private set; }
    /// <summary>온라인에서 내가 백인지.</summary>
    public bool MyWhite { get; private set; }
    public string WhiteName { get; private set; }
    public string BlackName { get; private set; }
    bool MyTurn => !Online || WhiteTurn == MyWhite;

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
        Online = false;
        BeginBoard(timePerPlayer);
        ui.ShowGame();
        ui.SetPlayers(null, null, true);
        RefreshTurnUi();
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
        ui.UpdateTurn(WhiteTurn, Online ? (bool?)MyTurn : null);
        ui.UpdateClocks(whiteTimeLeft, blackTimeLeft, WhiteTurn, lowTimeWarning);
    }

    /// <summary>자기 차례에만 시간이 줄어든다. 애니메이션·프로모션 중에는 멈춘다 (같은 화면 대전은 게임 방법을 보는 동안에도 멈춤).</summary>
    void TickClock()
    {
        if (State != GameState.Playing || (!Online && ui.IsHowToOpen)) return;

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
        Online = true;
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
        Online = false;
        ui.HideBanner();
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
        if (Online)
        {
            // 온라인은 내 입장에서 보여 준다
            if (whiteWins != null) title = whiteWins.Value == MyWhite ? "승리!" : "패배";
            record = recordOverride ?? (serverEnd != null ? RecordText(serverEnd) : "전적 저장 중…");
        }
        ui.ShowGameOver(title, reason, Online, record);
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
        if (!MyTurn) { Deselect(); return; }   // 온라인: 상대 차례에는 고를 수 없다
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
