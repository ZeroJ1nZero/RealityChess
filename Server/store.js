// 계정(닉네임 + PIN)과 전적 저장소.
// DATABASE_URL 이 있으면 PostgreSQL(무료 Neon 등)에, 없으면 data.json 파일에 저장한다.
// 무료 호스팅(Render 등)은 서버가 잠들거나 다시 배포될 때 파일이 지워지므로, 배포할 때는 DATABASE_URL 을 꼭 넣는다.
'use strict';
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');

const RANK_LIMIT = 50;

function normName(name) {
  return String(name || '').normalize('NFC').trim().replace(/\s+/g, ' ');
}
function nameKey(name) {
  return normName(name).toLowerCase();
}
function hashPin(pin, salt) {
  return crypto.scryptSync(String(pin), salt, 32).toString('hex');
}
function samePin(pin, salt, hash) {
  const a = Buffer.from(hashPin(pin, salt), 'hex');
  const b = Buffer.from(hash, 'hex');
  return a.length === b.length && crypto.timingSafeEqual(a, b);
}
function publicUser(u) {
  return { name: u.name, wins: u.wins | 0, losses: u.losses | 0, draws: u.draws | 0 };
}
// 승수가 많은 순, 같으면 패가 적은 순. 같은 성적이면 같은 순위.
function compareRank(a, b) {
  if (b.wins !== a.wins) return b.wins - a.wins;
  if (a.losses !== b.losses) return a.losses - b.losses;
  return a.name.localeCompare(b.name);
}
function aheadOf(a, me) {
  return a.wins > me.wins || (a.wins === me.wins && a.losses < me.losses);
}
function played(u) {
  return (u.wins | 0) + (u.losses | 0) + (u.draws | 0) > 0;
}

// ---------------- 파일 저장소 (로컬 테스트용) ----------------

class FileStore {
  constructor(file) {
    this.file = file;
    this.data = { users: {}, games: [] };
    if (fs.existsSync(file)) this.data = JSON.parse(fs.readFileSync(file, 'utf8'));
    this.queue = Promise.resolve();
  }
  async init() {}
  save() {
    const tmp = this.file + '.tmp';
    fs.writeFileSync(tmp, JSON.stringify(this.data, null, 1));
    fs.renameSync(tmp, this.file);
  }
  async login(name, pin) {
    const k = nameKey(name);
    let u = this.data.users[k];
    if (!u) {
      const salt = crypto.randomBytes(12).toString('hex');
      u = { name: normName(name), salt, hash: hashPin(pin, salt), wins: 0, losses: 0, draws: 0, createdAt: Date.now() };
      this.data.users[k] = u;
      this.save();
      return { ok: true, created: true, user: publicUser(u) };
    }
    if (!samePin(pin, u.salt, u.hash)) return { ok: false };
    return { ok: true, created: false, user: publicUser(u) };
  }
  async getUser(name) {
    const u = this.data.users[nameKey(name)];
    return u ? publicUser(u) : null;
  }
  async recordGame(whiteName, blackName, winner, reason) {
    const w = this.data.users[nameKey(whiteName)];
    const b = this.data.users[nameKey(blackName)];
    if (winner === 'white') { w.wins++; b.losses++; }
    else if (winner === 'black') { b.wins++; w.losses++; }
    else { w.draws++; b.draws++; }
    this.data.games.push({ white: w.name, black: b.name, winner: winner || 'draw', reason, endedAt: Date.now() });
    this.save();
    return { white: publicUser(w), black: publicUser(b) };
  }
  async ranking(myName) {
    const all = Object.values(this.data.users).filter(played).map(publicUser).sort(compareRank);
    const rows = all.slice(0, RANK_LIMIT).map(u => ({ ...u, rank: 1 + all.filter(a => aheadOf(a, u)).length }));
    let me = null;
    if (myName) {
      const u = await this.getUser(myName);
      if (u) me = { ...u, rank: played(u) ? 1 + all.filter(a => aheadOf(a, u)).length : 0 };
    }
    return { rows, total: all.length, me };
  }
}

// ---------------- PostgreSQL 저장소 (배포용) ----------------

class PgStore {
  constructor(url) {
    const { Pool } = require('pg');
    const local = /localhost|127\.0\.0\.1/.test(url);
    // Neon 등은 정식 인증서가 있으므로 인증서까지 확인한다
    this.pool = new Pool({ connectionString: url, ssl: local ? false : true, max: 4 });
  }
  async init() {
    await this.pool.query(`
      CREATE TABLE IF NOT EXISTS rc_users (
        key TEXT PRIMARY KEY,
        name TEXT NOT NULL,
        salt TEXT NOT NULL,
        hash TEXT NOT NULL,
        wins INT NOT NULL DEFAULT 0,
        losses INT NOT NULL DEFAULT 0,
        draws INT NOT NULL DEFAULT 0,
        created_at TIMESTAMPTZ NOT NULL DEFAULT now()
      );
      CREATE TABLE IF NOT EXISTS rc_games (
        id SERIAL PRIMARY KEY,
        white TEXT NOT NULL,
        black TEXT NOT NULL,
        winner TEXT NOT NULL,
        reason TEXT NOT NULL,
        ended_at TIMESTAMPTZ NOT NULL DEFAULT now()
      );`);
  }
  async login(name, pin) {
    const k = nameKey(name);
    const r = await this.pool.query('SELECT * FROM rc_users WHERE key = $1', [k]);
    if (r.rows.length === 0) {
      const salt = crypto.randomBytes(12).toString('hex');
      const ins = await this.pool.query(
        `INSERT INTO rc_users (key, name, salt, hash) VALUES ($1, $2, $3, $4)
         ON CONFLICT (key) DO NOTHING RETURNING *`,
        [k, normName(name), salt, hashPin(pin, salt)]);
      if (ins.rows.length === 0) return this.login(name, pin); // 동시에 같은 닉네임이 만들어진 경우
      return { ok: true, created: true, user: publicUser(ins.rows[0]) };
    }
    const u = r.rows[0];
    if (!samePin(pin, u.salt, u.hash)) return { ok: false };
    return { ok: true, created: false, user: publicUser(u) };
  }
  async getUser(name) {
    const r = await this.pool.query('SELECT * FROM rc_users WHERE key = $1', [nameKey(name)]);
    return r.rows.length ? publicUser(r.rows[0]) : null;
  }
  async recordGame(whiteName, blackName, winner, reason) {
    const client = await this.pool.connect();
    try {
      await client.query('BEGIN');
      const wk = nameKey(whiteName), bk = nameKey(blackName);
      const col = (side) => winner === null ? 'draws' : (winner === side ? 'wins' : 'losses');
      await client.query(`UPDATE rc_users SET ${col('white')} = ${col('white')} + 1 WHERE key = $1`, [wk]);
      await client.query(`UPDATE rc_users SET ${col('black')} = ${col('black')} + 1 WHERE key = $1`, [bk]);
      await client.query('INSERT INTO rc_games (white, black, winner, reason) VALUES ($1, $2, $3, $4)',
        [normName(whiteName), normName(blackName), winner || 'draw', reason]);
      await client.query('COMMIT');
    } catch (e) {
      await client.query('ROLLBACK');
      throw e;
    } finally {
      client.release();
    }
    return { white: await this.getUser(whiteName), black: await this.getUser(blackName) };
  }
  async ranking(myName) {
    const r = await this.pool.query(
      `SELECT name, wins, losses, draws,
              RANK() OVER (ORDER BY wins DESC, losses ASC) AS rank
       FROM rc_users WHERE wins + losses + draws > 0
       ORDER BY wins DESC, losses ASC, name ASC LIMIT $1`, [RANK_LIMIT]);
    const total = (await this.pool.query('SELECT count(*)::int AS n FROM rc_users WHERE wins + losses + draws > 0')).rows[0].n;
    const rows = r.rows.map(x => ({ ...publicUser(x), rank: Number(x.rank) }));
    let me = null;
    if (myName) {
      const u = await this.getUser(myName);
      if (u) {
        let rank = 0;
        if (played(u)) {
          const a = await this.pool.query(
            `SELECT count(*)::int AS n FROM rc_users
             WHERE wins + losses + draws > 0 AND (wins > $1 OR (wins = $1 AND losses < $2))`, [u.wins, u.losses]);
          rank = a.rows[0].n + 1;
        }
        me = { ...u, rank };
      }
    }
    return { rows, total, me };
  }
}

function createStore() {
  if (process.env.DATABASE_URL) {
    console.log('[store] PostgreSQL 사용');
    return new PgStore(process.env.DATABASE_URL);
  }
  const file = process.env.DATA_FILE || path.join(__dirname, 'data.json');
  console.log('[store] 파일 저장소 사용:', file, '(배포 시에는 DATABASE_URL 을 설정하세요)');
  return new FileStore(file);
}

module.exports = { createStore, normName, nameKey };
