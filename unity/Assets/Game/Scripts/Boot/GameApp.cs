using System;
using Game.Foundation.Save;
using Game.Foundation.Time;
using Game.Unity.Screens;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.Unity.Boot
{
    /// <summary>
    /// 게임 시작점이자 조립 지점 (Boot 씬에 하나). 데이터·세이브·서비스를 준비하고(<see cref="GameContext"/>), 화면을 바꿔 끼운다.
    /// 화면은 지금 코드로 만든 uGUI다 (뼈대 단계). Boot 씬은 메뉴 Game ▸ Setup Boot Scene으로 만든다.
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        public const float ReferenceWidth = 1080f;
        public const float ReferenceHeight = 1920f;

        public GameContext Context { get; private set; }

        private RectTransform _screenRoot;
        private Image _backdrop;
        private GameScreen _current;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            // URP 렌더링 디버거 끔: 개발 빌드에서 세 손가락 두 번 누름(전투 중 확대 · 축소하다)으로 왼쪽에 영어 'Lighting' 창이 열리고 매 프레임 그려 전투가 끊겼음 (2026-12-04 사용자 영상)
            UnityEngine.Rendering.DebugManager.instance.enableRuntimeUI = false;
            BuildCanvas();
            Boot();
        }

        /// <summary>데이터·세이브·서비스를 다시 준비하고 시작 순서부터 (설정 화면에서 서버 연결을 바꾼 뒤).</summary>
        public void Reboot() => Boot();

        private void Boot()
        {
            try
            {
                var store = new FileSaveStore(Application.persistentDataPath);
                // 화면 스타일 (UI 1단계 임시): 개발 빌드는 설정에서 고른 것, 아니면 데이터의 기본
                UiStyle.Apply(GameDataPaths.Data(), Debug.isDebugBuild && store.Exists(UiStyle.OverrideKey) ? store.Read(UiStyle.OverrideKey) : null);
                UiKit.Load(GameDataPaths.Data()); // 부품 꾸미기 목록 + 개발 값 (ui-kit.md)
                ApplyBackdrop();
                // 다시 시작 (계정 바꿈)이면 화면들이 들고 있던 앞 계정의 것을 잊는다 (2026-12-06 검토 7-24)
                Game.Unity.Screens.TerritoryTabView.ForgetAccount();
                Game.Unity.Screens.AllianceScreen.ForgetAccount();
                Game.Unity.Screens.TerritorySortieScreen.ForgetAccount();
                Game.Unity.Screens.AttendanceScreen.ForgetAccount();
                Game.Unity.Screens.FormationTabView.ForgetAccount();
                Context = GameContext.Create(
                    GameDataPaths.Data(),
                    GameDataPaths.Config(),
                    store,
                    new SystemTimeProvider(),
                    GameDataPaths.ServiceConfigFile,
                    url => new Game.Unity.Online.UnityWebTransport(this, url),
                    () => new Game.Unity.Online.UnityLocationService(this),
                    this);
                Game.Unity.UI.Sfx.Init(gameObject); // 임시 합성 효과음
                Context.ApplyVolumes(); // 설정의 배경음 · 효과음 (15)
                Context.Reverted += r => OnReverted(r);
                if (Context.Online is Game.Online.HttpOnlineService http) http.Blocked += OnBlocked; // 관리자가 막은 계정 (R-201)
                Context.DeletionCancelled += () =>
                {
                    if (_screenRoot != null) Ui.Confirm(_screenRoot, Context.T("ui.settings.deleteCancelled.title"), Context.T("ui.settings.deleteCancelled.body"), Context.T("ui.common.ok"), () => { });
                };
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Show(new ErrorScreen("데이터를 불러오지 못했습니다.\n" + e.Message));
                return;
            }
            NextStartup(null);
        }

        /// <summary>막힌 계정 안내 (R-201). 여러 요청이 함께 거절되어도 한 번만.</summary>
        private void OnBlocked(Game.Online.BlockedResponse r)
        {
            if (_current is Game.Unity.Screens.BlockedScreen) return;
            Toast.CloseError(); // 같은 요청의 실패 팝업이 안내를 가리지 않게
            Show(new Game.Unity.Screens.BlockedScreen(r));
        }

        /// <summary>
        /// 앱 시작 순서의 다음 화면 (startup.md, data Ui/startup.json): 스플래시 → (버전 확인) → 로그인 → 약관 → 타이틀.
        /// 지금 단계를 마친 화면이 부른다. 로그인 단계를 건너뛰면(전에 쓴 수단) 자동으로 로그인한다.
        /// </summary>
        public void NextStartup(string finished)
        {
            var ctx = Context;
            string step = ctx.Startup.Next(finished, ctx.StartupRecord, ctx.OnlineEnabled); // 서버가 켜져 있으면 버전 · 점검 확인 (R-118)
            // 실패한 뒤에는 다시 하지 않는다 — 구글 계정 창을 취소했는데 다음 단계에서 또 뜨지 않게. 다시 하기는 타이틀의 [다시 로그인] (검토 7-39)
            if (step != Game.Flow.StartupSteps.SignIn && ctx.StartupRecord.SignInMethod != null && !ctx.Auth.IsSignedIn && !ctx.SignInFailed)
                ctx.AutoSignIn(ctx.StartupRecord.SignInMethod); // 타이틀의 서버 동기화는 이것이 끝난 뒤 (StartSync가 기다림)
            switch (step)
            {
                case Game.Flow.StartupSteps.Splash: Show(new SplashScreen()); break;
                case Game.Flow.StartupSteps.VersionCheck: CheckStatus(step); break;
                case Game.Flow.StartupSteps.SignIn: Show(new SignInScreen()); break;
                case Game.Flow.StartupSteps.Terms: Show(new TermsScreen()); break;
                default: Show(new TitleScreen()); break;
            }
        }

        /// <summary>
        /// 버전 · 점검 확인 (R-118, startup.md 1장): 서버 GET /v1/status → AppStatus.Evaluate. 업데이트 필요 · 점검이면 안내 화면,
        /// 새 버전만 있으면 안내 뒤 계속, 아니면 바로 다음. 서버가 없거나 5초 안에 답이 없으면 그대로 시작 (꺼도 게임이 돌아야 함).
        /// </summary>
        private void CheckStatus(string step)
        {
            var ctx = Context;
            bool done = false;
            void Go(Game.Online.ServerStatusResponse s)
            {
                if (done) return;
                done = true;
                long now = s != null && s.NowUnixSeconds > 0 ? s.NowUnixSeconds : ctx.Clock.UtcNow.ToUnixTimeSeconds();
                var r = Game.Flow.AppStatus.Evaluate(s, Application.version, now);
                if (r.UpdateRequired || r.Maintenance || r.UpdateAvailable) Show(new Game.Unity.Screens.AppStatusScreen(r, step));
                else NextStartup(step);
            }
            if (!ctx.OnlineEnabled) { Go(null); return; }
            ctx.Online.GetContent(c => ctx.Content = c); // 운영 켜고 끄기 (R-122), 답이 없으면 데이터 그대로
            StartCoroutine(StatusTimeout(() => Go(null)));
            ctx.Online.GetStatus(Go);
        }

        private static System.Collections.IEnumerator StatusTimeout(Action timeout)
        {
            yield return new WaitForSecondsRealtime(5f);
            timeout();
        }

        private void OnApplicationPause(bool paused) => ForwardPause(paused);
        private void OnApplicationQuit() => ForwardPause(true);

        private void ForwardPause(bool paused)
        {
            // 뒤로 갈 때 · 끌 때 플레이 시간을 적는다: 예전에는 30초마다만 적어 나갈 때마다 최대 30초가 사라졌다 (2026-12-06 검토 7-40)
            if (paused) { try { Context?.AddPlayTime(0f, flush: true); } catch (Exception e) { Debug.LogException(e); } }
            FitScaler();
            if (_current == null) return;
            try { _current.OnAppPause(paused); } catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>타이틀 다음: 하다 만 전투가 있으면 이어하기 물음, 없으면 메인 (R-55).</summary>
        public void EnterGame()
        {
            if (Context.SuspendedBattle != null) Show(new ResumeBattleScreen());
            else ShowMain();
        }

        private void Update()
        {
            if (_current == null) return;
            Context?.AddPlayTime(Time.unscaledDeltaTime);
            Game.Unity.UI.GeneralPortraits.Pump(); // 줄 선 3D 초상을 프레임마다 몇 장씩
            var kb = UnityEngine.InputSystem.Keyboard.current; // 안드로이드 뒤로 키 = Escape
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !Game.Unity.UI.Loading.Busy) HandleBack(); // 로딩 중엔 뒤로 키 무시 (2026-11-28 사용자)
            try { _current.Tick(Time.unscaledDeltaTime); }
            catch (Exception e)
            {
                Debug.LogException(e);
                Show(new ErrorScreen("화면 처리 중 오류가 났습니다.\n" + e.Message));
            }
        }

        /// <summary>
        /// 뒤로 키에 닫는 판 (이름): 작은 메뉴 · 말풍선, 확인 창, 아래에서 올라오는 판, 삭제 확인, 공용 작업 창 (보충 · 치료 …), 모집 확률, 전군 충원, 처음 안내.
        /// 2026-12-08 (검토 7-22): 작업 창 · 확률 · 충원 · 안내가 빠져 있어, 그 판을 연 채 뒤로 키를 누르면 판은 그대로이고 화면만 메인으로 바뀌었다. 만드는 코드가 없던 CondDim은 뺌.
        /// </summary>
        private static readonly string[] Overlays = { "Popover", "ConfirmDim", "SheetDim", "DeleteDim", "ActionDim", "RatesDim", "RatesList", Game.Unity.UI.GachaReveal.LayerName, "RefillDim", GuideName, "QuitDim" };
        private const string GuideName = "Guide";

        /// <summary>
        /// 안드로이드 뒤로 키: 열린 판(가장 나중 것)을 닫고, 없으면 화면이 처리(OnBack), 화면이 처리하지 않으면 종료 확인 창.
        /// </summary>
        private void HandleBack()
        {
            if (CloseTopOverlay()) return;
            bool handled;
            try { handled = _current.OnBack(); }
            catch (Exception e) { Debug.LogException(e); handled = false; }
            if (!handled) ConfirmQuit();
        }

        private bool CloseTopOverlay()
        {
            Transform top = null;
            foreach (var t in _screenRoot.GetComponentsInChildren<Transform>(false))
                if (System.Array.IndexOf(Overlays, t.name) >= 0) top = t; // 깊이 우선 순서라 마지막 = 가장 나중에 연 판
            // 서버 오류 창 ([확인] 창)은 화면 위 층 (Toasts)에 있어 아래에서 찾지 못한다: 가장 위이므로 먼저
            if (Game.Unity.UI.Toast.CloseError()) return true;
            if (top == null) return false;
            if (top.name == GuideName)
            {
                // 처음 안내는 지우지 않고 [다음] · [닫기]를 누른 것으로: 지우기만 하면 "본 안내" 기록 · 닫힌 뒤 일 (전투 시작 등)이 빠진다
                var next = top.GetComponentInChildren<UnityEngine.UI.Button>();
                if (next != null) next.onClick.Invoke();
                return true;
            }
            var reveal = top.GetComponent<Game.Unity.UI.GachaReveal>();
            if (reveal != null) { reveal.Back(); return true; } // 모집 결과: 먼저 모두 열고, 다 열렸으면 닫기
            if (top.name == "SheetDim") Game.Unity.Screens.TerritoryTabView.ForgetSheet(); // 뒤로 키로 닫은 깃발 판이 다음 지도 다시 그리기에 다시 열리지 않게
            Destroy(top.gameObject);
            return true;
        }

        /// <summary>종료 확인 창: [취소] [종료]. 열려 있는데 다시 뒤로 키면 닫는다.</summary>
        private void ConfirmQuit()
        {
            var ctx = Context;
            string T(string k) => ctx != null ? ctx.T(k) : k;
            var box = Ui.Confirm(_screenRoot, T("ui.quit.title"), T("ui.quit.body"), T("ui.quit.yes"), () =>
            {
                Application.Quit();
            }, (T("ui.common.cancel"), () => { }));
            box.parent.name = "QuitDim";
        }

        /// <summary>
        /// 서버가 행동을 받지 않아 서버 세이브로 되돌렸을 때 (2026-11-15: 훈련이 "라디오 버튼"처럼 하나만 남던 것):
        /// 메인 화면이면 되돌린 세이브로 다시 그리고, 확인 창으로 알린다.
        /// </summary>
        private void OnReverted(Game.Flow.SyncResult r)
        {
            if (_current is Game.Unity.Screens.MainScreen) Show(_current);
            if (_screenRoot != null) Ui.Confirm(_screenRoot, Context.T("ui.sync.reverted.title"), Context.T("ui.sync.reverted.body") + (r?.RejectReason != null ? "\n\n(" + r.RejectReason + ")" : ""), Context.T("ui.common.ok"), () => { });
        }

        /// <summary>지금 화면을 닫고 새 화면을 연다.</summary>
        public void Show(GameScreen screen)
        {
            if (_current != null)
            {
                try { _current.Close(); } catch (Exception e) { Debug.LogException(e); }
            }
            SetBackdrop(true);
            Ui.Clear(_screenRoot);
            var root = Ui.Panel(_screenRoot, screen.GetType().Name);
            _current = screen;
            screen.Attach(this, root);
            try { screen.Build(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (!(screen is ErrorScreen)) Show(new ErrorScreen("화면을 만들지 못했습니다.\n" + e.Message));
            }
        }

        /// <summary>화면 전체 배경. 3D 전장처럼 카메라 화면을 보여줄 때 끈다 (화면을 닫을 때 다시 켠다).</summary>
        public void SetBackdrop(bool on)
        {
            if (_backdrop == null) return;
            _backdrop.enabled = on;
            var kit = _backdrop.transform.Find("KitBg"); // 부품 꾸미기 바탕 그림도 (전투 화면에서 끔)
            if (kit != null) kit.gameObject.SetActive(on);
        }

        /// <summary>화면 바탕: 스타일 색 (한지 무늬) 위에 부품 꾸미기 bg.page. 꾸미기 화면에서 값을 바꾸면 다시 부른다.</summary>
        public void ApplyBackdrop()
        {
            if (_backdrop == null) return;
            _backdrop.color = Palette.Background;
            _backdrop.sprite = null;
            _backdrop.type = Image.Type.Simple;
            if (UiStyle.Paper) { _backdrop.sprite = UiArt.Paper; _backdrop.type = Image.Type.Tiled; } // 한지 바탕
            UiKit.Backdrop((RectTransform)_backdrop.transform, "bg.page", Palette.Background);
        }

        /// <summary>지금 화면의 뿌리 (확인 창 같은 겹침을 올릴 곳).</summary>
        public RectTransform CurrentRoot => _screenRoot;

        /// <summary>개발용: 주요 화면을 차례로 열어 PNG로 저장한다 (<see cref="ScreenTour"/>).</summary>
        public ScreenTour StartScreenTour(string folder)
        {
            var tour = new ScreenTour(this, folder);
            StartCoroutine(tour.Run());
            return tour;
        }

        public void ShowTitle() => Show(new TitleScreen());
        public void ShowMain(string tabId = null) => Show(new MainScreen(tabId));

        private CanvasScaler _scaler;
        private Vector2 _scaledFor;

        /// <summary>
        /// 화면 비율에 맞춰 캔버스 기준을 고른다: 1080×1920보다 세로로 긴 폰(대부분)은 너비를 맞춰 캔버스 너비가 늘 1080 (오른쪽이 잘리지 않게, 폰 캡처 2026-11-15),
        /// 더 넓은 화면(태블릿 등)은 높이를 맞춘다. 화면 크기가 바뀌면 다시.
        /// </summary>
        private void FitScaler()
        {
            if (_scaler == null) return;
            var size = new Vector2(Screen.width, Screen.height);
            if (size == _scaledFor) return;
            _scaledFor = size;
            float aspect = size.y > 0 ? size.x / size.y : ReferenceWidth / ReferenceHeight;
            _scaler.matchWidthOrHeight = aspect <= ReferenceWidth / ReferenceHeight ? 0f : 1f;
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            canvasGo.layer = 5;
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler = scaler;
            FitScaler();
            canvasGo.AddComponent<GraphicRaycaster>();

            var bg = Ui.Panel(canvasGo.transform, "Background", Palette.Background);
            _backdrop = bg.GetComponent<Image>();
            _backdrop.raycastTarget = false;
            var safe = Ui.Panel(canvasGo.transform, "SafeArea");
            safe.gameObject.AddComponent<SafeAreaFitter>();
            _screenRoot = safe;
            Toast.Attach(canvasGo.transform); // 공통 결과 알림 (2026-11-20): 화면 위, 화면이 바뀌어도 남음
            Loading.Attach(canvasGo.transform); // 공통 로딩 표시 (H5): 화면 위, 화면이 바뀌어도 남음 (토스트보다 위)

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.transform.SetParent(transform, false);
                es.AddComponent<EventSystem>();
                var input = es.AddComponent<InputSystemUIInputModule>();
                input.AssignDefaultActions();
            }
            // 끌기로 보는 거리 = 손가락 약 2mm (2026-12-06 사용자: 내 깃발 판의 [−]이 눌렸다 안 눌렸다 함).
            // 기본 10px은 고해상도 폰에서 0.6mm라, 스크롤 줄(부대 카드 가로 줄 등) 안의 단추를 누를 때 손가락이 조금만 움직여도 끌기가 되어 누름이 없어졌다
            var evs = FindAnyObjectByType<EventSystem>();
            if (evs != null) evs.pixelDragThreshold = Mathf.Max(10, Mathf.RoundToInt((Screen.dpi > 0 ? Screen.dpi : 320f) * 0.08f));
        }
    }
}
