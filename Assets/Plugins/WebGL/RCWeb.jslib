// 브라우저 쪽 도우미: WebSocket 연결, 서버 주소, 한글 입력 상자.
// 결과는 SendMessage(게임오브젝트, 함수, 문자열)로 C#(NetClient)에 돌려준다.
mergeInto(LibraryManager.library, {

  RCWS_Connect: function (urlPtr, goPtr) {
    var url = UTF8ToString(urlPtr);
    var go = UTF8ToString(goPtr);
    if (window.rcWs) {
      try { window.rcWs.onclose = null; window.rcWs.close(); } catch (e) {}
    }
    var ws;
    try { ws = new WebSocket(url); } catch (e) {
      SendMessage(go, 'OnWsClose', 'error');
      return;
    }
    window.rcWs = ws;
    ws.onopen = function () { SendMessage(go, 'OnWsOpen', ''); };
    ws.onmessage = function (e) { SendMessage(go, 'OnWsMessage', String(e.data)); };
    ws.onclose = function (e) {
      if (window.rcWs === ws) window.rcWs = null;
      SendMessage(go, 'OnWsClose', String(e.code));
    };
  },

  RCWS_Send: function (msgPtr) {
    var ws = window.rcWs;
    if (ws && ws.readyState === 1) ws.send(UTF8ToString(msgPtr));
  },

  RCWS_Close: function () {
    var ws = window.rcWs;
    window.rcWs = null;
    if (ws) { ws.onclose = null; try { ws.close(); } catch (e) {} }
  },

  // 게임이 열린 주소와 같은 서버의 /ws (http → ws, https → wss)
  RCWeb_DefaultServerUrl: function () {
    var l = window.location;
    var s = (l.protocol === 'https:' ? 'wss:' : 'ws:') + '//' + l.host + '/ws';
    var size = lengthBytesUTF8(s) + 1;
    var buf = _malloc(size);
    stringToUTF8(s, buf, size);
    return buf;
  },

  // 유니티 WebGL 입력칸은 한글 조합이 되지 않아, 브라우저 입력 상자를 잠깐 띄운다.
  // 결과: "id|ok|값" 또는 "id|cancel|"
  RCWeb_PromptText: function (goPtr, idPtr, titlePtr, valuePtr, maxLen) {
    var go = UTF8ToString(goPtr), id = UTF8ToString(idPtr);
    var title = UTF8ToString(titlePtr), value = UTF8ToString(valuePtr);
    var old = document.getElementById('rc-prompt');
    if (old) old.parentNode.removeChild(old);

    var wrap = document.createElement('div');
    wrap.id = 'rc-prompt';
    wrap.style.cssText = 'position:fixed;inset:0;background:rgba(0,0,0,.55);display:flex;align-items:center;justify-content:center;z-index:9999;font-family:sans-serif';
    var box = document.createElement('div');
    box.style.cssText = 'background:#151a24;color:#fff;padding:24px 28px;border-radius:10px;min-width:340px;box-shadow:0 8px 30px rgba(0,0,0,.5)';
    var label = document.createElement('div');
    label.textContent = title;
    label.style.cssText = 'font-size:18px;margin-bottom:12px';
    var input = document.createElement('input');
    input.type = 'text';
    input.value = value;
    input.maxLength = maxLen;
    input.style.cssText = 'width:100%;box-sizing:border-box;font-size:22px;padding:8px 10px;border-radius:6px;border:1px solid #556;background:#0c0f15;color:#fff';
    var row = document.createElement('div');
    row.style.cssText = 'display:flex;gap:10px;justify-content:flex-end;margin-top:16px';
    function btn(text, bg) {
      var b = document.createElement('button');
      b.textContent = text;
      b.style.cssText = 'font-size:16px;padding:8px 18px;border:0;border-radius:6px;color:#fff;cursor:pointer;background:' + bg;
      return b;
    }
    var cancel = btn('취소', '#4d5466'), ok = btn('확인', '#3878d9');
    var done = false;
    function finish(accepted) {
      if (done) return;
      done = true;
      if (wrap.parentNode) wrap.parentNode.removeChild(wrap);
      SendMessage(go, 'OnPromptResult', id + '|' + (accepted ? 'ok' : 'cancel') + '|' + (accepted ? input.value : ''));
    }
    ok.onclick = function () { finish(true); };
    cancel.onclick = function () { finish(false); };
    input.addEventListener('keydown', function (e) {
      e.stopPropagation();
      if (e.key === 'Enter' && !e.isComposing) finish(true);
      if (e.key === 'Escape') finish(false);
    });
    input.addEventListener('keyup', function (e) { e.stopPropagation(); });
    input.addEventListener('keypress', function (e) { e.stopPropagation(); });
    row.appendChild(cancel); row.appendChild(ok);
    box.appendChild(label); box.appendChild(input); box.appendChild(row);
    wrap.appendChild(box);
    document.body.appendChild(wrap);
    setTimeout(function () { input.focus(); input.select(); }, 0);
  }
});
