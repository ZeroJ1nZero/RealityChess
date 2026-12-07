using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 온라인 대전 화면: 로그인(닉네임 + PIN), 로비(방 만들기 / 코드로 입장), 대기, 랭킹, 연결 안내 배너, 확인 창.
/// </summary>
public partial class UIManager
{
    NetClient net;
    Text menuStatus;

    GameObject onlinePanel, loginView, lobbyView, waitingView;
    Text onlineStatus, lobbyWho, roomCodeText, nameDisplay;
    InputField nameField, pinField, codeField;
    string enteredName = "";

    GameObject rankingPanel;
    RectTransform rankingRows;
    Text rankingInfo, rankingMe;

    GameObject confirmPanel;
    Text confirmText, confirmYesLabel, confirmNoLabel;
    Action confirmYes, confirmNo;

    GameObject banner;
    Text bannerText;
    string bannerBase;
    float bannerEndsAt = -1f, bannerHideAt = -1f;

    const string WakeHint = "서버에 연결하는 중… 무료 서버가 잠들어 있으면 깨어나는 데 1분쯤 걸릴 수 있어요.";

    // ================= 생성 =================

    void BuildOnline()
    {
        onlinePanel = Dim("Online", 0.7f);
        var box = Place(Img(NewRect("Box", onlinePanel.transform), PanelColor).rectTransform,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 760));

        var title = Label(box, "온라인 대전", 52, TextAnchor.MiddleCenter, Color.white);
        Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(700, 76));
        title.fontStyle = FontStyle.Bold;

        onlineStatus = Label(box, "", 24, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.5f));
        Place(onlineStatus.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(780, 70));

        // --- 로그인 ---
        loginView = View(box);
        var lc = loginView.transform;
        Label(lc, "닉네임 (2~12자)", 28, TextAnchor.MiddleLeft, Color.white, 40);
        if (NetClient.UseBrowserPrompt)
        {
            // WebGL 입력칸은 한글 조합이 안 되므로, 누르면 브라우저 입력 상자를 띄운다
            var b = MakeButton(lc, "", new Color(0.04f, 0.05f, 0.08f), () =>
                net.PromptText("name", "닉네임 (2~12자)", enteredName, 12), 70, 32);
            nameDisplay = b.GetComponentInChildren<Text>();
            nameDisplay.alignment = TextAnchor.MiddleLeft;
            nameDisplay.rectTransform.offsetMin = new Vector2(20, 0);
        }
        else nameField = MakeInput(lc, "닉네임", InputField.ContentType.Standard, 12);
        Label(lc, "PIN (숫자 4자리)", 28, TextAnchor.MiddleLeft, Color.white, 40);
        pinField = MakeInput(lc, "••••", InputField.ContentType.Pin, 4);
        pinField.onEndEdit.AddListener(_ => { if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) DoLogin(); });
        Label(lc, "처음 쓰는 닉네임이면 새로 만들어집니다.\n다른 PC에서도 같은 닉네임·PIN으로 이어서 할 수 있어요.",
            22, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f), 64);
        var lr = Row(lc, 80);
        MakeButton(lr, "뒤로", Secondary, () => onlinePanel.SetActive(false), 80);
        MakeButton(lr, "로그인", Primary, DoLogin, 80);

        // --- 로비 ---
        lobbyView = View(box);
        var bc = lobbyView.transform;
        lobbyWho = Label(bc, "", 30, TextAnchor.MiddleCenter, Color.white, 60);
        Spacer(bc, 6);
        MakeButton(bc, "방 만들기", Primary, () => { SetStatus("방을 만드는 중…"); net.Send("create"); }, 84);
        Spacer(bc, 10);
        Label(bc, "친구의 방 코드로 들어가기", 26, TextAnchor.MiddleLeft, Color.white, 40);
        var jr = Row(bc, 84);
        codeField = MakeInput(jr, "방 코드 4자리", InputField.ContentType.IntegerNumber, 4);
        codeField.onEndEdit.AddListener(_ => { if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) DoJoin(); });
        MakeButton(jr, "입장", Primary, DoJoin, 84);
        Spacer(bc, 10);
        var br = Row(bc, 70);
        MakeButton(br, "로그아웃", Secondary, () => { net.Logout(); ShowLoginView(""); }, 70, 30);
        MakeButton(br, "뒤로", Secondary, () => onlinePanel.SetActive(false), 70, 30);

        // --- 대기 ---
        waitingView = View(box);
        var wc = waitingView.transform;
        Label(wc, "방 코드", 30, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f), 44);
        roomCodeText = Label(wc, "----", 120, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f), 150);
        roomCodeText.fontStyle = FontStyle.Bold;
        Label(wc, "친구에게 이 코드를 알려 주세요.\n상대가 들어오면 바로 시작합니다. (백·흑은 무작위)",
            26, TextAnchor.MiddleCenter, Color.white, 90);
        Spacer(wc, 10);
        MakeButton(wc, "취소", Secondary, () => { net.Send("cancel"); ShowLobbyView(); }, 76);

        onlinePanel.SetActive(false);
    }

    void BuildRanking()
    {
        rankingPanel = Dim("Ranking", 0.7f);
        var box = Place(Img(NewRect("Box", rankingPanel.transform), PanelColor).rectTransform,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160, 940));

        var title = Label(box, "랭킹", 52, TextAnchor.MiddleCenter, Color.white);
        Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(600, 72));
        title.fontStyle = FontStyle.Bold;
        var rule = Label(box, "온라인 대전 전적 · 승수가 많은 순, 승수가 같으면 패가 적은 순", 22, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.55f));
        Place(rule.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -92), new Vector2(1000, 34));

        var header = Place(NewRect("Header", box), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -136), new Vector2(1040, 46));
        RankRow(header, "순위", "닉네임", "승", "패", "무", "승률", new Color(1, 1, 1, 0.6f), false);

        var view = NewRect("Viewport", box);
        view.anchorMin = new Vector2(0.5f, 0); view.anchorMax = new Vector2(0.5f, 1);
        view.sizeDelta = new Vector2(1040, 0);
        view.offsetMin = new Vector2(-520, 250); view.offsetMax = new Vector2(520, -186);
        view.gameObject.AddComponent<RectMask2D>();
        Img(view, new Color(1, 1, 1, 0.03f));
        rankingRows = NewRect("Rows", view);
        rankingRows.anchorMin = new Vector2(0, 1); rankingRows.anchorMax = new Vector2(1, 1);
        rankingRows.pivot = new Vector2(0.5f, 1); rankingRows.offsetMin = rankingRows.offsetMax = Vector2.zero;
        var v = rankingRows.gameObject.AddComponent<VerticalLayoutGroup>();
        v.childControlHeight = true; v.childControlWidth = true; v.childForceExpandHeight = false;
        rankingRows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = rankingRows; scroll.viewport = view; scroll.horizontal = false;
        scroll.scrollSensitivity = 40; scroll.movementType = ScrollRect.MovementType.Clamped;

        rankingInfo = Label(view, "", 26, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f));
        Stretch(rankingInfo.rectTransform, 20, 20);

        var meBg = Place(Img(NewRect("Me", box), new Color(0.16f, 0.22f, 0.34f, 0.95f)).rectTransform,
            new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 130), new Vector2(1040, 96));
        rankingMe = Label(meBg, "", 28, TextAnchor.MiddleCenter, Color.white);
        Stretch(rankingMe.rectTransform, 16, 6);

        var btns = Place(NewRect("Buttons", box), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(560, 76));
        var h = btns.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 20; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true;
        MakeButton(btns, "새로고침", Secondary, RequestRanking, 76, 30);
        MakeButton(btns, "닫기", Primary, () => rankingPanel.SetActive(false), 76, 30);
        rankingPanel.SetActive(false);
    }

    void RankRow(Transform parent, string rank, string name, string w, string l, string d, string rate, Color color, bool highlight)
    {
        var row = NewRect("Row", parent);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 46;
        if (parent is RectTransform prt && prt.GetComponent<LayoutGroup>() == null) Stretch(row);
        if (highlight) Img(row, new Color(1f, 0.82f, 0.4f, 0.16f));
        float[] widths = { 120, 400, 120, 120, 120, 160 };
        string[] texts = { rank, name, w, l, d, rate };
        float x = 0;
        for (int i = 0; i < texts.Length; i++)
        {
            var t = Label(row, texts[i], 28, i == 1 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, color);
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 0.5f);
            rt.offsetMin = new Vector2(x + (i == 1 ? 16 : 0), 0); rt.offsetMax = new Vector2(x + widths[i], 0);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            x += widths[i];
        }
    }

    void BuildBanner()
    {
        var bg = Img(NewRect("Banner", hudPanel.transform), new Color(0.55f, 0.18f, 0.12f, 0.95f));
        bg.raycastTarget = false;
        Place(bg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -146), new Vector2(1180, 60));
        bannerText = Label(bg.rectTransform, "", 26, TextAnchor.MiddleCenter, Color.white);
        Stretch(bannerText.rectTransform, 16, 4);
        banner = bg.gameObject;
        banner.SetActive(false);
    }

    void BuildConfirm()
    {
        confirmPanel = Dim("Confirm", 0.6f);
        var col = Column(confirmPanel.transform, new Vector2(680, 360), 20);
        col.GetComponent<Image>().color = PanelColor;
        col.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(40, 40, 36, 36);
        confirmText = Label(col, "", 32, TextAnchor.MiddleCenter, Color.white, 120);
        var r = Row(col, 80);
        confirmNoLabel = MakeButton(r, "취소", Secondary, () =>
        {
            confirmPanel.SetActive(false);
            var no = confirmNo; confirmNo = null;
            no?.Invoke();
        }, 80).GetComponentInChildren<Text>();
        confirmYesLabel = MakeButton(r, "확인", new Color(0.75f, 0.25f, 0.2f), () =>
        {
            confirmPanel.SetActive(false);
            var yes = confirmYes; confirmYes = null;
            yes?.Invoke();
        }, 80).GetComponentInChildren<Text>();
        confirmPanel.SetActive(false);
    }

    GameObject View(RectTransform box)
    {
        var rt = Place(NewRect("View", box), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(640, 520));
        var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 12;
        v.childAlignment = TextAnchor.MiddleCenter;
        v.childControlHeight = true; v.childControlWidth = true;
        v.childForceExpandHeight = false; v.childForceExpandWidth = true;
        return rt.gameObject;
    }

    RectTransform Row(Transform parent, float height)
    {
        var rt = NewRect("Row", parent);
        rt.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 16; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true;
        return rt;
    }

    InputField MakeInput(Transform parent, string placeholder, InputField.ContentType type, int limit)
    {
        var go = DefaultControls.CreateInputField(new DefaultControls.Resources());
        go.name = "Input " + placeholder;
        go.transform.SetParent(parent, false);
        go.AddComponent<LayoutElement>().preferredHeight = 70;
        go.GetComponent<Image>().color = new Color(0.04f, 0.05f, 0.08f);
        var f = go.GetComponent<InputField>();
        foreach (var t in go.GetComponentsInChildren<Text>(true))
        {
            t.font = font;
            t.fontSize = 32;
            t.alignment = TextAnchor.MiddleLeft;
            t.color = t == f.placeholder ? new Color(1, 1, 1, 0.3f) : Color.white;
            if (t == f.placeholder) t.text = placeholder;
            t.rectTransform.offsetMin = new Vector2(20, 4);
            t.rectTransform.offsetMax = new Vector2(-20, -4);
        }
        f.contentType = type;
        f.characterLimit = limit;
        f.caretWidth = 3;
        return f;
    }

    // ================= 서버 메시지 =================

    void HookNet()
    {
        net.OnMessage += OnNetMessage;
        net.OnStateChanged += () =>
        {
            RefreshMenuStatus();
            if (net.State == NetClient.ConnState.Connecting && onlinePanel.activeSelf && !net.LoggedIn) SetStatus(WakeHint);
        };
        net.OnPrompt += (id, ok, value) =>
        {
            if (id != "name" || !ok) return;
            enteredName = value.Trim();
            nameDisplay.text = string.IsNullOrEmpty(enteredName) ? "<color=#ffffff55>눌러서 닉네임 입력</color>" : enteredName;
        };
        nameDisplay?.SetText(net.SavedName, "<color=#ffffff55>눌러서 닉네임 입력</color>");
    }

    void OnNetMessage(NetMsg m)
    {
        switch (m.t)
        {
            case "login_ok":
                RefreshMenuStatus();
                if (onlinePanel.activeSelf && !waitingView.activeSelf) ShowLobbyView();
                if (onlinePanel.activeSelf) SetStatus(m.created ? $"새 닉네임 '{m.user.name}'을(를) 만들었습니다." : "");
                if (rankingPanel.activeSelf) RequestRanking();
                break;
            case "login_fail":
                RefreshMenuStatus();
                if (onlinePanel.activeSelf) { ShowLoginView(m.msg); }
                break;
            case "room":
                ShowWaitingView(m.code);
                break;
            case "join_fail":
            case "error":
                SetStatus(m.msg);
                break;
            case "kicked":
                RefreshMenuStatus();
                ShowLoginView(m.msg);
                if (menuPanel.activeSelf) menuStatus.text = m.msg;
                break;
            case "ranking":
                FillRanking(m);
                break;
            case "end":
                RefreshMenuStatus();
                break;
            case "disconnected":
                if (onlinePanel.activeSelf && waitingView.activeSelf) { ShowLobbyView(); SetStatus("연결이 끊겨 방이 닫혔습니다. 다시 만들어 주세요."); }
                else if (onlinePanel.activeSelf) SetStatus(WakeHint);
                break;
        }
    }

    // ================= 화면 전환 =================

    public void ShowOnline()
    {
        onlinePanel.SetActive(true);
        onlinePanel.transform.SetAsLastSibling();
        SetStatus("");
        if (net.LoggedIn) ShowLobbyView();
        else
        {
            ShowLoginView("");
            if (net.State == NetClient.ConnState.Connecting) SetStatus(WakeHint);
            else net.EnsureConnected(); // 미리 깨워 둔다
        }
    }

    void ShowLoginView(string status)
    {
        loginView.SetActive(true);
        lobbyView.SetActive(false);
        waitingView.SetActive(false);
        if (nameField != null && string.IsNullOrEmpty(nameField.text)) nameField.text = net.SavedName;
        if (nameDisplay != null && string.IsNullOrEmpty(enteredName))
        {
            enteredName = net.SavedName;
            nameDisplay.SetText(enteredName, "<color=#ffffff55>눌러서 닉네임 입력</color>");
        }
        if (string.IsNullOrEmpty(pinField.text)) pinField.text = net.SavedPin;
        SetStatus(status);
    }

    void ShowLobbyView()
    {
        loginView.SetActive(false);
        lobbyView.SetActive(true);
        waitingView.SetActive(false);
        var me = net.Me;
        lobbyWho.text = me == null ? "" : $"<b>{me.name}</b> 님  ·  {me.RecordText}  ·  승률 {me.WinRateText}";
    }

    void ShowWaitingView(string code)
    {
        if (!onlinePanel.activeSelf) ShowOnline();
        loginView.SetActive(false);
        lobbyView.SetActive(false);
        waitingView.SetActive(true);
        roomCodeText.text = code;
        SetStatus("");
    }

    void DoLogin()
    {
        string name = (nameField != null ? nameField.text : enteredName).Trim();
        string pin = pinField.text.Trim();
        int len = new System.Globalization.StringInfo(name).LengthInTextElements;
        if (len < 2 || len > 12) { SetStatus("닉네임은 2~12자로 정해 주세요."); return; }
        if (pin.Length != 4 || !int.TryParse(pin, out _)) { SetStatus("PIN은 숫자 4자리입니다."); return; }
        SetStatus(net.State == NetClient.ConnState.Connected ? "로그인하는 중…" : WakeHint);
        net.Login(name, pin);
    }

    void DoJoin()
    {
        string code = codeField.text.Trim();
        if (code.Length != 4) { SetStatus("방 코드는 숫자 4자리입니다."); return; }
        SetStatus("입장하는 중…");
        net.Send(new NetOut { t = "join", code = code });
    }

    void SetStatus(string s)
    {
        if (onlineStatus != null) onlineStatus.text = s ?? "";
    }

    void RefreshMenuStatus()
    {
        if (menuStatus == null || net == null) return;
        var me = net.Me;
        menuStatus.text = me != null ? $"온라인: {me.name}  ·  {me.RecordText}"
            : net.State == NetClient.ConnState.Connecting && !string.IsNullOrEmpty(net.SavedName) ? "온라인 서버에 연결하는 중…"
            : "";
    }

    // ================= 랭킹 =================

    void ShowRanking()
    {
        rankingPanel.SetActive(true);
        rankingPanel.transform.SetAsLastSibling();
        RequestRanking();
    }

    void RequestRanking()
    {
        foreach (Transform c in rankingRows) Destroy(c.gameObject);
        rankingInfo.gameObject.SetActive(true);
        rankingInfo.text = net.State == NetClient.ConnState.Connected ? "불러오는 중…" : WakeHint;
        rankingMe.text = "";
        net.Send("ranking");
    }

    void FillRanking(NetMsg m)
    {
        if (!rankingPanel.activeSelf) return;
        foreach (Transform c in rankingRows) Destroy(c.gameObject);
        var rows = m.rows ?? new NetUser[0];
        rankingInfo.gameObject.SetActive(rows.Length == 0);
        rankingInfo.text = "아직 온라인 대전 기록이 없습니다.";
        string myName = m.me != null && !string.IsNullOrEmpty(m.me.name) ? m.me.name : null;
        foreach (var u in rows)
        {
            bool mine = u.name == myName;
            var c = u.rank == 1 ? new Color(1f, 0.85f, 0.4f) : Color.white;
            RankRow(rankingRows, $"{u.rank}", u.name, $"{u.wins}", $"{u.losses}", $"{u.draws}", u.WinRateText, c, mine);
        }

        if (myName == null)
            rankingMe.text = "<color=#bbbbbb>온라인 대전에서 로그인하면 내 순위가 여기에 보입니다.</color>";
        else if (m.me.rank <= 0)
            rankingMe.text = $"<b>{m.me.name}</b>  ·  아직 온라인 대전 기록이 없습니다.";
        else
            rankingMe.text = $"내 순위  <b><color=#ffd166>{m.me.rank}위</color></b> / {m.total}명   ·   <b>{m.me.name}</b>   ·   {m.me.RecordText}   ·   승률 {m.me.WinRateText}";
    }

    // ================= 확인 창 / 배너 =================

    /// <summary>확인 창. 왼쪽 버튼(noLabel)은 onNo, 오른쪽 버튼(yesLabel)은 onYes를 부른다.</summary>
    public void Confirm(string text, string yesLabel, Action onYes, string noLabel = "취소", Action onNo = null)
    {
        confirmText.text = text;
        confirmYesLabel.text = yesLabel;
        confirmNoLabel.text = noLabel;
        confirmYes = onYes;
        confirmNo = onNo;
        confirmPanel.SetActive(true);
        confirmPanel.transform.SetAsLastSibling();
    }

    /// <summary>답하지 않은 채로 확인 창을 닫는다 (버튼의 동작은 부르지 않음).</summary>
    public void CloseConfirm()
    {
        confirmYes = confirmNo = null;
        if (confirmPanel != null) confirmPanel.SetActive(false);
    }

    /// <param name="countdown">0보다 크면 남은 초를 함께 보여 준다.</param>
    /// <param name="autoHide">0보다 크면 그 시간 뒤에 저절로 숨는다.</param>
    public void ShowBanner(string text, float countdown = 0f, float autoHide = 0f)
    {
        bannerBase = text;
        bannerEndsAt = countdown > 0f ? Time.unscaledTime + countdown : -1f;
        bannerHideAt = autoHide > 0f ? Time.unscaledTime + autoHide : -1f;
        bannerText.text = text;
        banner.SetActive(true);
    }

    public void HideBanner()
    {
        if (banner != null) banner.SetActive(false);
        bannerEndsAt = bannerHideAt = -1f;
    }

    void Update()
    {
        if (banner == null || !banner.activeSelf) return;
        if (bannerHideAt > 0f && Time.unscaledTime >= bannerHideAt) { HideBanner(); return; }
        if (bannerEndsAt > 0f)
            bannerText.text = $"{bannerBase}  <b>{Mathf.Max(0, Mathf.CeilToInt(bannerEndsAt - Time.unscaledTime))}초</b>";
    }
}

static class TextExt
{
    public static void SetText(this Text t, string value, string placeholder)
    {
        if (t != null) t.text = string.IsNullOrEmpty(value) ? placeholder : value;
    }
}
