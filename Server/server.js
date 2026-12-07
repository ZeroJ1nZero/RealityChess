// Reality Chess 온라인 대전 서버.
// - 같은 주소에서 WebGL 게임 파일(public/)을 내려주고, /ws 로 실시간 대전을 중계한다.
// - 계정·전적은 store.js (PostgreSQL 또는 파일)에 저장한다.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');

// 내 PC에서 실행할 때: `neon deploy`가 만든 .env.local 의 DATABASE_URL 을 읽는다.
// (Render 같은 배포 서버에는 이 파일이 없고, 대시보드의 환경 변수를 쓴다. 이미 있는 값은 덮어쓰지 않는다.)
const envFile = path.join(__dirname, '.env.local');
if (!process.env.NO_ENV_FILE && fs.existsSync(envFile)) process.loadEnvFile(envFile);

const { WebSocketServer } = require('ws');
const { createStore, normName, nameKey } = require('./store');

const PORT = Number(process.env.PORT) || 3000;
const STATIC_DIR = path.resolve(process.env.STATIC_DIR || path.join(__dirname, 'public'));
const CLOCK_MS = Number(process.env.CLOCK_MS) || 5 * 60 * 1000;                                     // 각자 5분
const AWAY_MS = Number(process.env.AWAY_MS) || 30 * 1000;             // 끊긴 뒤 돌아올 수 있는 시간
const CLOCK_SLACK_MS = Number(process.env.CLOCK_SLACK_MS) || 6000;    // 연출·지연 여유 (서버 쪽 시간 초과 판정용)
const WAITING_ROOM_MS = 30 * 60 * 1000;                               // 아무도 안 들어온 방은 30분 뒤 정리

const store = createStore();

// ---------------- 정적 파일 (WebGL 빌드) ----------------

const TYPES = {
  '.html': 'text/html; charset=utf-8', '.js': 'application/javascript', '.css': 'text/css',
  '.png': 'image/png', '.ico': 'image/x-icon', '.json': 'application/json', '.wasm': 'application/wasm',
  '.unityweb': 'application/octet-stream', '.data': 'application/octet-stream',
};

const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://x');
  if (url.pathname === '/healthz') { res.writeHead(200); res.end('ok'); return; }

  let rel = decodeURIComponent(url.pathname);
  if (rel.endsWith('/')) rel += 'index.html';
  const file = path.join(STATIC_DIR, rel);
  if (!file.startsWith(STATIC_DIR + path.sep)) { res.writeHead(403); res.end(); return; }
  fs.stat(file, (err, st) => {
    if (err || !st.isFile()) {
      res.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
      res.end(rel === '/index.html'
        ? '게임 파일이 없습니다. 유니티에서 RealityChess → 2. WebGL 빌드 를 실행하면 Server/public 에 복사됩니다.'
        : 'not found');
      return;
    }
    const headers = { 'Content-Type': TYPES[path.extname(file)] || 'application/octet-stream', 'Content-Length': st.size };
    headers['Cache-Control'] = path.extname(file) === '.html' ? 'no-cache' : 'public, max-age=300';
    res.writeHead(200, headers);
    fs.createReadStream(file).pipe(res);
  });
});

// ---------------- 대전 상태 ----------------

const conns = new Map();   // 사용자 key -> ws
const rooms = new Map();   // 방 코드 -> room
const userRoom = new Map(); // 사용자 key -> 방 코드

const other = c => (c === 'white' ? 'black' : 'white');

function send(ws, msg) {
  if (ws && ws.readyState === 1) ws.send(JSON.stringify(msg));
}
function sendTo(key, msg) { send(conns.get(key), msg); }

function newCode() {
  for (let i = 0; i < 1000; i++) {
    const code = String(Math.floor(Math.random() * 10000)).padStart(4, '0');
    if (!rooms.has(code)) return code;
  }
  throw new Error('방 코드가 부족합니다');
}

function colorOf(room, key) {
  if (room.keys.white === key) return 'white';
  if (room.keys.black === key) return 'black';
  return null;
}

function clocksNow(room) {
  const c = { ...room.clocks };
  if (room.state === 'playing') c[room.turn] = Math.max(0, c[room.turn] - (Date.now() - room.turnStartedAt));
  return c;
}

function armTurnTimer(room) {
  clearTimeout(room.turnTimer);
  room.turnTimer = setTimeout(() => endGame(room, other(room.turn), 'timeout'), room.clocks[room.turn] + CLOCK_SLACK_MS);
}

function deleteRoom(room) {
  clearTimeout(room.turnTimer);
  clearTimeout(room.waitTimer);
  for (const c of ['white', 'black']) clearTimeout(room.awayTimers[c]);
  rooms.delete(room.code);
  for (const k of [room.host, room.keys.white, room.keys.black])
    if (k && userRoom.get(k) === room.code) userRoom.delete(k);
}

async function endGame(room, winner, reason) {
  if (room.state !== 'playing') return;
  room.state = 'ended';
  deleteRoom(room);
  console.log(`[game ${room.code}] 끝: ${room.names.white} vs ${room.names.black}, 승자=${winner || '무승부'}, 이유=${reason}`);
  let records = null;
  try {
    records = await store.recordGame(room.names.white, room.names.black, winner, reason);
  } catch (e) {
    console.error('[store] 전적 기록 실패', e);
  }
  const msg = { t: 'end', winner, reason, records, saved: !!records };
  sendTo(room.keys.white, msg);
  sendTo(room.keys.black, msg);
}

function startMsg(room, key, resume) {
  return {
    t: resume ? 'resume' : 'start',
    code: room.code,
    color: colorOf(room, key),
    white: room.names.white,
    black: room.names.black,
    clockMs: CLOCK_MS,
    clocks: clocksNow(room),
    turn: room.turn,
    moves: resume ? room.moves : [],
    oppAway: resume ? !conns.has(room.keys[other(colorOf(room, key))]) : false,
    drawOffer: room.drawOffer || '',                        // 답을 기다리는 무승부 요청 (요청한 쪽 색)
    drawBlocked: !!room.drawBlocked[colorOf(room, key)],
  };
}

// ---------------- 메시지 처리 ----------------

const handlers = {
  async login(ws, m) {
    const name = normName(m.name);
    const pin = String(m.pin || '');
    if ([...name].length < 2 || [...name].length > 12) return send(ws, { t: 'login_fail', msg: '닉네임은 2~12자로 정해 주세요.' });
    if (!/^\d{4}$/.test(pin)) return send(ws, { t: 'login_fail', msg: 'PIN은 숫자 4자리입니다.' });

    const r = await store.login(name, pin);
    if (!r.ok) return send(ws, { t: 'login_fail', msg: '이미 있는 닉네임이고 PIN이 맞지 않습니다.' });

    const key = nameKey(name);
    const prev = conns.get(key);
    if (prev && prev !== ws) {           // 다른 창/PC에서 다시 로그인하면 예전 연결은 끊는다
      prev.replaced = true;
      send(prev, { t: 'kicked', msg: '다른 곳에서 같은 닉네임으로 로그인했습니다.' });
      prev.close();
    }
    ws.key = key;
    ws.name = r.user.name;
    conns.set(key, ws);
    send(ws, { t: 'login_ok', created: r.created, user: r.user });

    // 대전 중에 끊겼다가 돌아온 경우: 이어서 둔다
    const room = rooms.get(userRoom.get(key));
    if (room && room.state === 'playing') {
      const color = colorOf(room, key);
      clearTimeout(room.awayTimers[color]);
      room.awayTimers[color] = null;
      send(ws, startMsg(room, key, true));
      sendTo(room.keys[other(color)], { t: 'opp_back' });
    } else if (room && room.state === 'waiting') {
      send(ws, { t: 'room', code: room.code });
    }
  },

  create(ws) {
    if (!ws.key) return;
    const cur = rooms.get(userRoom.get(ws.key));
    if (cur && cur.state === 'playing') return send(ws, { t: 'error', msg: '이미 대전 중입니다.' });
    if (cur) deleteRoom(cur);
    const room = {
      code: newCode(), host: ws.key, hostName: ws.name, state: 'waiting',
      keys: {}, names: {}, moves: [], turn: 'white', clocks: { white: CLOCK_MS, black: CLOCK_MS },
      turnStartedAt: 0, turnTimer: null, awayTimers: { white: null, black: null },
      drawOffer: null,                              // 무승부를 요청한 쪽 ('white' | 'black'), 답을 기다리는 중
      drawBlocked: { white: false, black: false },  // 거절당한 뒤 한 수를 두기 전까지는 다시 요청할 수 없다
    };
    room.waitTimer = setTimeout(() => { if (room.state === 'waiting') deleteRoom(room); }, WAITING_ROOM_MS);
    rooms.set(room.code, room);
    userRoom.set(ws.key, room.code);
    send(ws, { t: 'room', code: room.code });
  },

  cancel(ws) {
    if (!ws.key) return;
    const room = rooms.get(userRoom.get(ws.key));
    if (room && room.state === 'waiting') deleteRoom(room);
  },

  join(ws, m) {
    if (!ws.key) return;
    const code = String(m.code || '').trim();
    const room = rooms.get(code);
    if (!room || room.state !== 'waiting') return send(ws, { t: 'join_fail', msg: '그 코드의 방을 찾을 수 없습니다.' });
    if (room.host === ws.key) return send(ws, { t: 'join_fail', msg: '내가 만든 방에는 들어갈 수 없습니다.' });
    if (!conns.has(room.host)) { deleteRoom(room); return send(ws, { t: 'join_fail', msg: '방을 만든 사람이 나갔습니다.' }); }
    const cur = rooms.get(userRoom.get(ws.key));
    if (cur && cur.state === 'playing') return send(ws, { t: 'join_fail', msg: '이미 대전 중입니다.' });
    if (cur) deleteRoom(cur);

    clearTimeout(room.waitTimer);
    const hostWhite = Math.random() < 0.5;  // 백·흑은 무작위
    room.keys.white = hostWhite ? room.host : ws.key;
    room.keys.black = hostWhite ? ws.key : room.host;
    room.names.white = hostWhite ? room.hostName : ws.name;
    room.names.black = hostWhite ? ws.name : room.hostName;
    room.state = 'playing';
    room.turn = 'white';
    room.turnStartedAt = Date.now();
    userRoom.set(ws.key, room.code);
    armTurnTimer(room);
    console.log(`[game ${room.code}] 시작: 백 ${room.names.white} vs 흑 ${room.names.black}`);
    sendTo(room.keys.white, startMsg(room, room.keys.white, false));
    sendTo(room.keys.black, startMsg(room, room.keys.black, false));
  },

  move(ws, m) {
    const room = rooms.get(userRoom.get(ws.key));
    if (!room || room.state !== 'playing') return;
    const color = colorOf(room, ws.key);
    if (color !== room.turn) return;
    const mv = { fx: m.fx | 0, fy: m.fy | 0, tx: m.tx | 0, ty: m.ty | 0, promo: m.promo == null ? -1 : m.promo | 0 };
    const elapsed = Date.now() - room.turnStartedAt;
    // 시계는 클라이언트가 보낸 값(연출·프로모션 중 멈춘 시간 반영)을 쓰되, 서버가 잰 경과보다 너무 많이 남지는 않게 한다
    const reported = Number.isFinite(m.clockMs) ? m.clockMs : room.clocks[color] - elapsed;
    const floor = room.clocks[color] - elapsed - CLOCK_SLACK_MS;
    room.clocks[color] = Math.max(0, Math.min(room.clocks[color], Math.max(reported, floor)));
    room.moves.push(mv);
    room.drawBlocked[color] = false;
    if (room.drawOffer) {                 // 답을 받기 전에 수를 두면 요청은 취소된다
      room.drawOffer = null;
      sendTo(room.keys[other(color)], { t: 'draw_cancel' });
    }
    room.turn = other(color);
    room.turnStartedAt = Date.now();
    armTurnTimer(room);
    sendTo(room.keys[room.turn], { t: 'move', ...mv, clocks: room.clocks });
  },

  timeout(ws) {
    const room = rooms.get(userRoom.get(ws.key));
    if (!room || room.state !== 'playing') return;
    const color = colorOf(room, ws.key);
    if (color === room.turn) endGame(room, other(color), 'timeout');
  },

  result(ws, m) {
    const room = rooms.get(userRoom.get(ws.key));
    if (!room || room.state !== 'playing') return;
    const winner = m.winner === 'white' || m.winner === 'black' ? m.winner : null;
    const reason = m.reason === 'king' ? 'king' : 'nomoves';
    endGame(room, winner, reason);
  },

  resign(ws) {
    const room = rooms.get(userRoom.get(ws.key));
    if (!room || room.state !== 'playing') return;
    endGame(room, other(colorOf(room, ws.key)), 'resign');
  },

  // 무승부 요청: 자기 차례에만, 거절당한 뒤에는 한 수를 둔 다음에야 다시 할 수 있다
  draw_offer(ws) {
    const room = rooms.get(userRoom.get(ws.key));
    if (!room || room.state !== 'playing') return;
    const color = colorOf(room, ws.key);
    if (color !== room.turn) return send(ws, { t: 'draw_fail', msg: '무승부 요청은 내 차례에만 할 수 있습니다.' });
    if (room.drawOffer) return;
    if (room.drawBlocked[color]) return send(ws, { t: 'draw_fail', msg: '한 수를 둔 다음에 다시 요청할 수 있습니다.' });
    room.drawOffer = color;
    sendTo(room.keys[other(color)], { t: 'draw_offer' });
  },

  draw_reply(ws, m) {
    const room = rooms.get(userRoom.get(ws.key));
    if (!room || room.state !== 'playing' || !room.drawOffer) return;
    const color = colorOf(room, ws.key);
    if (color === room.drawOffer) return;   // 요청한 사람이 스스로 답할 수는 없다
    const offerer = room.drawOffer;
    room.drawOffer = null;
    if (m.accept === true) return endGame(room, null, 'draw');
    room.drawBlocked[offerer] = true;
    sendTo(room.keys[offerer], { t: 'draw_declined' });
  },

  leave(ws) {
    const room = rooms.get(userRoom.get(ws.key));
    if (!room) return;
    if (room.state === 'waiting') deleteRoom(room);
    else if (room.state === 'playing') endGame(room, other(colorOf(room, ws.key)), 'leave');
  },

  async ranking(ws) {
    send(ws, { t: 'ranking', ...(await store.ranking(ws.name)) });
  },

  ping(ws) { send(ws, { t: 'pong' }); },
};

function onClose(ws) {
  if (!ws.key || ws.replaced || conns.get(ws.key) !== ws) return;
  conns.delete(ws.key);
  const room = rooms.get(userRoom.get(ws.key));
  if (!room) return;
  if (room.state === 'waiting') { deleteRoom(room); return; }
  if (room.state !== 'playing') return;
  const color = colorOf(room, ws.key);
  clearTimeout(room.awayTimers[color]);
  room.awayTimers[color] = setTimeout(() => endGame(room, other(color), 'disconnect'), AWAY_MS);
  sendTo(room.keys[other(color)], { t: 'opp_away', seconds: Math.round(AWAY_MS / 1000) });
}

const wss = new WebSocketServer({ server, path: '/ws', maxPayload: 4096 });
wss.on('connection', ws => {
  ws.alive = true;
  ws.on('pong', () => { ws.alive = true; });
  ws.on('message', async data => {
    let m;
    try { m = JSON.parse(data.toString()); } catch { return; }
    const h = m && handlers[m.t];
    if (!h) return;
    try { await h(ws, m); } catch (e) {
      console.error('[ws] 처리 오류', m.t, e);
      send(ws, { t: 'error', msg: '서버 오류가 났습니다. 잠시 후 다시 시도해 주세요.' });
    }
  });
  ws.on('close', () => onClose(ws));
  send(ws, { t: 'hello' });
});

// 응답 없는 연결 정리 (창을 닫지 않고 네트워크만 끊긴 경우)
setInterval(() => {
  for (const ws of wss.clients) {
    if (!ws.alive) { ws.terminate(); continue; }
    ws.alive = false;
    ws.ping();
  }
}, 10000);

store.init().then(() => {
  server.listen(PORT, () => console.log(`[server] http://localhost:${PORT}  (게임 파일: ${STATIC_DIR})`));
}).catch(e => {
  console.error('[store] 초기화 실패', e);
  process.exit(1);
});
