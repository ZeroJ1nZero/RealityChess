# 온라인 대전 배포 안내

의도 문서: [intent/online-pvp.md](intent/online-pvp.md)

친구들이 **링크 하나**로 들어와 대전하려면, 게임 파일과 대전 서버를 인터넷에 올려야 합니다.
전부 무료 서비스이고, 가입과 배포 버튼은 직접 누르셔야 합니다.

| 무엇 | 서비스 (무료) | 하는 일 |
|---|---|---|
| 코드 저장 | GitHub | Render가 여기서 코드를 가져갑니다 |
| 게임 + 대전 서버 | Render (Free 웹 서비스) | 링크로 게임을 열고, 실시간 대전을 중계합니다 |
| 계정·전적 저장 | Neon (Free PostgreSQL) | 닉네임·PIN(암호화)·승패를 보관합니다 |

> 무료 Render 서버는 15분쯤 아무도 접속하지 않으면 잠듭니다. 그 뒤 첫 접속은 깨어나는 데 1분 가까이 걸릴 수 있습니다.
> 게임 화면에 "서버에 연결하는 중…"이 보이면 잠시 기다리면 됩니다.
> Render는 잠들거나 다시 배포될 때 서버 안의 파일을 지우므로, 전적은 반드시 Neon에 저장합니다.

## 0. 게임 빌드 만들기 (코드를 바꿀 때마다)

1. 유니티에서 프로젝트를 열고 메뉴 **RealityChess → 2. WebGL 빌드**를 누릅니다.
2. 빌드가 끝나면 `Builds/WebGL`과 함께 **`Server/public`**에도 복사됩니다. 서버는 이 폴더를 내려줍니다.

## 1. 내 PC에서 먼저 확인하기 (선택)

[Node.js](https://nodejs.org) LTS가 설치되어 있어야 합니다.

```powershell
cd Server
npm install
npm start
```

- 브라우저 창 두 개(하나는 시크릿 창)로 http://localhost:3000 을 열고, 서로 다른 닉네임으로 로그인해 방 코드로 대전해 봅니다.
- 내 PC에서는 전적이 `Server/data.json`에 저장됩니다.
- 유니티 에디터에서 ▶ Play 해도 `ws://localhost:3000/ws`로 접속합니다 (GameManager 오브젝트의 Net Client에서 바꿀 수 있음).
- 서버 자동 테스트: `npm test`

## 2. Neon에 데이터베이스 만들기

1. https://neon.tech 가입 → **Create project** (지역은 가까운 곳, 예: Asia Pacific (Singapore)).
2. 만들어지면 **Connection string**을 복사합니다. `postgresql://...neon.tech/neondb?sslmode=require` 모양입니다.
   (표는 서버가 처음 켜질 때 저절로 만듭니다.)

## 3. GitHub에 올리기

1. https://github.com 에서 새 저장소(Private도 됨)를 만듭니다.
2. 이 프로젝트 폴더를 그 저장소에 올립니다 (GitHub Desktop을 쓰면 편합니다).
   - `Server/public`(게임 빌드)은 꼭 같이 올라가야 합니다.
   - `Library`, `Builds`, `Server/node_modules`, `Server/data.json`은 `.gitignore`로 빠집니다.

## 4. Render에 배포하기

1. https://render.com 가입 (GitHub 계정으로 로그인하면 편합니다).
2. **New → Blueprint** → 3번의 저장소를 고릅니다. 저장소에 있는 `render.yaml`을 읽어 설정이 채워집니다.
   - Blueprint 대신 **New → Web Service**로 만들 때는: Root Directory `Server`, Build Command `npm install`,
     Start Command `npm start`, Instance Type **Free**.
3. 환경 변수 **`DATABASE_URL`**에 2번에서 복사한 Neon 연결 문자열을 붙여 넣습니다.
4. **Deploy** → 몇 분 뒤 `https://realitychess-xxxx.onrender.com` 같은 주소가 생깁니다. **이 주소가 친구들에게 보낼 링크**입니다.
5. 로그(Logs)에 `[store] PostgreSQL 사용`이 보이면 전적이 Neon에 저장되고 있는 것입니다.

코드를 고친 뒤에는 0번(빌드) → GitHub에 다시 올리기만 하면 Render가 저절로 다시 배포합니다.

## 완료 확인 (의도 문서의 완료 기준)

1. 서로 다른 두 PC에서 링크를 엽니다.
2. 각자 **온라인 대전**에서 다른 닉네임 + PIN으로 로그인합니다.
3. 한 사람이 **방 만들기** → 나온 4자리 코드를 다른 사람이 입력해 **입장**합니다.
4. 한 판을 끝까지 둡니다 (킹 처치나 시간 초과).
5. 결과 화면에 "내 전적: 1승 0패 0무" / "0승 1패 0무"가 보이고, 메인 메뉴 **랭킹**에 두 사람이 순서대로 나오면 성공입니다.

## 문제가 생기면

| 증상 | 확인할 것 |
|---|---|
| 링크를 열면 "게임 파일이 없습니다" | 0번 빌드를 한 뒤 `Server/public`을 GitHub에 올렸는지 |
| 계속 "서버에 연결하는 중…" | Render 대시보드에서 서비스가 Live인지, 로그에 오류가 없는지 |
| 서버를 다시 켜면 전적이 사라짐 | Render 환경 변수 `DATABASE_URL`이 들어갔는지 (로그에 `파일 저장소 사용`이 보이면 빠진 것) |
| "이미 있는 닉네임이고 PIN이 맞지 않습니다" | 다른 사람이 이미 쓰는 닉네임입니다. 다른 닉네임을 쓰세요. |
