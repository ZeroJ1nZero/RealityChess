using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#endif

/// <summary>
/// 온라인 대전 서버와의 연결. WebGL에서는 브라우저 WebSocket(RCWeb.jslib), 에디터에서는 .NET ClientWebSocket을 쓴다.
/// 로그인한 뒤 연결이 끊기면 저절로 다시 연결하고 다시 로그인한다 (대전 중이면 서버가 이어서 두게 해 준다).
/// </summary>
public class NetClient : MonoBehaviour
{
    [Tooltip("서버 주소. 비워 두면 WebGL에서는 게임이 열린 주소의 /ws, 에디터에서는 아래 에디터용 주소를 쓴다.")]
    public string serverUrl = "";
    [Tooltip("에디터에서 Play 할 때 접속할 서버 (Server 폴더에서 npm start)")]
    public string editorServerUrl = "ws://localhost:3000/ws";

    public enum ConnState { Disconnected, Connecting, Connected }
    public ConnState State { get; private set; } = ConnState.Disconnected;
    public bool LoggedIn => Me != null;
    public NetUser Me { get; private set; }

    /// <summary>서버에서 온 모든 메시지 (메인 스레드).</summary>
    public event Action<NetMsg> OnMessage;
    /// <summary>연결 상태가 바뀔 때.</summary>
    public event Action OnStateChanged;

    const string PrefName = "rc_online_name", PrefPin = "rc_online_pin";
    public string SavedName => PlayerPrefs.GetString(PrefName, "");
    public string SavedPin => PlayerPrefs.GetString(PrefPin, "");

    string loginName, loginPin;     // 다시 연결할 때 쓸 로그인 정보
    bool wantConnected;             // 사용자가 온라인을 쓰는 중 (끊기면 다시 연결)
    float reconnectAt = -1f;
    readonly List<string> outbox = new List<string>();

    public string Url
    {
        get
        {
            if (!string.IsNullOrEmpty(serverUrl)) return serverUrl;
#if UNITY_WEBGL && !UNITY_EDITOR
            return RCWeb_DefaultServerUrl();
#else
            return editorServerUrl;
#endif
        }
    }

    // ================= 공개 API =================

    /// <summary>연결하고 로그인한다. 결과는 login_ok / login_fail 메시지로 온다.</summary>
    public void Login(string name, string pin)
    {
        loginName = name;
        loginPin = pin;
        Me = null;
        wantConnected = true;
        if (State == ConnState.Connected) SendLogin();
        else if (State == ConnState.Disconnected) Connect();
    }

    /// <summary>저장된 닉네임·PIN이 있으면 조용히 로그인한다 (창을 닫았다 다시 열었을 때 대전 이어 두기).</summary>
    public bool TryAutoLogin()
    {
        if (string.IsNullOrEmpty(SavedName) || string.IsNullOrEmpty(SavedPin)) return false;
        Login(SavedName, SavedPin);
        return true;
    }

    public void Logout()
    {
        PlayerPrefs.DeleteKey(PrefPin);
        PlayerPrefs.Save();
        loginName = loginPin = null;
        Me = null;
        wantConnected = false;
        CloseSocket();
        SetState(ConnState.Disconnected);
    }

    /// <summary>로그인 없이 연결만 (랭킹 보기용).</summary>
    public void EnsureConnected()
    {
        wantConnected = true;
        if (State == ConnState.Disconnected) Connect();
    }

    public void Send(NetOut m)
    {
        string json = JsonUtility.ToJson(m);
        if (State == ConnState.Connected) RawSend(json);
        else { outbox.Add(json); EnsureConnected(); }
    }

    public void Send(string type) => Send(new NetOut { t = type });

    // ================= 연결 =================

    void Connect()
    {
        reconnectAt = -1f;
        SetState(ConnState.Connecting);
        OpenSocket(Url);
    }

    void SetState(ConnState s)
    {
        if (State == s) return;
        State = s;
        OnStateChanged?.Invoke();
    }

    void SendLogin() => RawSend(JsonUtility.ToJson(new NetOut { t = "login", name = loginName, pin = loginPin }));

    // 소켓 이벤트 (WebGL에서는 jslib이 SendMessage로 부른다)
    public void OnWsOpen(string _)
    {
        SetState(ConnState.Connected);
        if (!string.IsNullOrEmpty(loginName)) SendLogin();
        foreach (var j in outbox) RawSend(j);
        outbox.Clear();
    }

    public void OnWsClose(string _)
    {
        bool wasLoggedIn = Me != null;
        Me = null;
        SetState(ConnState.Disconnected);
        if (wantConnected) reconnectAt = Time.unscaledTime + (wasLoggedIn ? 1.5f : 3f);
        OnMessage?.Invoke(new NetMsg { t = "disconnected" });
    }

    public void OnWsMessage(string json)
    {
        NetMsg m;
        try { m = JsonUtility.FromJson<NetMsg>(json); }
        catch (Exception e) { Debug.LogWarning("[Net] 읽을 수 없는 메시지: " + json + "\n" + e.Message); return; }
        if (m == null || string.IsNullOrEmpty(m.t)) return;

        switch (m.t)
        {
            case "login_ok":
                Me = m.user;
                PlayerPrefs.SetString(PrefName, m.user.name);
                PlayerPrefs.SetString(PrefPin, loginPin ?? "");
                PlayerPrefs.Save();
                break;
            case "login_fail":
                loginName = loginPin = null;
                break;
            case "kicked":
                // 다른 곳에서 같은 닉네임으로 로그인함 → 다시 연결하지 않는다
                loginName = loginPin = null;
                wantConnected = false;
                break;
            case "end":
                if (m.records != null && Me != null)
                {
                    if (m.records.white != null && m.records.white.name == Me.name) Me = m.records.white;
                    else if (m.records.black != null && m.records.black.name == Me.name) Me = m.records.black;
                }
                break;
        }
        OnMessage?.Invoke(m);
    }

    void Update()
    {
        PumpNative();
        if (reconnectAt > 0f && Time.unscaledTime >= reconnectAt && State == ConnState.Disconnected && wantConnected)
            Connect();
    }

    void OnDestroy() => CloseSocket();

    // ================= 실제 소켓 =================

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void RCWS_Connect(string url, string gameObjectName);
    [DllImport("__Internal")] static extern void RCWS_Send(string msg);
    [DllImport("__Internal")] static extern void RCWS_Close();
    [DllImport("__Internal")] static extern string RCWeb_DefaultServerUrl();

    void OpenSocket(string url) => RCWS_Connect(url, gameObject.name);
    void RawSend(string json) => RCWS_Send(json);
    void CloseSocket() => RCWS_Close();
    void PumpNative() { }
#else
    ClientWebSocket ws;
    CancellationTokenSource cts;
    readonly ConcurrentQueue<(int kind, string data)> events = new ConcurrentQueue<(int, string)>();
    readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);

    void OpenSocket(string url)
    {
        CloseSocket();
        var socket = new ClientWebSocket();
        var token = new CancellationTokenSource();
        ws = socket;
        cts = token;
        Task.Run(async () =>
        {
            try
            {
                await socket.ConnectAsync(new Uri(url), token.Token);
                events.Enqueue((0, null));
                var buf = new byte[8192];
                var sb = new StringBuilder();
                while (socket.State == WebSocketState.Open)
                {
                    var r = await socket.ReceiveAsync(new ArraySegment<byte>(buf), token.Token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                    if (r.EndOfMessage) { events.Enqueue((1, sb.ToString())); sb.Clear(); }
                }
            }
            catch (Exception e)
            {
                if (!token.IsCancellationRequested) Debug.Log("[Net] 연결 끊김: " + e.Message);
            }
            if (!token.IsCancellationRequested) events.Enqueue((2, null));
        });
    }

    void RawSend(string json)
    {
        var socket = ws;
        if (socket == null || socket.State != WebSocketState.Open) return;
        var bytes = Encoding.UTF8.GetBytes(json);
        Task.Run(async () =>
        {
            await sendLock.WaitAsync();
            try { await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None); }
            catch (Exception e) { Debug.Log("[Net] 보내기 실패: " + e.Message); }
            finally { sendLock.Release(); }
        });
    }

    void CloseSocket()
    {
        if (cts != null) { cts.Cancel(); cts = null; }
        if (ws != null)
        {
            try { ws.Abort(); ws.Dispose(); } catch { }
            ws = null;
        }
        while (events.TryDequeue(out _)) { }
    }

    void PumpNative()
    {
        while (events.TryDequeue(out var e))
        {
            if (e.kind == 0) OnWsOpen(null);
            else if (e.kind == 1) OnWsMessage(e.data);
            else OnWsClose(null);
        }
    }
#endif

    // ================= 한글 입력 (WebGL) =================

    /// <summary>브라우저 입력 상자 결과를 받을 곳. (id, 확인 여부, 값)</summary>
    public event Action<string, bool, string> OnPrompt;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void RCWeb_PromptText(string go, string id, string title, string value, int maxLen);
    public static bool UseBrowserPrompt => true;
    public void PromptText(string id, string title, string value, int maxLen)
    {
        WebGLInput.captureAllKeyboardInput = false;
        RCWeb_PromptText(gameObject.name, id, title, value ?? "", maxLen);
    }
#else
    public static bool UseBrowserPrompt => false;
    public void PromptText(string id, string title, string value, int maxLen) { }
#endif

    public void OnPromptResult(string data)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        WebGLInput.captureAllKeyboardInput = true;
#endif
        var parts = data.Split(new[] { '|' }, 3);
        if (parts.Length < 3) return;
        OnPrompt?.Invoke(parts[0], parts[1] == "ok", parts[2]);
    }
}
