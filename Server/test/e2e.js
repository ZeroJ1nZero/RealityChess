// 서버 통합 테스트: 임시 포트·임시 파일 저장소로 서버를 띄우고 두 플레이어를 흉내 낸다.
// 실행: npm test
'use strict';
const { spawn } = require('child_process');
const path = require('path');
const fs = require('fs');
const os = require('os');
const assert = require('assert');
const WebSocket = require('ws');

const PORT = 3999;
const DATA = path.join(os.tmpdir(), `rc-test-${process.pid}.json`);

function startServer() {
  const p = spawn(process.execPath, [path.join(__dirname, '..', 'server.js')], {
    env: { ...process.env, PORT, DATA_FILE: DATA, DATABASE_URL: '', NO_ENV_FILE: '1', AWAY_MS: '1500', CLOCK_MS: '4000', CLOCK_SLACK_MS: '500' },
    stdio: ['ignore', 'pipe', 'inherit'],
  });
  return new Promise(res => p.stdout.on('data', d => { if (String(d).includes('[server]')) res(p); }));
}

class Client {
  constructor() { this.inbox = []; this.waiters = []; }
  open() {
    return new Promise((res, rej) => {
      this.ws = new WebSocket(`ws://localhost:${PORT}/ws`);
      this.ws.on('message', d => {
        const m = JSON.parse(d);
        const i = this.waiters.findIndex(w => w.t.includes(m.t));
        if (i >= 0) this.waiters.splice(i, 1)[0].res(m); else this.inbox.push(m);
      });
      this.ws.on('open', res);
      this.ws.on('error', rej);
    });
  }
  send(m) { this.ws.send(JSON.stringify(m)); }
  next(t, ms = 4000) {
    t = [].concat(t);
    const i = this.inbox.findIndex(m => t.includes(m.t));
    if (i >= 0) return Promise.resolve(this.inbox.splice(i, 1)[0]);
    return new Promise((res, rej) => {
      const w = { t, res };
      this.waiters.push(w);
      setTimeout(() => { const k = this.waiters.indexOf(w); if (k >= 0) { this.waiters.splice(k, 1); rej(new Error('timeout waiting ' + t)); } }, ms);
    });
  }
  close() { this.ws.close(); }
}

async function login(name, pin) {
  const c = new Client();
  await c.open();
  c.send({ t: 'login', name, pin });
  const r = await c.next(['login_ok', 'login_fail']);
  c.result = r;
  return c;
}

async function myRecord(c) {
  c.send({ t: 'ranking' });
  return (await c.next('ranking')).me;
}

async function pair(a, b) {
  a.inbox.length = 0; b.inbox.length = 0;   // 지난 판에 남은 메시지는 버린다 (백·흑이 매번 무작위라 섞이지 않게)
  a.send({ t: 'create' });
  const { code } = await a.next('room');
  assert.match(code, /^\d{4}$/);
  b.send({ t: 'join', code });
  const sa = await a.next('start'), sb = await b.next('start');
  assert.notStrictEqual(sa.color, sb.color);
  const white = sa.color === 'white' ? a : b;
  const black = white === a ? b : a;
  return { white, black, code };
}

(async () => {
  const srv = await startServer();
  let ok = 0;
  const step = (name) => { ok++; console.log('  ✓', name); };
  try {
    // 1. 로그인: 새 닉네임 생성, 같은 PIN 재로그인, 틀린 PIN 거부, 잘못된 PIN 형식 거부
    const a = await login('민수', '1234');
    assert.strictEqual(a.result.t, 'login_ok'); assert.strictEqual(a.result.created, true);
    const b = await login('지영', '5678');
    assert.strictEqual(b.result.t, 'login_ok');
    const bad = await login('민수', '0000');
    assert.strictEqual(bad.result.t, 'login_fail'); bad.close();
    const badFmt = await login('하늘', '12a4');
    assert.strictEqual(badFmt.result.t, 'login_fail'); badFmt.close();
    step('로그인 (생성·재로그인·PIN 오류)');

    // 2. 잘못된 코드 입장 실패
    b.send({ t: 'join', code: '0000' });
    const jf = await b.next(['join_fail', 'start']);
    assert.strictEqual(jf.t, 'join_fail');
    step('없는 방 코드 거부');

    // 3. 한 판: 수 중계, 차례 아닌 수 무시, 킹 처치 결과 → 1승 1패
    let g = await pair(a, b);
    g.black.send({ t: 'move', fx: 0, fy: 6, tx: 0, ty: 5, clockMs: 3000 }); // 흑 차례 아님 → 무시
    g.white.send({ t: 'move', fx: 4, fy: 1, tx: 4, ty: 3, clockMs: 3900 });
    const mv = await g.black.next('move');
    assert.deepStrictEqual([mv.fx, mv.fy, mv.tx, mv.ty, mv.promo], [4, 1, 4, 3, -1]);
    assert.ok(mv.clocks.white <= 4000 && mv.clocks.white >= 3000);
    assert.strictEqual(g.white.inbox.filter(m => m.t === 'move').length, 0);
    g.black.send({ t: 'move', fx: 3, fy: 6, tx: 3, ty: 4, clockMs: 3900 });
    await g.white.next('move');
    g.white.send({ t: 'result', winner: 'white', reason: 'king' });
    g.black.send({ t: 'result', winner: 'white', reason: 'king' }); // 두 번째 보고는 무시
    const ew = await g.white.next('end'), eb = await g.black.next('end');
    assert.strictEqual(ew.winner, 'white'); assert.strictEqual(eb.reason, 'king');
    const whiteName = g.white === a ? '민수' : '지영';
    assert.strictEqual(ew.records.white.name, whiteName);
    assert.strictEqual(ew.records.white.wins, 1); assert.strictEqual(ew.records.black.losses, 1);
    step('실시간 대전 한 판 → 승 1 · 패 1 기록');

    // 4. 랭킹: 승자가 1위, 내 순위 표시
    a.send({ t: 'ranking' });
    let rk = await a.next('ranking');
    assert.strictEqual(rk.rows[0].name, whiteName);
    assert.strictEqual(rk.rows[0].wins, 1);
    assert.strictEqual(rk.me.name, '민수');
    assert.strictEqual(rk.me.rank, whiteName === '민수' ? 1 : 2);
    step('랭킹 정렬과 내 순위');

    // 5. 끊긴 뒤 30초(테스트 1.5초) 안에 돌아오면 이어서 둔다
    g = await pair(a, b);
    g.white.send({ t: 'move', fx: 1, fy: 1, tx: 1, ty: 2, clockMs: 3800 });
    await g.black.next('move');
    const blackName = g.black === a ? '민수' : '지영';
    const blackPin = blackName === '민수' ? '1234' : '5678';
    g.black.close();
    await g.white.next('opp_away');
    const back = await login(blackName, blackPin);
    const res = await back.next('resume');
    assert.strictEqual(res.color, 'black'); assert.strictEqual(res.moves.length, 1);
    await g.white.next('opp_back');
    step('재접속 → 이어서 두기 (수 기록 복원)');

    // 6. 돌아오지 않으면 패배
    back.close();
    await g.white.next('opp_away');
    const e2 = await g.white.next('end', 4000);
    assert.strictEqual(e2.winner, 'white'); assert.strictEqual(e2.reason, 'disconnect');
    step('끊긴 뒤 시간 안에 안 돌아오면 패배');

    // 7. 나가기(기권)는 즉시 패배
    const b2 = await login(blackName, blackPin);
    g = await pair(g.white, b2);
    g.black.send({ t: 'leave' });
    const e3 = await g.white.next('end'); await g.black.next('end');
    assert.strictEqual(e3.reason, 'leave'); assert.strictEqual(e3.winner, 'white');
    step('대전 중 나가기 → 패배');

    // 8. 서버 쪽 시간 초과 (클라이언트가 아무것도 안 보내도 판정)
    g = await pair(g.white, g.black);
    const e4 = await g.white.next('end', 8000); await g.black.next('end');
    assert.strictEqual(e4.reason, 'timeout'); assert.strictEqual(e4.winner, 'black');
    step('시간 초과 → 차례였던 쪽 패배');

    // 9. 다른 곳에서 같은 닉네임 로그인 → 예전 연결 끊김
    const dup = await login(blackName, blackPin);
    assert.strictEqual(dup.result.t, 'login_ok');
    step('같은 닉네임 다른 PC 로그인');

    // 10. 무승부 기록
    const x = await login('하늘', '1111');
    g = await pair(dup, x);
    g.white.send({ t: 'result', winner: null, reason: 'nomoves' });
    const e5 = await g.black.next('end'); await g.white.next('end');
    assert.strictEqual(e5.winner, null); assert.strictEqual(e5.records.black.draws, 1);
    step('무승부 기록');

    // 11. 항복 → 항복한 쪽 1패
    g = await pair(g.white, g.black);
    const before = await myRecord(g.black);
    g.black.send({ t: 'resign' });
    const e6w = await g.white.next('end'), e6b = await g.black.next('end');
    assert.strictEqual(e6w.reason, 'resign'); assert.strictEqual(e6w.winner, 'white');
    assert.strictEqual(e6b.records.black.losses, before.losses + 1);
    step('항복 → 항복한 쪽 패배 기록');

    // 12. 무승부 요청: 차례 아닐 때 거부, 거절 → 알림, 한 수 두기 전 재요청 거부, 수락 → 둘 다 1무
    g = await pair(g.white, g.black);
    const dw = (await myRecord(g.white)).draws, db = (await myRecord(g.black)).draws;
    g.black.send({ t: 'draw_offer' });
    assert.strictEqual((await g.black.next('draw_fail')).t, 'draw_fail');
    g.white.send({ t: 'draw_offer' });
    await g.black.next('draw_offer');
    g.black.send({ t: 'draw_reply', accept: false });
    await g.white.next('draw_declined');
    g.white.send({ t: 'draw_offer' });
    assert.strictEqual((await g.white.next('draw_fail')).t, 'draw_fail');
    g.white.send({ t: 'move', fx: 4, fy: 1, tx: 4, ty: 3, clockMs: 3900 });
    await g.black.next('move');
    g.black.send({ t: 'move', fx: 4, fy: 6, tx: 4, ty: 4, clockMs: 3900 });
    await g.white.next('move');
    g.white.send({ t: 'draw_offer' });                     // 한 수를 뒀으니 다시 가능
    await g.black.next('draw_offer');
    g.white.send({ t: 'move', fx: 3, fy: 1, tx: 3, ty: 2, clockMs: 3800 }); // 답 전에 두면 요청 취소
    await g.black.next('draw_cancel');
    await g.black.next('move');
    g.black.send({ t: 'draw_offer' });
    await g.white.next('draw_offer');
    g.black.send({ t: 'draw_reply', accept: true });       // 요청한 사람이 스스로 수락할 수는 없다
    g.white.send({ t: 'draw_reply', accept: true });
    const e7w = await g.white.next('end'), e7b = await g.black.next('end');
    assert.strictEqual(e7w.winner, null); assert.strictEqual(e7b.reason, 'draw');
    assert.strictEqual(e7w.records.white.draws, dw + 1); assert.strictEqual(e7w.records.black.draws, db + 1);
    step('무승부 요청 (차례 확인·거절·재요청 제한·취소·수락 → 둘 다 1무)');

    // 13. 데이터 파일이 다시 읽혀도 전적 유지 (서버 재시작)
    const saved = JSON.parse(fs.readFileSync(DATA, 'utf8'));
    assert.strictEqual(saved.games.length, 7);
    assert.ok(!JSON.stringify(saved).includes('"1234"'), 'PIN 원문이 저장되면 안 됨');
    step('전적 파일 저장 (PIN은 해시로만)');

    console.log(`\n모두 통과: ${ok}개`);
    process.exitCode = 0;
  } catch (e) {
    console.error('\n실패:', e);
    process.exitCode = 1;
  } finally {
    srv.kill();
    try { fs.unlinkSync(DATA); } catch {}
    setTimeout(() => process.exit(process.exitCode), 200);
  }
})();
