# Reality Chess

체력과 공격력이 있는 변형 체스 (Unity 6000.6.4f1, WebGL).
혼자 연습하는 **싱글 모드(AI 상대)**, 같은 화면 2인 대전, 링크로 들어와 각자 PC에서 두는 **온라인 대전 + 랭킹**을 지원합니다.
대전 중에는 **항복**과 **무승부 요청**을 할 수 있습니다.
의도 문서: [docs/intent/realitychess.md](docs/intent/realitychess.md), [docs/intent/online-pvp.md](docs/intent/online-pvp.md), [docs/intent/single-mode-and-game-actions.md](docs/intent/single-mode-and-game-actions.md)

## 여는 방법

1. 이 폴더를 **짧은 경로**에 둡니다 (예: `C:\Projects\RealityChess`).
   윈도우는 경로가 260자를 넘으면 유니티 패키지 캐시가 깨집니다.
2. Unity Hub → Add → 이 폴더 선택 → 6000.6.4f1로 엽니다.
3. `Assets/Scenes/Main.unity`를 열고 ▶ Play.

프리팹·씬이 없으면 상단 메뉴 **RealityChess → 1. 프로젝트 자동 구성**을 누르면 만들어집니다.
(이미 있는 프리팹은 덮어쓰지 않으므로 조정한 수치는 유지됩니다.)

## 수치 조정

`Assets/Prefabs/`의 기물 프리팹(Pawn, Knight, Bishop, Rook, Queen, King)을 선택하면
인스펙터의 **Chess Piece** 컴포넌트에서 `Max Health`, `Attack`을 바로 바꿀 수 있습니다.
코드에서는 `ChessPiece.maxHealth`, `ChessPiece.health`, `ChessPiece.attack`(모두 public)입니다.

| 기물 | 체력 | 공격력 |
|---|---|---|
| 폰 | 2 | 1 |
| 나이트 | 3 | 2 |
| 비숍 | 3 | 2 |
| 룩 | 4 | 3 |
| 퀸 | 5 | 3 |
| 킹 | 6 | 1 |

보드 색, 하이라이트 색, 애니메이션 속도, 싱글 모드 AI의 생각 시간·무승부 수락 기준은 씬의 `GameManager` 오브젝트에서 조정합니다.

## 웹 빌드 / 배포

메뉴 **RealityChess → 2. WebGL 빌드** → `Builds/WebGL` 폴더가 생기고, 온라인 서버용으로 `Server/public`에도 복사됩니다.
- 로컬 확인: `Server` 폴더에서 `npm install` → `npm start` 후 http://localhost:3000
  (온라인 대전까지 됩니다. 창 두 개로 서로 다른 닉네임으로 들어가 보세요.)
- 배포 (온라인 대전 포함): **[docs/online-deploy.md](docs/online-deploy.md)** — GitHub + Render(무료) + Neon(무료 DB).
- 같은 화면 대전만 필요하면 예전처럼 `Builds/WebGL`을 itch.io나 GitHub Pages에 올려도 됩니다
  (그 경우 온라인 대전·랭킹은 서버가 없어 연결되지 않습니다).

## 스크립트 구성

| 파일 | 역할 |
|---|---|
| `Scripts/ChessPiece.cs` | 기물 (체력·공격력, 이동/공격/피격/처치 연출) — 프리팹 루트에 붙음 |
| `Scripts/MoveRules.cs` | 이동·공격 범위 (일반 체스와 동일, 캐슬링·앙파상 없음), 처치/원거리 판정 |
| `Scripts/GameManager.cs` | 보드 생성, 입력, 차례 진행, 프로모션, 승패(킹 체력 0), 모드(싱글·같은 화면·온라인), 항복·무승부 요청 |
| `Scripts/ChessAI.cs` | 싱글 모드 AI ("보통"): 두 수 앞 + 이어지는 처치까지 읽고, 무승부 요청 판단용 형세 계산 |
| `Scripts/UIManager.cs` | 메인 메뉴·대전 모드 선택, 게임 방법, 설정(사운드), HUD(항복·무승부 요청 버튼), 공격 미리보기, 결과 화면 |
| `Scripts/UIManagerOnline.cs` | 온라인 로그인·로비·방 코드 대기, 랭킹, 연결 안내 배너, 확인 창 |
| `Scripts/NetClient.cs` | 온라인 서버 연결 (WebGL: 브라우저 WebSocket, 에디터: .NET), 자동 재연결·재로그인 |
| `Scripts/NetMessages.cs` | 서버와 주고받는 메시지 형식 |
| `Plugins/WebGL/RCWeb.jslib` | 브라우저 WebSocket, 한글 닉네임 입력 상자 |
| `Server/` | 온라인 대전 서버 (Node.js): 게임 파일 제공, 방 코드 대전 중계, 항복·무승부 요청, 계정·전적 저장, `npm test` 자동 테스트 |
| `Scripts/HealthLabel.cs` | 기물 머리 위 체력 표시 |
| `Scripts/SoundManager.cs` | 코드로 합성한 효과음, 볼륨 저장 |
| `Scripts/EndingFX.cs` | 승부 연출 (킹 클로즈업·눈빛·반갈, 기물 사라짐 파티클). 연출 시간·색은 인스펙터에서 조정 |
| `Resources/RealityChess/*.shader` | 연출용 셰이더 (빛 효과, 킹 단면 자르기) |
| `Editor/RealityChessSetup.cs` | 머티리얼·프리팹·씬 자동 생성, WebGL 빌드 메뉴 (빌드를 `Server/public`에도 복사) |

## 폰트

한글 표시용으로 Noto Sans KR(SIL Open Font License 1.1)을 포함했습니다.
WebGL은 PC에 설치된 폰트를 쓰지 못하므로 프로젝트 안에 폰트가 있어야 합니다.
