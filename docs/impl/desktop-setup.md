# 새 데스크탑 설치 (데탑이2)

기준: 2026-12-26 데탑이1 컴퓨터에서 확인한 값, main a50329c.
같은 날 데탑이2에 설치하며 다른 점을 고쳤다.

## 1. 사용자가 직접 하는 것
- GitHub, Unity 로그인과 약관 동의, Unity Personal 라이선스 활성화
- 예전 컴퓨터에서 USB로 옮기기 (저장소나 채팅에 올리지 않는다)
  - `.android\debug.keystore` → `C:\Users\<계정>\.android\debug.keystore`
  - Claude 기억 폴더 → `C:\Users\<계정>\.claude\projects\<저장소 경로 이름>\memory`
    (데탑이1은 `D--my-unity-proj-my-project-sample`, 데탑이2는 `C--my-unity-proj-my-project-sample`)

debug.keystore는 Unity 첫 빌드 전에 넣는다. 없으면 Unity가 새 키를 만든다.
그러면 Firebase에 등록된 SHA-1과 달라 구글 로그인이 실패하고, 폰의 기존 앱 위에
설치되지 않는다. 이미 새 키가 생겼으면 지우지 말고 이름을 바꿔 둔 뒤 옮겨 온다.

## 2. 프로그램 (PowerShell, winget)
    winget install -e --id Git.Git
    winget install -e --id GitHub.cli
    winget install -e --id Microsoft.DotNet.SDK.8
    winget install -e --id Microsoft.DotNet.SDK.10
    winget install -e --id OpenJS.NodeJS.LTS
    winget install -e --id Python.Python.3.13
    winget install -e --id Unity.UnityHub

- 테스트는 net8.0이라 .NET 8이 꼭 필요하다. 데탑이1은 SDK 10.0.403과 8.0 런타임을 쓴다.
- Python 3은 tools/unity_meta.py(.meta 만들기), Node는 tools/*.js에 쓴다.
- Android Studio와 Java는 따로 필요 없다. Unity 모듈에 들어 있다.
- 설치 뒤 터미널을 새로 열어야 명령이 잡힌다.
- 그래픽 드라이버를 확인한다. 장치 이름이 "Microsoft 기본 디스플레이 어댑터"면 드라이버가 없는 것이니
  제조사 공식 사이트에서 받아 설치한다 (데탑이2는 Intel UHD 620, 31.0.101.2146).

## 3. 저장소
경로는 데탑이1이 D:\my_unity_proj\my-project-sample, 데탑이2가 C:\my_unity_proj\my-project-sample이다
(데탑이2에는 D 드라이브가 없다). Claude 기억 폴더 이름이 이 경로에서 정해진다.
다른 컴퓨터에 D 드라이브가 없으면 사용자에게 묻고, 기억 폴더 이름도 새 경로에 맞춘다.

    git config --global core.longpaths true
    git lfs install
    gh auth login
    git clone https://github.com/kimhanggyun/my-project-sample.git <저장소 경로>

- 커밋 이름과 이메일은 사용자에게 묻고 설정한다 (공개 저장소에 남는다).
- 그림이 글자 몇 줄짜리 파일로 보이면 git lfs pull.

## 4. Unity 6000.3.28f1 (changeset 8f082d2fe476)
버전이 정확히 같아야 한다. 다른 버전으로 열거나 업그레이드하지 않는다.

- Hub에서 설치: 먼저 Hub에 로그인한 뒤, 브라우저 주소창에 unityhub://6000.3.28f1/8f082d2fe476
  (로그인 전에 열면 설치가 취소된다)
- Hub 첫 실행 안내가 최신 버전을 설치할 수 있다. 6000.3.28f1이 아니면 취소하거나 제거한다.
- 모듈: Android Build Support, Android SDK & NDK Tools, OpenJDK,
  Visual Studio Community, 한국어(선택)
- Hub에서 저장소의 unity 폴더를 연다. 첫 실행은 Library를 새로 만들어 오래 걸린다.
- Edit ▸ Preferences ▸ External Tools에서 Visual Studio를 고르고
  [Regenerate project files]. 이때 생기는 unity/*.csproj로 dotnet build를 한다 (Git 제외).
- Game 창을 폰 크기로 맞춘다. 새로 설치하면 Free Aspect라 화면이 옆으로 늘어나 보인다.
  해상도 목록 ▸ [+] ▸ Fixed Resolution 1080 × 2316 (Galaxy S22 Ultra, adb shell wm size로 확인)을 추가해 고르고,
  Scale을 맨 왼쪽으로 옮긴다. 이 설정은 컴퓨터마다 따로 저장된다 (Git 제외).
- Unity가 스스로 바꾸는 파일은 커밋하지 않는다: GameLit.mat, GameUnlit.mat,
  Mobile_RPAsset.asset, ProjectSettings.asset, Assets/Resources.meta, Assets/_Recovery.
- 입력 방식(activeInputHandler)은 저장소 값이 2(둘 다), 데탑이1 로컬은 1(새 방식만)이다.
  위치 확인이 예전 Input 클래스를 쓰므로, 바꾸라는 창이 뜨면 먼저 사용자에게 알린다.
  값이 2여도 Android 빌드는 된다 (경고만 나온다).

## 5. 확인
    dotnet test tests/Game.Tests
    dotnet test tests/Game.Server.Tests
    dotnet build unity/Game.Unity.csproj -v q

- 기준: Game.Tests 통과 406 · 건너뜀 6 (약 2분 20초), Game.Server.Tests 통과 66 · 건너뜀 7.
- 패키지를 못 찾으면 dotnet restore --source https://api.nuget.org/v3/index.json
- Unity Test Runner ▸ EditMode에서 GameCoreSmokeTests를 돌린다.
- Boot 씬을 재생해 첫 화면이 뜨는지 본다.

## 6. 폰
- 폰에서 USB 디버깅을 켜고 새 컴퓨터를 허용한다.
- adb 위치: `<Unity 설치 폴더>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools`
  (PATH에 넣는다). adb devices로 확인한다.
- Android 빌드: **Development Build**, IL2CPP, ARM64, 앱 id net.itgold.unitygame1.
  Development Build가 아니면 출시용 설정(config/services.production.json)을 읽어 다르게 동작한다.
  data/와 config/는 빌드 직전에 저절로 복사된다.
- 첫 빌드는 기존 앱을 지우지 말고 덮어 설치한다. 서명이 다르다고 나오면 멈추고
  debug.keystore부터 확인한다.
- 구글 로그인이 되면 설치 끝이다.

## 7. 일하는 방식
CLAUDE.md, docs/collab.md, docs/dev-rules.md, docs/worklog.md를 읽는다. 그 밖에:

- 데스크탑 두 대가 함께 작업하는 규칙을 먼저 읽는다: [collab.md 9장](../collab.md#9-데스크탑-두-대-2026-12-26-사용자-결정)
- 답과 화면 문구는 한국어. 게임 화면에 한자를 쓰지 않는다.
- 개발 단계라 되돌릴 수 있는 것은 스스로 정한다. 되돌리기 어렵거나 돈, 계정,
  정책에 관한 것만 묻는다.
- "시안"이라고 하면 그림부터 보여 주고, 합의한 뒤 구현한다.
- "더 모아서"는 고칠 것을 모아 두라는 뜻, "진행해"는 한 번에 구현하라는 뜻이다.
- "지금 화면 확인"은 adb로 폰 화면을 한 장 찍어 보라는 뜻이다. 폰을 누르지는 않는다.
- 커밋, 푸시, PR, 머지는 "PR·머지"라고 할 때만 한다. 검사 통과 → 스쿼시 머지 →
  main의 core-tests, server-image, deploy-cloudrun 확인까지. 강제 푸시는 하지 않는다.
- main에 합치면 서버, 규칙, 데이터 변경은 바로 배포된다.
- 규칙을 바꾸면 설계 문서, verification.md, 테스트를 같은 변경에서 고친다.
- 공격 전 화면에 상대 정보를 보이지 않는다 ("?").
- 서버가 거절하거나 연결이 안 되면 [확인] 팝업, 성공은 토스트로 알린다.
- 자원은 아이콘 + 값, 큰 수는 K/M으로 쓴다. 한 화면에서 정한 표시 규칙은
  같은 종류의 화면에 모두 적용하되, 기능은 시키지 않은 화면에 넣지 않는다.
- 시키지 않은 수치 조정이나 측정은 하지 않는다.
- 옮겨 온 기억은 쓴 날의 사실이다. 할 일을 제안하기 전에 worklog와 코드로 확인한다.

## 8. 지금 상태
- 최근 머지: #380(출석 도장판, 쿠폰, 마스터 탭), #381(꾸미기는 병종마다 따로),
  #382(장수 이탈 · 쓰러짐 표시), #383(창끝이 보이는 병종 그림).
- 이 네 PR에서 폰 확인을 마쳤다는 기록이 없는 것이 많다. 사용자에게 물어본다.
- 11월에 연 PR #300은 아직 열려 있다. 사용자가 말하기 전에는 건드리지 않는다.
- 예전 컴퓨터에만 있는 진행 중 작업은 없다.
