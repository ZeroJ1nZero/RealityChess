using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 메인 메뉴, 게임 방법, 설정, 플레이 HUD, 공격 미리보기, 프로모션, 결과 화면을 만든다.
/// </summary>
public partial class UIManager : MonoBehaviour
{
    [Tooltip("한글이 들어 있는 폰트 (WebGL은 OS 폰트를 쓸 수 없어 프로젝트에 포함해야 한다)")]
    public Font font;

    static readonly Color PanelColor = new Color(0.08f, 0.1f, 0.14f, 0.95f);
    static readonly Color DimColor = new Color(0f, 0f, 0f, 0.6f);
    static readonly Color Primary = new Color(0.22f, 0.47f, 0.85f);
    static readonly Color Secondary = new Color(0.3f, 0.33f, 0.4f);
    static readonly Color Accent = new Color(0.9f, 0.55f, 0.15f);

    GameManager game;
    SoundManager sound;
    RectTransform canvasRoot, labelsRoot;
    GameObject menuPanel, versusPanel, howToPanel, settingsPanel, hudPanel, promotionPanel, gameOverPanel;
    RectTransform tooltip;
    Text whiteClock, blackClock;
    Image whiteClockBg, blackClockBg;
    Text tooltipText, turnText, selectedText, gameOverTitle, gameOverReason, gameOverRecord, promotionTitle, volumeValue;
    Text whiteName, blackName, hudMenuLabel, gameOverPrimaryLabel;
    GameMode gameOverMode;
    Button resignButton, drawButton;
    RectTransform promotionButtons;
    GameObject cinematicBlocker;
    CanvasGroup hourglass;

    // ================= 생성 =================

    public void Build(GameManager gm, SoundManager sm, NetClient nc)
    {
        game = gm;
        sound = sm;
        net = nc;
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        if (FindAnyObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        var canvasGo = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRoot = (RectTransform)canvasGo.transform;

        labelsRoot = Stretch(NewRect("HealthLabels", canvasRoot));

        BuildHud();
        BuildBanner();
        BuildMenu();
        BuildVersus();
        BuildOnline();
        BuildRanking();
        BuildPromotion();
        BuildGameOver();
        BuildHowTo();
        BuildSettings();
        BuildConfirm();
        BuildTooltip();
        BuildCinematic();
        HookNet();
    }

    void BuildMenu()
    {
        menuPanel = Dim("MainMenu", 0.45f);
        var col = Column(menuPanel.transform, new Vector2(620, 860), 20);

        Label(col, "REALITY CHESS", 84, TextAnchor.MiddleCenter, Color.white, 110).fontStyle = FontStyle.Bold;
        Spacer(col, 20);
        MakeButton(col, "게임 방법", Secondary, () => howToPanel.SetActive(true), 80);
        MakeButton(col, "싱글 모드", Primary, () => game.StartSingle(), 80);
        MakeButton(col, "대전 모드", Primary, ShowVersus, 80);
        MakeButton(col, "랭킹", Accent, ShowRanking, 80);
        MakeButton(col, "게임 설정", Secondary, () => settingsPanel.SetActive(true), 80);
        menuStatus = Label(col, "", 24, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f), 40);
    }

    /// <summary>대전 모드: 온라인 대전 / 같은 화면 대전 중에서 고른다.</summary>
    void BuildVersus()
    {
        versusPanel = Dim("Versus", 0.7f);
        var col = Column(versusPanel.transform, new Vector2(680, 520), 20);
        col.GetComponent<Image>().color = PanelColor;
        col.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(50, 50, 40, 40);
        Label(col, "대전 모드", 52, TextAnchor.MiddleCenter, Color.white, 76).fontStyle = FontStyle.Bold;
        MakeButton(col, "온라인 대전", Primary, ShowOnline, 80);
        MakeButton(col, "같은 화면 대전", Primary, () => game.StartGame(), 80);
        Spacer(col, 4);
        MakeButton(col, "뒤로", Secondary, () => versusPanel.SetActive(false), 70, 30);
        versusPanel.SetActive(false);
    }

    void ShowVersus()
    {
        versusPanel.SetActive(true);
        versusPanel.transform.SetAsLastSibling();
    }

    void BuildHud()
    {
        hudPanel = Stretch(NewRect("HUD", canvasRoot)).gameObject;

        var top = Place(Img(NewRect("TurnBar", hudPanel.transform), PanelColor).rectTransform,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(460, 76));
        turnText = Label(top, "백 차례", 40, TextAnchor.MiddleCenter, Color.white);
        Stretch(turnText.rectTransform);
        turnText.fontStyle = FontStyle.Bold;

        whiteClock = Clock("WhiteClock", -360f, out whiteClockBg);
        blackClock = Clock("BlackClock", 360f, out blackClockBg);
        whiteName = PlayerName(-360f);
        blackName = PlayerName(360f);

        var right = NewRect("TopRight", hudPanel.transform);
        Place(right, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -16), new Vector2(220, 300));
        var v = right.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 12; v.childControlHeight = true; v.childControlWidth = true; v.childForceExpandHeight = false;
        MakeButton(right, "게임 방법", Secondary, () => howToPanel.SetActive(true), 66, 28);
        resignButton = MakeButton(right, "항복", new Color(0.7f, 0.25f, 0.2f), OnResign, 66, 28);
        drawButton = MakeButton(right, "무승부 요청", new Color(0.35f, 0.45f, 0.55f), () => game.OfferDraw(), 66, 28);
        hudMenuLabel = MakeButton(right, "메인 메뉴", Secondary, OnHudMenu, 66, 28).GetComponentInChildren<Text>();

        var info = Place(Img(NewRect("SelectedInfo", hudPanel.transform), PanelColor).rectTransform,
            new Vector2(0, 0), new Vector2(0, 0), new Vector2(16, 16), new Vector2(520, 150));
        selectedText = Label(info, "", 28, TextAnchor.MiddleLeft, Color.white);
        Stretch(selectedText.rectTransform, 22, 12);

        var legend = Place(Img(NewRect("Legend", hudPanel.transform), PanelColor).rectTransform,
            new Vector2(1, 0), new Vector2(1, 0), new Vector2(-16, 16), new Vector2(400, 230));
        var lv = legend.gameObject.AddComponent<VerticalLayoutGroup>();
        lv.padding = new RectOffset(20, 20, 16, 16); lv.spacing = 8;
        lv.childControlHeight = true; lv.childControlWidth = true; lv.childForceExpandHeight = false;
        Label(legend, "<b>칸 색 안내</b>", 26, TextAnchor.MiddleLeft, Color.white, 36);
        LegendRow(legend, game.moveColor, "이동 가능");
        LegendRow(legend, game.killColor, "처치 후 이동");
        LegendRow(legend, game.rangedColor, "원거리 공격 (이동 없음)");
        Label(legend, "우클릭: 선택 취소", 22, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f), 30);
    }

    Text Clock(string name, float x, out Image bg)
    {
        bg = Img(NewRect(name, hudPanel.transform), PanelColor);
        Place(bg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, -16), new Vector2(240, 76));
        var t = Label(bg.rectTransform, "", 36, TextAnchor.MiddleCenter, Color.white);
        Stretch(t.rectTransform);
        t.fontStyle = FontStyle.Bold;
        return t;
    }

    Text PlayerName(float x)
    {
        var t = Label(hudPanel.transform, "", 26, TextAnchor.MiddleCenter, Color.white);
        Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, -96), new Vector2(320, 40));
        t.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
        return t;
    }

    /// <summary>시계 아래에 이름을 보여 준다 (null이면 숨김). markMe면 내 쪽에 (나)를 붙인다.</summary>
    public void SetPlayers(string white, string black, bool myWhite, bool markMe = true)
    {
        bool show = white != null;
        whiteName.gameObject.SetActive(show);
        blackName.gameObject.SetActive(show);
        if (show)
        {
            whiteName.text = white + (markMe && myWhite ? "  <color=#ffd166>(나)</color>" : "");
            blackName.text = black + (markMe && !myWhite ? "  <color=#ffd166>(나)</color>" : "");
        }
        hudMenuLabel.text = "메인 메뉴";
    }

    void OnHudMenu()
    {
        if (game.Online && game.State != GameState.GameOver)
            Confirm("대전 중에 메인 메뉴로 나가면 <b>패배</b>로 기록됩니다.\n정말 나갈까요?", "나가기", () => game.ReturnToMenu());
        else
            game.ReturnToMenu();
    }

    void OnResign()
    {
        if (!game.CanResign) return;
        string text = game.Mode == GameMode.Local ? $"<b>{PieceInfo.Side(game.WhiteTurn)}</b>이 항복할까요?\n{PieceInfo.Side(!game.WhiteTurn)}이 승리합니다."
            : game.Online ? "항복하면 <b>패배</b>로 기록됩니다.\n정말 항복할까요?"
            : "정말 항복할까요?\n<size=24>(싱글 모드는 전적에 반영되지 않습니다)</size>";
        Confirm(text, "항복", () => game.Resign());
    }

    /// <summary>HUD의 항복·무승부 요청 버튼을 누를 수 있는지 매 프레임 맞춘다.</summary>
    public void SetGameActions(bool canResign, bool canOfferDraw)
    {
        if (resignButton != null && resignButton.interactable != canResign) resignButton.interactable = canResign;
        if (drawButton != null && drawButton.interactable != canOfferDraw) drawButton.interactable = canOfferDraw;
    }

    public bool IsHowToOpen => howToPanel != null && howToPanel.activeSelf;

    public void UpdateClocks(float white, float black, bool whiteTurn, float warning)
    {
        SetClock(whiteClock, whiteClockBg, "백", white, whiteTurn, warning);
        SetClock(blackClock, blackClockBg, "흑", black, !whiteTurn, warning);
    }

    void SetClock(Text t, Image bg, string side, float seconds, bool active, float warning)
    {
        int s = Mathf.CeilToInt(seconds);
        t.text = $"{side}  {s / 60}:{s % 60:00}";
        bool low = seconds <= warning;
        t.color = low ? new Color(1f, 0.35f, 0.3f) : (active ? Color.white : new Color(1, 1, 1, 0.45f));
        bg.color = active ? new Color(0.16f, 0.22f, 0.34f, 0.95f) : PanelColor;
    }

    void LegendRow(Transform parent, Color c, string text)
    {
        var row = NewRect("Row", parent);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 34;
        var chip = Place(Img(NewRect("Chip", row), c).rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(30, 30));
        var t = Label(row, text, 24, TextAnchor.MiddleLeft, Color.white);
        Stretch(t.rectTransform);
        t.rectTransform.offsetMin = new Vector2(44, 0);
    }

    void BuildHowTo()
    {
        howToPanel = Dim("HowTo", 0.7f);
        var box = Place(Img(NewRect("Box", howToPanel.transform), PanelColor).rectTransform,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240, 900));

        var title = Place(Label(box, "게임 방법", 48, TextAnchor.MiddleCenter, Color.white).rectTransform,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(800, 70));
        title.GetComponent<Text>().fontStyle = FontStyle.Bold;

        // 스크롤 영역
        var view = NewRect("Viewport", box);
        view.anchorMin = new Vector2(0, 0); view.anchorMax = new Vector2(1, 1);
        view.offsetMin = new Vector2(50, 120); view.offsetMax = new Vector2(-50, -100);
        view.gameObject.AddComponent<RectMask2D>();
        Img(view, new Color(1, 1, 1, 0.02f));

        var content = Label(view, HowToText, 28, TextAnchor.UpperLeft, Color.white);
        var crt = content.rectTransform;
        crt.anchorMin = new Vector2(0, 1); crt.anchorMax = new Vector2(1, 1);
        crt.pivot = new Vector2(0.5f, 1); crt.offsetMin = new Vector2(10, 0); crt.offsetMax = new Vector2(-10, 0);
        content.lineSpacing = 1.15f;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = crt; scroll.viewport = view; scroll.horizontal = false;
        scroll.scrollSensitivity = 40; scroll.movementType = ScrollRect.MovementType.Clamped;

        Label(box, "마우스 휠로 스크롤", 22, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.5f))
            .rectTransform.SetAnchors(new Vector2(0, 0), new Vector2(0, 0), new Vector2(50, 30), new Vector2(400, 60));

        var close = MakeButton(box, "닫기", Primary, () => howToPanel.SetActive(false), 70, 30);
        Place((RectTransform)close.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 25), new Vector2(240, 70));
        howToPanel.SetActive(false);
    }

    void BuildSettings()
    {
        settingsPanel = Dim("Settings", 0.7f);
        var box = Place(Img(NewRect("Box", settingsPanel.transform), PanelColor).rectTransform,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 420));

        Place(Label(box, "게임 설정", 48, TextAnchor.MiddleCenter, Color.white).rectTransform,
            new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(600, 70));

        Place(Label(box, "사운드 볼륨", 32, TextAnchor.MiddleLeft, Color.white).rectTransform,
            new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(60, 40), new Vector2(300, 50));
        volumeValue = Label(box, "", 32, TextAnchor.MiddleRight, Color.white);
        Place(volumeValue.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-60, 40), new Vector2(160, 50));

        var slider = DefaultControls.CreateSlider(new DefaultControls.Resources()).GetComponent<Slider>();
        slider.transform.SetParent(box, false);
        Place((RectTransform)slider.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -30), new Vector2(640, 40));
        foreach (var img in slider.GetComponentsInChildren<Image>())
        {
            if (img.name == "Background") img.color = new Color(1, 1, 1, 0.15f);
            else if (img.name == "Fill") img.color = Primary;
            else if (img.name == "Handle") { img.color = Color.white; ((RectTransform)img.transform).sizeDelta = new Vector2(36, 0); }
        }
        slider.minValue = 0; slider.maxValue = 1;
        slider.value = sound.volume;
        volumeValue.text = Mathf.RoundToInt(sound.volume * 100) + "%";
        slider.onValueChanged.AddListener(v =>
        {
            sound.SetVolume(v);
            volumeValue.text = Mathf.RoundToInt(v * 100) + "%";
        });

        var close = MakeButton(box, "닫기", Primary, () => settingsPanel.SetActive(false), 70, 30);
        Place((RectTransform)close.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(240, 70));
        settingsPanel.SetActive(false);
    }

    void BuildPromotion()
    {
        promotionPanel = Dim("Promotion", 0.5f);
        var box = Place(Img(NewRect("Box", promotionPanel.transform), PanelColor).rectTransform,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000, 340));
        promotionTitle = Label(box, "", 40, TextAnchor.MiddleCenter, Color.white);
        Place(promotionTitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(900, 70));

        promotionButtons = NewRect("Buttons", box);
        Place(promotionButtons, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(920, 160));
        var h = promotionButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 20; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true;
        promotionPanel.SetActive(false);
    }

    void BuildGameOver()
    {
        gameOverPanel = Dim("GameOver", 0.6f);
        var col = Column(gameOverPanel.transform, new Vector2(760, 540), 20);
        col.GetComponent<Image>().color = PanelColor;
        var lg = col.GetComponent<VerticalLayoutGroup>();
        lg.padding = new RectOffset(50, 50, 40, 40);
        gameOverTitle = Label(col, "", 72, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f), 100);
        gameOverTitle.fontStyle = FontStyle.Bold;
        gameOverReason = Label(col, "", 30, TextAnchor.MiddleCenter, Color.white, 60);
        gameOverRecord = Label(col, "", 28, TextAnchor.MiddleCenter, new Color(0.75f, 0.9f, 1f), 44);
        Spacer(col, 6);
        gameOverPrimaryLabel = MakeButton(col, "다시 하기", Primary, () =>
        {
            if (gameOverMode == GameMode.Online) game.ReturnToLobby();
            else game.Restart();
        }, 80).GetComponentInChildren<Text>();
        MakeButton(col, "메인 메뉴", Secondary, () => game.ReturnToMenu(), 80);
        gameOverPanel.SetActive(false);
    }

    void BuildTooltip()
    {
        var img = Img(NewRect("AttackPreview", canvasRoot), new Color(0.05f, 0.06f, 0.09f, 0.95f));
        img.raycastTarget = false;
        tooltip = img.rectTransform;
        tooltip.anchorMin = tooltip.anchorMax = Vector2.zero;
        var v = tooltip.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(18, 18, 14, 14);
        v.childControlHeight = true; v.childControlWidth = true;
        var fit = tooltip.gameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        tooltipText = Label(tooltip, "", 26, TextAnchor.UpperLeft, Color.white);
        tooltipText.horizontalOverflow = HorizontalWrapMode.Overflow;
        tooltipText.lineSpacing = 1.1f;
        tooltip.gameObject.SetActive(false);
    }

    // ================= 화면 전환 =================

    public void ShowMenu()
    {
        menuPanel.SetActive(true);
        versusPanel.SetActive(false);
        hudPanel.SetActive(false);
        gameOverPanel.SetActive(false);
        promotionPanel.SetActive(false);
        onlinePanel.SetActive(false);
        rankingPanel.SetActive(false);
        confirmPanel.SetActive(false);
        HideBanner();
        HideTooltip();
        RefreshMenuStatus();
    }

    public void ShowGame()
    {
        menuPanel.SetActive(false);
        versusPanel.SetActive(false);
        hudPanel.SetActive(true);
        gameOverPanel.SetActive(false);
        promotionPanel.SetActive(false);
        howToPanel.SetActive(false);
        settingsPanel.SetActive(false);
        onlinePanel.SetActive(false);
        rankingPanel.SetActive(false);
        confirmPanel.SetActive(false);
        ShowSelected(null);
    }

    /// <param name="myTurn">온라인·싱글이면 내 차례인지, 같은 화면 대전이면 null.</param>
    /// <param name="vsAi">싱글 모드이면 상대를 "AI"로 부른다.</param>
    public void UpdateTurn(bool white, bool? myTurn = null, bool vsAi = false)
    {
        turnText.text = myTurn == null ? $"{PieceInfo.Side(white)} 차례"
            : myTurn.Value ? $"내 차례 ({PieceInfo.Side(white)})"
            : $"{(vsAi ? "AI" : "상대")} 차례 ({PieceInfo.Side(white)})";
        turnText.color = PieceInfo.SideColor(white);
    }

    public void ShowSelected(ChessPiece p)
    {
        if (selectedText == null) return;
        selectedText.text = p == null
            ? "<color=#bbbbbb>내 기물을 클릭해 선택하세요.\n적 기물에 마우스를 올리면\n공격 결과를 미리 볼 수 있습니다.</color>"
            : $"<b>{PieceInfo.Side(p.isWhite)} {PieceInfo.Name(p.type)}</b>\n체력 {p.health}/{p.maxHealth}   공격력 {p.attack}";
    }

    public void ShowGameOver(string title, string reason, GameMode mode, string record = null)
    {
        bool online = mode == GameMode.Online;
        HideTooltip();
        HideBanner();
        confirmPanel.SetActive(false);
        promotionPanel.SetActive(false);
        gameOverTitle.text = title;
        gameOverReason.text = reason;
        gameOverMode = mode;
        gameOverPrimaryLabel.text = online ? "로비로" : "다시 하기";
        gameOverRecord.gameObject.SetActive(online);
        gameOverRecord.text = record ?? "";
        gameOverPanel.SetActive(true);
    }

    /// <summary>서버가 전적을 저장한 뒤 결과 화면의 전적 줄을 바꾼다.</summary>
    public void SetGameOverRecord(string text)
    {
        if (gameOverRecord != null && gameOverMode == GameMode.Online) gameOverRecord.text = text;
    }

    public void ShowPromotion(bool white, ChessPiece[] options)
    {
        promotionTitle.text = $"{PieceInfo.Side(white)} 폰 프로모션 — 바꿀 기물을 고르세요";
        foreach (Transform c in promotionButtons) Destroy(c.gameObject);
        foreach (var o in options)
        {
            var type = o.type;
            MakeButton(promotionButtons, $"{PieceInfo.Name(type)}\n<size=22>체력 {o.maxHealth} · 공격 {o.attack}</size>",
                Primary, () => game.Promote(type), 140, 34);
        }
        promotionPanel.SetActive(true);
    }

    public void HidePromotion() => promotionPanel.SetActive(false);

    public void ShowTooltip(string text, Vector2 screenPos)
    {
        if (tooltip == null) return;
        tooltipText.text = text;
        tooltip.gameObject.SetActive(true);
        tooltip.SetAsLastSibling();
        // 화면 오른쪽/아래 끝에서는 반대쪽으로 뒤집는다
        bool flipX = screenPos.x > Screen.width * 0.65f;
        bool flipY = screenPos.y < Screen.height * 0.35f;
        tooltip.pivot = new Vector2(flipX ? 1f : 0f, flipY ? 0f : 1f);
        tooltip.position = screenPos + new Vector2(flipX ? -24f : 24f, flipY ? 24f : -24f);
    }

    public void HideTooltip()
    {
        if (tooltip != null && tooltip.gameObject.activeSelf) tooltip.gameObject.SetActive(false);
    }

    // ================= 승부 연출 =================

    void BuildCinematic()
    {
        // 연출 중 클릭을 막는 투명 막
        var block = Stretch(NewRect("CinematicBlocker", canvasRoot));
        Img(block, new Color(0f, 0f, 0f, 0f));
        cinematicBlocker = block.gameObject;
        cinematicBlocker.SetActive(false);

        // 시간 초과 때 화면 가운데 뜨는 모래시계 (코드로 그린 그림)
        var hg = Place(NewRect("Hourglass", canvasRoot), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320, 320));
        var img = hg.gameObject.AddComponent<Image>();
        img.sprite = HourglassSprite();
        img.raycastTarget = false;
        hourglass = hg.gameObject.AddComponent<CanvasGroup>();
        hourglass.blocksRaycasts = false;
        hourglass.alpha = 0f;
        hg.gameObject.SetActive(false);
    }

    /// <summary>연출 중에는 클릭을 막고 체력 표시·툴팁을 숨긴다.</summary>
    public void SetCinematic(bool on, bool hideHud = false)
    {
        HideTooltip();
        if (hudPanel != null && (hideHud || !on) && (menuPanel == null || !menuPanel.activeSelf)) hudPanel.SetActive(!on);
        if (cinematicBlocker != null)
        {
            cinematicBlocker.SetActive(on);
            cinematicBlocker.transform.SetAsLastSibling();
        }
        if (labelsRoot != null) labelsRoot.gameObject.SetActive(!on);
        if (!on) HideHourglass();
    }

    /// <summary>모래시계가 서서히 나타나 잠시 머문다.</summary>
    public IEnumerator HourglassIn(float fade = 0.6f, float hold = 0.8f)
    {
        var rt = (RectTransform)hourglass.transform;
        hourglass.gameObject.SetActive(true);
        rt.SetAsLastSibling();
        rt.localRotation = Quaternion.identity;
        for (float t = 0; t < 1f; t += Time.deltaTime / fade)
        {
            hourglass.alpha = t;
            rt.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        hourglass.alpha = 1f;
        rt.localScale = Vector3.one;
        // 머무는 동안 한 번 뒤집힌다
        for (float t = 0; t < 1f; t += Time.deltaTime / hold)
        {
            rt.localRotation = Quaternion.Euler(0f, 0f, 180f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / 0.5f)));
            yield return null;
        }
    }

    /// <summary>모래시계가 서서히 사라진다.</summary>
    public IEnumerator HourglassOut(float fade = 0.7f)
    {
        float a0 = hourglass.alpha;
        for (float t = 0; t < 1f; t += Time.deltaTime / fade)
        {
            hourglass.alpha = a0 * (1f - t);
            yield return null;
        }
        HideHourglass();
    }

    public void HideHourglass()
    {
        if (hourglass == null) return;
        hourglass.alpha = 0f;
        hourglass.gameObject.SetActive(false);
    }

    static Sprite HourglassSprite()
    {
        const int N = 256;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[N * N];
        var wood = new Color(0.55f, 0.34f, 0.18f, 1f);
        var woodDark = new Color(0.36f, 0.21f, 0.1f, 1f);
        var glass = new Color(0.75f, 0.88f, 1f, 0.28f);
        var rim = new Color(0.85f, 0.95f, 1f, 0.95f);
        var sand = new Color(0.98f, 0.78f, 0.36f, 1f);
        const float mid = (N - 1) / 2f, top = 214f, bottom = 42f, neck = 7f, bulb = 82f;

        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            Color c = Color.clear;
            float dx = Mathf.Abs(x - mid);

            // 위·아래 나무 받침
            if ((y >= top && y < top + 20 || y > bottom - 20 && y <= bottom) && dx < 104)
                c = (y == (int)top || y == (int)bottom || dx > 98) ? woodDark : wood;
            // 받침을 잇는 기둥
            else if (y > bottom && y < top && dx > 92 && dx < 100)
                c = wood;
            else if (y > bottom && y < top)
            {
                float u = Mathf.Abs(y - mid) / (top - mid);            // 0 = 가운데 목, 1 = 끝
                float w = neck + (bulb - neck) * Mathf.Sqrt(u);         // 유리 반폭
                if (dx < w)
                {
                    c = glass;
                    bool sandBottom = y < mid && y < bottom + 52;          // 아래 칸에 쌓인 모래
                    bool sandTop = y > mid && y < mid + 38;                // 위 칸에 남은 모래
                    bool stream = dx < 2.5f && y < mid && y >= bottom + 52; // 떨어지는 모래 줄기
                    if (sandBottom || sandTop || stream) c = sand;
                    if (dx > w - 4) c = rim;
                }
            }
            px[y * N + x] = c;
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
    }

    public void CreateHealthLabel(ChessPiece p, Camera cam)
    {
        var bg = Img(NewRect("HP " + p.name, labelsRoot),
            p.isWhite ? new Color(0.95f, 0.92f, 0.85f, 0.92f) : new Color(0.12f, 0.12f, 0.16f, 0.92f));
        bg.raycastTarget = false;
        var rt = bg.rectTransform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(66, 34);

        var text = Label(rt, "", 22, TextAnchor.MiddleCenter, p.isWhite ? new Color(0.15f, 0.12f, 0.1f) : Color.white);
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(0, 7);
        text.fontStyle = FontStyle.Bold;

        var barBg = Img(NewRect("Bar", rt), new Color(0, 0, 0, 0.5f));
        barBg.raycastTarget = false;
        var barRt = barBg.rectTransform;
        barRt.anchorMin = new Vector2(0, 0); barRt.anchorMax = new Vector2(1, 0);
        barRt.pivot = new Vector2(0.5f, 0); barRt.offsetMin = new Vector2(4, 3); barRt.offsetMax = new Vector2(-4, 9);

        var fill = Img(NewRect("Fill", barRt), Color.green);
        fill.raycastTarget = false;
        Stretch(fill.rectTransform);

        var label = rt.gameObject.AddComponent<HealthLabel>();
        label.target = p; label.cam = cam; label.text = text;
        label.fill = fill.rectTransform; label.fillImage = fill;
    }

    // ================= 헬퍼 =================

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static RectTransform Stretch(RectTransform rt, float padX = 0, float padY = 0)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padX, padY); rt.offsetMax = new Vector2(-padX, -padY);
        return rt;
    }

    static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    static Image Img(RectTransform rt, Color c)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        return img;
    }

    GameObject Dim(string name, float alpha)
    {
        var rt = Stretch(NewRect(name, canvasRoot));
        Img(rt, new Color(DimColor.r, DimColor.g, DimColor.b, alpha));
        return rt.gameObject;
    }

    RectTransform Column(Transform parent, Vector2 size, float spacing)
    {
        var rt = Place(NewRect("Column", parent), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
        Img(rt, new Color(0, 0, 0, 0));
        var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = spacing;
        v.childAlignment = TextAnchor.MiddleCenter;
        v.childControlHeight = true; v.childControlWidth = true;
        v.childForceExpandHeight = false; v.childForceExpandWidth = true;
        return rt;
    }

    static void Spacer(Transform parent, float h)
    {
        NewRect("Space", parent).gameObject.AddComponent<LayoutElement>().preferredHeight = h;
    }

    Text Label(Transform parent, string text, int size, TextAnchor align, Color color, float preferredHeight = -1)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.supportRichText = true;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        if (preferredHeight > 0) rt.gameObject.AddComponent<LayoutElement>().preferredHeight = preferredHeight;
        return t;
    }

    Button MakeButton(Transform parent, string label, Color color, UnityAction onClick, float height, int fontSize = 36)
    {
        var rt = NewRect("Button " + label, parent);
        rt.sizeDelta = new Vector2(300, height);
        rt.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        var img = Img(rt, Color.white);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var cb = b.colors;
        cb.normalColor = color;
        cb.highlightedColor = Color.Lerp(color, Color.white, 0.25f);
        cb.pressedColor = Color.Lerp(color, Color.black, 0.25f);
        cb.selectedColor = color;
        cb.disabledColor = new Color(color.r * 0.5f, color.g * 0.5f, color.b * 0.5f, 0.6f);
        cb.colorMultiplier = 1f;
        b.colors = cb;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener(() => { sound.PlayClick(); onClick(); });

        var t = Label(rt, label, fontSize, TextAnchor.MiddleCenter, Color.white);
        Stretch(t.rectTransform, 8, 4);
        return b;
    }

    // ================= 게임 방법 텍스트 =================

    const string HowToText =
@"<size=34><b><color=#7fb2ff>■ 기존 체스와 같은 점</color></b></size>
• 8×8 보드와 처음 기물 배치가 같습니다.
• 각 기물이 움직이는 방법과 공격할 수 있는 범위가 일반 체스와 똑같습니다.
  (폰은 앞으로 이동하고 대각선 앞으로 공격, 나이트는 L자로 뛰어넘기 등)
• 백이 먼저 두고, 한 번에 한 기물씩 번갈아 둡니다.
• 폰이 끝 줄에 닿으면 퀸·룩·비숍·나이트 중 하나로 프로모션합니다.

<size=34><b><color=#ffb86b>■ 바뀐 점</color></b></size>
• 모든 기물에 <b>체력</b>과 <b>공격력</b>이 있고, 머리 위에 체력이 항상 표시됩니다.
• 공격하면 결과가 두 가지로 나뉩니다.
  - <color=#ff6b6b><b>처치 후 이동</b></color>: 공격력 ≥ 상대 체력이면 상대를 잡고 그 칸으로 이동합니다.
  - <color=#ffa94d><b>원거리 공격</b></color>: 공격력 < 상대 체력이면 제자리에서 데미지만 주고, 공격한 기물은 움직이지 않습니다.
• 체크와 체크메이트가 없습니다. <b>킹의 체력이 0이 되면 패배</b>합니다.
• <b>시간제한</b>: 각자 5분을 갖고, 자기 차례에만 시간이 줄어듭니다. <b>시간이 0이 되면 패배</b>합니다.
  (기물이 움직이는 동안, 프로모션 선택 중에는 시간이 멈춥니다.
   같은 화면 대전·싱글 모드에서는 게임 방법을 보는 동안에도 멈춥니다.)
• 프로모션으로 바뀐 기물은 체력이 가득 찬 상태로 시작합니다.
• 캐슬링과 앙파상은 없습니다.

<size=34><b><color=#8fe39a>■ 진행 방법</color></b></size>
1. 자기 차례에 자기 기물을 클릭해 선택합니다.
2. 칸 색으로 할 수 있는 행동이 표시됩니다.
   <color=#5fd16f>초록</color> 이동 · <color=#ff5a5a>빨강</color> 처치 후 이동 · <color=#ffa94d>주황</color> 원거리 공격(이동 없음)
3. 적 기물에 마우스를 올리면 결과(이동 여부)와 예상 데미지를 미리 볼 수 있습니다.
4. 원하는 칸을 클릭하면 실행되고 차례가 넘어갑니다. 우클릭하면 선택을 취소합니다.
5. 상대 킹의 체력을 0으로 만들면 승리합니다.

<size=34><b><color=#ffd166>■ 싱글 모드 (AI 상대)</color></b></size>
• 친구가 없을 때 혼자 연습하는 모드입니다. 내가 백, AI가 흑입니다.
• 룰과 5분 시계는 같지만 <b>내 시계만 흐르고</b>, AI는 1~2초 안에 둡니다.
• AI는 잡을 수 있는 기물을 잡고 자기 킹을 지킵니다. 아무렇게나 두면 집니다.
• 싱글 모드 결과는 전적·랭킹에 반영되지 않습니다.

<size=34><b><color=#ff9b9b>■ 항복과 무승부 요청</color></b></size>
• <b>항복</b>: 확인 창을 거친 뒤 바로 집니다.
  (같은 화면 대전은 지금 차례인 쪽이 지고, 온라인 대전은 패배로 기록됩니다.)
• <b>무승부 요청</b>: 자기 차례에만 할 수 있습니다. 상대가 수락하면 무승부로 끝납니다.
  - 온라인 대전: 상대 화면에 수락/거절 창이 뜹니다. 답을 받기 전에 수를 두면 요청은 취소됩니다.
  - 같은 화면 대전: 상대가 수락/거절을 고릅니다.
  - 싱글 모드: AI는 자기 형세(남은 기물·체력)가 불리할 때만 받아들입니다.
• 요청이 거절되면 한 수를 둔 다음에야 다시 요청할 수 있습니다.
• 온라인 대전 중에 <b>메인 메뉴</b>로 나가도 패배로 기록됩니다.

<size=34><b><color=#7fd8ff>■ 온라인 대전</color></b></size>
• 닉네임과 숫자 4자리 PIN으로 로그인합니다. 처음 쓰는 닉네임이면 새로 만들어지고,
  다른 PC에서도 같은 닉네임·PIN으로 이어서 할 수 있습니다.
• <b>방 만들기</b>를 누르면 4자리 방 코드가 나옵니다. 친구가 그 코드를 입력하면 바로 시작합니다.
  백·흑은 무작위로 정해집니다.
• 대전 중에 메인 메뉴로 나가거나, 창을 닫거나 연결이 끊긴 뒤 <b>30초 안에 돌아오지 않으면 패배</b>합니다.
  (같은 PC·같은 브라우저로 다시 열면 자동으로 로그인되어 이어서 둡니다.)
• 온라인 대전이 끝나면 승·패·무가 기록되고, 메인 메뉴의 <b>랭킹</b>에서 순위를 볼 수 있습니다.
  순위는 승수가 많은 순서이고, 승수가 같으면 패가 적은 사람이 위입니다.
• 싱글 모드와 같은 화면 대전은 전적에 반영되지 않습니다.

<size=34><b><color=#e0a3ff>■ 수치는 이렇게 정했습니다</color></b></size>
<b>기물     체력   공격력</b>
폰          2        1
나이트    3        2
비숍       3        2
룩          4        3
퀸          5        3
킹          6        1

• 일반 체스의 기물 가치(폰 1, 나이트·비숍 3, 룩 5, 퀸 9) 순서를 그대로 따랐습니다.
  가치가 높은 기물일수록 체력과 공격력이 높습니다.
• 나이트와 비숍은 가치가 같으므로 수치도 같습니다.
• 퀸은 움직일 수 있는 범위가 가장 넓어서, 공격력까지 가장 높으면 지나치게 강해집니다.
  그래서 체력만 룩보다 높이고 공격력은 룩과 같은 3으로 두었습니다.
• 킹은 잃으면 끝나는 기물이라 가장 높은 체력(6)을 주어 한 번에 끝나지 않게 했고,
  일반 체스에서도 직접 싸우는 기물이 아니므로 공격력은 1로 낮게 두었습니다.
• 가장 센 공격력(3)으로도 킹은 최소 두 번 맞아야 쓰러지므로, 한 수로 역전되기보다
  킹을 지키고 몰아붙이는 수 싸움이 생깁니다.
• 폰은 체력 2, 공격력 1이라 폰끼리는 한 번에 잡지 못하고 원거리 공격부터 하게 됩니다.

※ 수치는 각 기물 프리팹의 인스펙터에서 바로 조정할 수 있습니다.";
}

static class RectTransformExt
{
    public static void SetAnchors(this RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}
