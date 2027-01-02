using System;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Save;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Economy;
using Game.Flow;
using Game.Foundation.Save;
using Game.Foundation.Time;
using Game.Online;
using Game.Services;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Game.Unity.Boot
{
    /// <summary>
    /// 조립 지점(composition root)이 만든 것들을 화면에 넘기는 묶음. 화면은 규칙을 직접 계산하지 않고 여기의 규칙 객체를 부른다.
    /// 엔진 쪽에서 만드는 것: 데이터 소스, 세이브 저장소(기기 폴더), 시간, 외부 서비스 구현.
    /// </summary>
    public sealed class GameContext
    {
        public const string ThemeId = "ancientwar";

        public DefinitionSet Defs { get; private set; }
        public IDataSource Data { get; private set; }
        public ITimeProvider Time { get; private set; }
        public StoryFlow Flow { get; private set; }
        public CampaignSaveService Saves { get; private set; }
        public CampaignState State { get; private set; }
        /// <summary>메인 화면 하단 탭 (Ui/mainTabs.json).</summary>
        public IReadOnlyList<MainTabEntry> MainTabs { get; private set; }

        private Game.Campaign.Roster.FormationEditor _formation;
        /// <summary>편성 탭에서 고친 상황 (null = 기본 편성).</summary>
        public string FormationSituation { get; private set; }
        /// <summary>편성 편집 중인 사본 (화면을 오가도 유지). 저장·되돌리기 전까지 출진에는 저장된 편성이 쓰인다.</summary>
        public Game.Campaign.Roster.FormationEditor Formation => _formation ?? (_formation = new Game.Campaign.Roster.FormationEditor(Defs, State, FormationSituation));
        public void DiscardFormationDraft() => _formation = null;

        /// <summary>편성 탭의 상황 바꾸기 (고치던 사본은 버린다).</summary>
        public void SelectFormationSituation(string situation)
        {
            FormationSituation = situation;
            _formation = null;
        }

        public IAuthService Auth { get; private set; }
        private ServiceRegistry _services;
        private ServiceConfig _serviceConfig;
        /// <summary>앱 시작 순서 (Ui/startup.json)와 기기에 남긴 시작 기록 (약관 판·로그인 수단).</summary>
        public StartupFlow Startup { get; private set; }
        public StartupRecord StartupRecord { get; private set; } = new StartupRecord();
        public IStoreService Store { get; private set; }
        public IRewardedAdService RewardedAd { get; private set; }
        public IBannerAdService BannerAd { get; private set; }
        /// <summary>위치 (영토 탭에서만, territory.md 3장).</summary>
        public ILocationService Location { get; private set; }
        /// <summary>영토 지역 데이터 (없거나 읽지 못하면 null → 영토 탭 잠김).</summary>
        public Game.Territory.TerritoryDefs Territory { get; private set; }
        /// <summary>서비스 id → 고른 구현 이름 (설정 화면 표시용).</summary>
        public IReadOnlyDictionary<string, string> ServiceChoices { get; private set; }

        // ---- 온라인 (docs/impl/server.md 5장) ----
        /// <summary>서버 시각 (서버에 연결되면 맞춘다). 시간 규칙은 이 시각으로 계산한다.</summary>
        public ServerClock Clock { get; private set; }
        public IOnlineService Online { get; private set; }
        public CloudSync Sync { get; private set; }
        /// <summary>전투 밖 행동(편성·구매·창설 …)의 규칙. 기기와 서버가 같은 것을 쓴다 (R-41).</summary>
        public PlayerActionRunner Actions { get; private set; }
        /// <summary>운영 켜고 끄기 (R-122): 시작 때 서버에서 받는다. 없으면 데이터 그대로 (오프라인 · 서버 꺼짐).</summary>
        public Game.Online.ContentToggles Content { get; set; }
        /// <summary>켜고 끄기를 반영한 모집 판정 (목록 · 기간 · 남은 날).</summary>
        public GachaService Gacha => new GachaService(Defs) { Toggles = Content };
        /// <summary>결제 상품 · 치장 판매 (운영 표출 R-123을 적용한 것).</summary>
        public PurchaseService Shop => new PurchaseService(Defs) { Toggles = Content };
        public CosmeticService Cosmetics => new CosmeticService(Defs) { Toggles = Content };
        /// <summary>설정 이름: off / fake / http.</summary>
        public string OnlineMode { get; private set; } = OnlineConfig.Off;
        public OnlineLink Link { get; private set; } = new OnlineLink();
        /// <summary>마지막 동기화 결과 (SyncOutcomes, 없으면 null).</summary>
        public string OnlineStatus { get; private set; }
        public bool OnlineEnabled => OnlineMode != OnlineConfig.Off;
        private ISaveStore _saveStore;

        /// <summary>데이터·세이브·서비스를 준비한다. 실패하면 예외 (부팅 화면이 오류로 보여준다).</summary>
        public static GameContext Create(IDataSource data, IDataSource config, ISaveStore saveStore, ITimeProvider time, string serviceConfigFile,
            Func<string, IOnlineTransport> transportFactory = null, Func<ILocationService> deviceLocation = null, MonoBehaviour host = null)
        {
            var clock = new ServerClock(time);
            var c = new GameContext { Data = data, Time = clock, Clock = clock, _saveStore = saveStore };
            c.Defs = DefinitionSet.Load(data, ThemeId);
            c.Flow = new StoryFlow(c.Defs, data, clock);
            c.Saves = new CampaignSaveService(saveStore);
            c.State = c.Saves.Load() ?? StartingKitService.CreateNewGame(c.Defs);
            c.MainTabs = MainTabEntry.Load(data);
            c.Startup = StartupFlow.Load(data);
            c.StartupRecord = StartupFlow.ReadRecord(saveStore);
            c.Actions = new PlayerActionRunner(c.Defs);
            c.Actions.Toggles = () => c.Content;
            c.ReplayRules = ReplayRules.Load(data);
            c.ReplayService = new ReplayService(c.Flow);
            c.Replays = ReplayLibrary.Read(saveStore);
            c.SuspendedBattle = BattleResume.Read(saveStore);

            var choices = ReadServiceChoices(config, serviceConfigFile);
            // 개발 빌드: 설정 화면에서 고른 서버 연결이 설정 파일보다 앞선다 (폰에서 다시 빌드하지 않고 PC 서버에 붙기)
            c.OnlineOverride = ReadOnlineOverride(saveStore);
            if (Debug.isDebugBuild && c.OnlineOverride != null && !string.IsNullOrEmpty(c.OnlineOverride.Mode))
            {
                choices[OnlineConfig.Key] = c.OnlineOverride.Mode;
                if (!string.IsNullOrEmpty(c.OnlineOverride.Url)) choices[OnlineConfig.UrlKey] = c.OnlineOverride.Url;
            }
            c.OnlineUrl = choices.TryGetValue(OnlineConfig.UrlKey, out var u0) ? u0 : null;
            var cfg = new ServiceConfig(choices);
            var reg = ServiceRegistry.WithBuiltIns();
            // 실제 SDK 구현은 여기서 reg.Register(...)로 더한다 (설정에서 이름으로 고른다).
            if (deviceLocation != null) reg.Register(ServiceIds.Location, Game.Unity.Online.UnityLocationService.ImplName, deviceLocation);
            if (host != null)
                reg.Register<IAuthService>(ServiceIds.AuthFor(ServiceIds.SignInGoogle), Game.Unity.Online.GoogleFirebaseAuthService.ImplName,
                    () => new Game.Unity.Online.GoogleFirebaseAuthService(host, cfg.Value(Game.Unity.Online.GoogleFirebaseAuthService.ApiKeyKey), cfg.Value(Game.Unity.Online.GoogleFirebaseAuthService.WebClientIdKey)));
            c.Auth = reg.Create<IAuthService>(ServiceIds.Auth, cfg);
            c._services = reg;
            c._serviceConfig = cfg;
            c.Store = reg.Create<IStoreService>(ServiceIds.Store, cfg);
            c.RewardedAd = reg.Create<IRewardedAdService>(ServiceIds.RewardedAd, cfg);
            c.BannerAd = reg.Create<IBannerAdService>(ServiceIds.BannerAd, cfg);
            c.Location = reg.Create<ILocationService>(ServiceIds.Location, cfg);
            Game.Unity.UI.Portrait.GradeOf = id => id != null && c.Defs.Generals.TryGetValue(id, out var gd) ? gd.Grade : null; // 초상 등급 테두리
            Game.Unity.UI.Portrait.Rendered = Game.Unity.UI.GeneralPortraits.Kept; // 그린 그림이 없는 장수 = 3D 모형 초상
            Game.Unity.UI.Portrait.RenderLater = (id, done) => Game.Unity.UI.GeneralPortraits.Request(c, id, done); // 안 찍은 것은 줄 세워 프레임마다 몇 장씩
            if (c.Location is FakeLocationService fakeLoc && Game.Foundation.Geo.GeoPoint.TryParse(cfg.Value(ServiceIds.FakeLocationKey), out var fakePoint)) fakeLoc.Point = fakePoint;
            // 실제 GPS(device)인데 에디터면 GPS가 없으니 fakeLocation 좌표로 (폰에서는 기기 위치)
            if (c.Location is Game.Unity.Online.UnityLocationService devLoc && Game.Foundation.Geo.GeoPoint.TryParse(cfg.Value(ServiceIds.FakeLocationKey), out var editorPoint)) devLoc.EditorPoint = editorPoint;
            try { c.Territory = data.Exists(Game.Territory.TerritoryDefs.File) ? Game.Territory.TerritoryDefs.Load(data) : null; }
            catch (Exception e) { Debug.LogWarning("영토 데이터를 읽지 못해 영토 탭을 잠급니다: " + e.Message); c.Territory = null; }
            var shown = new Dictionary<string, string>();
            foreach (var id in new[] { ServiceIds.Auth, ServiceIds.AuthFor(ServiceIds.SignInGoogle), ServiceIds.AuthFor(ServiceIds.SignInApple), ServiceIds.Store, ServiceIds.RewardedAd, ServiceIds.BannerAd, ServiceIds.Location }) shown[id] = cfg.ChoiceFor(id);
            shown[OnlineConfig.Key] = cfg.ChoiceFor(OnlineConfig.Key);
            c.ServiceChoices = shown;

            // 온라인: off(서버 없음) / fake(기기 안 가짜 서버) / http(참고 서버·실제 서버)
            c.OnlineMode = cfg.ChoiceFor(OnlineConfig.Key);
            c.Link = c.ReadLink();
            if (c.OnlineMode == OnlineConfig.Fake) c.Online = new LocalOnlineService(c.Defs, data, clock, saveStore);
            else if (c.OnlineMode == OnlineConfig.Http && transportFactory != null && choices.TryGetValue(OnlineConfig.UrlKey, out var url) && !string.IsNullOrEmpty(url))
            {
                var http = new HttpOnlineService(transportFactory(url), choices.TryGetValue(OnlineConfig.GameKey, out var game) ? game : ThemeId);
                if (c.Link.Token != null) http.Restore(c.Link.AccountId, c.Link.Token);
                c.Online = http;
            }
            else { c.Online = new OfflineOnlineService(); c.OnlineMode = OnlineConfig.Off; }
            c.Sync = new CloudSync(c.Online, clock);
            return c;
        }

        /// <summary>개발용 서버 연결 선택 (설정 화면, 기기에 저장). 설정 파일의 online·onlineUrl보다 앞선다.</summary>
        public sealed class OnlineChoice
        {
            public string Mode { get; set; }
            public string Url { get; set; }
        }

        public const string OnlineOverrideKey = "dev.online";
        public OnlineChoice OnlineOverride { get; private set; }
        /// <summary>지금 쓰는 서버 주소 (http일 때).</summary>
        public string OnlineUrl { get; private set; }

        private static OnlineChoice ReadOnlineOverride(ISaveStore store)
        {
            try { return store.Exists(OnlineOverrideKey) ? OnlineJson.Read<OnlineChoice>(store.Read(OnlineOverrideKey)) : null; }
            catch (Exception) { return null; }
        }

        /// <summary>서버 연결을 바꿔 저장한다 (mode = off / fake / http, 다시 시작하면 적용). null이면 설정 파일대로.</summary>
        public void SetOnlineOverride(string mode, string url)
        {
            if (mode == null) { if (_saveStore.Exists(OnlineOverrideKey)) _saveStore.Delete(OnlineOverrideKey); OnlineOverride = null; return; }
            OnlineOverride = new OnlineChoice { Mode = mode, Url = url };
            _saveStore.Write(OnlineOverrideKey, OnlineJson.Write(OnlineOverride));
        }

        /// <summary>개발 빌드: 화면 스타일을 골라 저장한다 (다시 시작하면 적용).</summary>
        public void SetStyleOverride(string styleId) => _saveStore.Write(Game.Unity.UI.UiStyle.OverrideKey, styleId);

        // ---- 기기 설정 (E26): 세이브가 아니라 이 기기에만 (서버 검증과 무관한 값) ----
        private const string SoundKey = "prefs.sound", SpeedKey = "prefs.battleSpeed", MapStyleKey = "prefs.mapStyle";

        private const string SfxKey = "prefs.sfx", NotifyPrefix = "prefs.notify.";

        private bool LegacyMuted => _saveStore.Exists(SoundKey) && _saveStore.Read(SoundKey) == "off";
        private int ReadVolume(string key) => _saveStore.Exists(key) && int.TryParse(_saveStore.Read(key), out var v) ? UnityEngine.Mathf.Clamp(v, 0, 100) : LegacyMuted ? 0 : 100;

        /// <summary>효과음 음량 0~100 (15 시안, 기기에만, 기본 100). 배경음 음량은 트는 배경음이 없어 뺐다 (2026-12-09).</summary>
        public int SfxVolume => ReadVolume(SfxKey);

        public void SetSfxVolume(int v) { _saveStore.Write(SfxKey, UnityEngine.Mathf.Clamp(v, 0, 100).ToString()); ApplyVolumes(); }

        /// <summary>저장한 음량을 소리에 반영 (시작할 때 · 바꿀 때).</summary>
        public void ApplyVolumes()
        {
            UnityEngine.AudioListener.volume = 1f;
            Game.Unity.UI.Sfx.SfxVolume = SfxVolume / 100f;
        }

        /// <summary>
        /// 알림 종류별 켜기 (attacked · allyHelp · incomeFull, 기본 켜짐). 기기에 두고, 온라인이면 서버에도 저장한다 (R-119 — 서버가 보낼지 고를 때 본다).
        /// 시작 때 <see cref="SyncPushSettings"/>로 서버 값을 기기에 맞춘다 (다른 기기에서 바꾼 것).
        /// </summary>
        public bool NotifyOn(string kind) => !_saveStore.Exists(NotifyPrefix + kind) || _saveStore.Read(NotifyPrefix + kind) != "off";
        /// <param name="done">
        /// 서버 저장이 끝나면 (오프라인이면 바로) — 저장됐으면 true. 서버에 닿지 않았거나 받지 않았으면 기기 값을 되돌리고 false
        /// (예전에는 결과를 보지 않아 기기 값만 바뀌었다가 다음에 서버 값으로 되돌아갔다, 2026-12-06 검토 7-34).
        /// </param>
        public void SetNotify(string kind, bool on, Action<bool> done = null)
        {
            bool was = NotifyOn(kind);
            _saveStore.Write(NotifyPrefix + kind, on ? "on" : "off");
            if (!OnlineEnabled) { done?.Invoke(true); return; }
            Online.SetPushSettings(LocalPushSettings(), saved =>
            {
                if (saved == null) _saveStore.Write(NotifyPrefix + kind, was ? "on" : "off");
                done?.Invoke(saved != null);
            });
        }

        private PushSettings LocalPushSettings() => new PushSettings
        {
            Attacked = NotifyOn(PushKinds.Attacked), AllyHelp = NotifyOn(PushKinds.AllyHelp), IncomeFull = NotifyOn(PushKinds.IncomeFull),
        };

        /// <summary>서버의 알림 설정을 기기에 (닿지 않으면 기기 값 그대로).</summary>
        public void SyncPushSettings()
        {
            if (!OnlineEnabled) return;
            Online.GetPushSettings(s =>
            {
                if (s == null) return;
                _saveStore.Write(NotifyPrefix + PushKinds.Attacked, s.Attacked ? "on" : "off");
                _saveStore.Write(NotifyPrefix + PushKinds.AllyHelp, s.AllyHelp ? "on" : "off");
                _saveStore.Write(NotifyPrefix + PushKinds.IncomeFull, s.IncomeFull ? "on" : "off");
            });
        }

        /// <summary>로그아웃: 이 기기의 로그인 수단을 지운다 (다시 시작하면 로그인 화면).</summary>
        public void SignOut()
        {
            if (StartupRecord == null) return;
            StartupRecord.SignInMethod = null;
            StartupFlow.WriteRecord(_saveStore, StartupRecord);
        }

        private const string PhotoKey = "prefs.photoUrl", PlayKey = "prefs.playSeconds";

        /// <summary>프로필 사진 주소 (구글 로그인 · 연동 때 받아 이 기기에만 둔다). 없으면 null → "나" 초상.</summary>
        public string PhotoUrl => _saveStore.Exists(PhotoKey) ? NullIfEmpty(_saveStore.Read(PhotoKey)) : null;

        private static string NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

        private void KeepPhoto(IAuthService provider)
        {
            if (provider is Game.Unity.Online.GoogleFirebaseAuthService g) _saveStore.Write(PhotoKey, g.PhotoUrl ?? "");
        }

        private long _playSaved = -1;
        private float _playPending;

        /// <summary>이 기기에서 플레이한 시간 (초, 기기에만).</summary>
        public long PlaySeconds
        {
            get
            {
                if (_playSaved < 0) _playSaved = _saveStore.Exists(PlayKey) && long.TryParse(_saveStore.Read(PlayKey), out var v) ? v : 0;
                return _playSaved + (long)_playPending;
            }
        }

        /// <summary>매 프레임 더한다 (30초마다 · 앱이 뒤로 갈 때 기록).</summary>
        public void AddPlayTime(float seconds, bool flush = false)
        {
            _playPending += seconds;
            if (!flush && _playPending < 30f) return;
            if (_playPending < 1f) return; // 적을 것이 없다 (1초 미만은 다음에)
            long total = PlaySeconds;
            _playPending -= total - _playSaved; // 1초 미만 남은 것은 이어서 센다
            _playSaved = total;
            _saveStore.Write(PlayKey, total.ToString());
        }

        /// <summary>서버 계정에 구글 등 외부 로그인이 붙어 있다 (R-105, 내 계정 불러올 때 갱신).</summary>
        public bool Linked { get; private set; }

        /// <summary>게스트 (이 기기에만 묶인 계정): 외부 로그인이 붙지 않았다.</summary>
        public bool IsGuestAccount => !Linked && (StartupRecord?.SignInMethod ?? "guest") == "guest";

        /// <summary>
        /// 진짜 로그아웃 (R-105): 남은 기록을 먼저 올리고, 이 기기의 계정 토큰 · 세이브 · 로그인 수단을 지운다.
        /// 다음 게스트 로그인은 새 계정, 같은 구글 로그인은 그 계정의 서버 세이브를 받는다 (기기 진행이 다른 계정에 섞이지 않게).
        /// force가 아니면 올리지 못한 기록이 있을 때 지우지 않고 false.
        /// </summary>
        public void LogOut(bool force, Action<bool> done)
        {
            Flush(_ =>
            {
                if (!force && OnlineEnabled && Link.Journal.Count > 0) { done?.Invoke(false); return; }
                if (Online is HttpOnlineService http) http.Forget();
                ClearSuspendedBattle();
                ResetSave(); // 새 게임 상태 + 연결 기록(토큰 · 리비전 · 남은 기록) 비움
                Linked = false;
                _saveStore.Write(PhotoKey, "");
                _saveStore.Write(MasterReturnKey, ""); // 가짜 계정 돌아갈 곳도 (R-181)
                Nickname = null;
                IsMaster = false;
                SignOut();
                done?.Invoke(true);
            });
        }

        /// <summary>
        /// 그 구글 계정으로 바꾸기 (연동하려던 구글에 이미 진행이 있을 때): 지금 계정 · 세이브를 이 기기에서 지우고(로그아웃과 같이),
        /// 다음 시작에 구글로 자동 로그인 → 그 계정의 서버 진행을 받는다. 지금 게스트 진행은 다시 찾을 수 없다.
        /// </summary>
        public void SwitchToGoogle(Action done)
        {
            LogOut(true, _ =>
            {
                if (StartupRecord != null) { StartupRecord.SignInMethod = ServiceIds.SignInGoogle; StartupFlow.WriteRecord(_saveStore, StartupRecord); }
                done?.Invoke();
            });
        }

        /// <summary>
        /// 구글 연동 (R-105): 지금 계정(게스트)에 구글 로그인을 붙인다 — 계정 번호 · 진행 그대로, 다른 기기에서도 구글로 이어서.
        /// 그 구글이 이미 다른 계정 것이면 연동하지 않는다 (LinkReasons.Taken, 진행이 섞이지 않게). 구글 로그인을 쓸 수 없으면 "unavailable".
        /// </summary>
        public void LinkGoogle(Action<string> done)
        {
            IAuthService google;
            try { google = _services.Create<IAuthService>(ServiceIds.AuthFor(ServiceIds.SignInGoogle), _serviceConfig); }
            catch (Exception) { done?.Invoke("unavailable"); return; }
            google.SignInAutomatically(ok =>
            {
                if (!ok || google.IdToken == null || Online == null) { done?.Invoke("unavailable"); return; }
                Online.LinkFirebase(google.IdToken, r =>
                {
                    if (r == null) { done?.Invoke("failed"); return; }
                    if (r.Ok)
                    {
                        Linked = true;
                        Auth = google;
                        KeepPhoto(google);
                        if (StartupRecord != null) { StartupRecord.SignInMethod = ServiceIds.SignInGoogle; StartupFlow.WriteRecord(_saveStore, StartupRecord); }
                    }
                    done?.Invoke(r.Reason ?? (r.Ok ? LinkReasons.Ok : "failed"));
                });
            });
        }

        /// <summary>계정 삭제 요청 (R-102): 서버에 요청 후 이 기기의 로그인 기록을 지운다 (7일 안에 다시 로그인하면 취소).</summary>
        public void RequestAccountDeletion(System.Action<Game.Online.DeleteAccountResponse> done)
        {
            if (Online == null) { done?.Invoke(null); return; }
            Online.DeleteAccount(done);
        }

        /// <summary>전투 시작 배속 (1·2·4, 기본 1).</summary>
        public int DefaultBattleSpeed => _saveStore.Exists(SpeedKey) && int.TryParse(_saveStore.Read(SpeedKey), out var v) && (v == 1 || v == 2 || v == 4) ? v : 1;

        public void SetDefaultBattleSpeed(int speed) => _saveStore.Write(SpeedKey, speed.ToString());

        /// <summary>영토 지도 색 (data/Ui/mapStyles.json id, 이 기기 설정, 2026-11-29 사용자). 없으면 null = 첫째.</summary>
        public string MapStyle => _saveStore.Exists(MapStyleKey) ? _saveStore.Read(MapStyleKey) : null;

        public void SetMapStyle(string id) => _saveStore.Write(MapStyleKey, id ?? "");

        private const string MasterIgnoreRangeKey = "prefs.masterIgnoreRange";

        /// <summary>마스터 [위치 무시] 스위치 (R-180, 이 기기 설정, 2026-12-13 사용자 "스위치 on/off, default는 on"): 켜면 내 위치 범위 밖에도 꽂는다.</summary>
        public bool MasterIgnoreRange => !_saveStore.Exists(MasterIgnoreRangeKey) || _saveStore.Read(MasterIgnoreRangeKey) != "0";

        public void SetMasterIgnoreRange(bool on) => _saveStore.Write(MasterIgnoreRangeKey, on ? "1" : "0");

        /// <summary>꽂기 범위를 건너뛰나: 서버 마스터이고 [위치 무시]가 켜짐. 끄면 요청에 KeepRange를 실어 서버도 범위를 본다.</summary>
        public bool PlantAnywhere => IsMaster && MasterIgnoreRange;

        private static Dictionary<string, string> ReadServiceChoices(IDataSource config, string file)
        {
            var choices = new Dictionary<string, string>();
            if (!config.Exists(file)) { Debug.LogWarning("서비스 설정 파일이 없어 모두 끔(off)으로 둡니다: " + file); return choices; }
            foreach (var p in JObject.Parse(config.ReadText(file)).Properties())
                if (!p.Name.StartsWith("_") && p.Value.Type == JTokenType.String) choices[p.Name] = p.Value.Value<string>();
            return choices;
        }

        /// <summary>
        /// 시작할 때: 로그인 → 서버 시각 → 서버 세이브를 받아 쓴다 (꺼져 있거나 닿지 않으면 기기 세이브 그대로).
        /// 지난번에 올리지 못한 기록(행동·오프라인 전투)이 있고 서버가 그대로면 기기 세이브를 두고 기록을 이어서 올린다 (R-42).
        /// 그사이 서버가 바뀌었으면(다른 기기) 서버가 주인: 기록을 버리고 서버 세이브 (결제 행동만 남겨 다시 보냄). done은 끝나면 한 번.
        /// </summary>
        public void StartSync(Action done)
        {
            if (!OnlineEnabled) { done?.Invoke(); return; }
            // 자동 로그인(구글 등)이 아직이면 끝난 뒤에: 먼저 동기화하면 토큰이 없어 새 게스트 계정으로 들어가 새 게임 세이브를 받고,
            // 그 뒤 구글 계정으로 바뀌어 다음 행동이 staleSave로 거절된다 (2026-11-15 폰: 계정 바꾼 뒤 부대가 새 게임으로 보임)
            if (_autoSigningIn) { _afterAutoSignIn.Add(() => StartSync(done)); return; }
            // 구글 등으로 로그인해 쓰던 기기인데 자동 로그인이 실패했고 서버 토큰도 없으면: 게스트로 들어가지 않는다
            // (토큰 없이 동기화하면 새 게스트 계정이 생겨 원래 계정이 아닌 새 진행을 받는다). 이 기기 세이브로 두고 다시 시도를 묻는다.
            if (SignInFailed && !(Online is HttpOnlineService h0 && h0.Token != null))
            {
                OnlineStatus = SignInFailedStatus;
                done?.Invoke();
                return;
            }
            Sync.Start(State, Link.Revision, r =>
            {
                OnlineStatus = r.Outcome;
                if (r.Outcome == SyncOutcomes.Offline) { done?.Invoke(); return; }
                if (Link.Journal.Count > 0 && r.Revision == Link.Revision)
                {
                    KeepAccount();
                    Flush(f =>
                    {
                        OnlineStatus = f == null || f.Outcome == SyncOutcomes.Accepted ? SyncOutcomes.FromServer
                            : f.Outcome == SyncOutcomes.Queued ? SyncOutcomes.Offline : f.Outcome;
                        done?.Invoke();
                    });
                    return;
                }
                else if (Link.Journal.Count > 0)
                {
                    // 서버가 주인: 기록을 버린다. 결제 행동만은 남겨 받은 서버 세이브 위에 다시 보낸다 (검토 보고서 5-7)
                    int kept = CloudSync.KeepPurchases(Link.Journal);
                    OnlineStatus = SyncOutcomes.Rejected;
                    Adopt(r);
                    if (kept > 0) { Flush(_ => done?.Invoke()); return; }
                    done?.Invoke();
                    return;
                }
                Adopt(r);
                done?.Invoke();
            });
        }

        /// <summary>
        /// 전투 밖 행동 하나 (R-41): 규칙대로 적용·저장하고, 온라인이면 기록에 더해 서버로 보낸다 (서버가 같은 규칙으로 다시 적용).
        /// 규칙상 안 되면 false (아무것도 바뀌지 않음).
        /// </summary>
        public bool Do(PlayerAction action)
        {
            if (action.DoneAtUnixSeconds <= 0) action.DoneAtUnixSeconds = Clock.UtcNow.ToUnixTimeSeconds(); // 기간 계산(광고 제거 등)도 이 시각으로
            if (!Actions.Apply(State, action)) return false;
            Save();
            if (OnlineEnabled)
            {
                Link.Journal.Add(new JournalEntry { Action = action });
                WriteLink();
                Flush(null);
            }
            return true;
        }

        private bool _flushing;

        /// <summary>서버가 올린 기록(행동 · 전투)을 받지 않아 서버 세이브로 되돌렸다. 화면은 다시 그리고 알려야 한다 (안 그러면 방금 한 것이 조용히 사라진다).</summary>
        public event Action<SyncResult> Reverted;
        private readonly List<Action<SyncResult>> _afterFlush = new List<Action<SyncResult>>();

        /// <summary>
        /// 남은 기록(행동·전투)을 차례로 올린다 (CloudSync.FlushJournal). 다 맞으면 서버 세이브를, 거절되면 서버 세이브로 되돌린다.
        /// 닿지 않으면 기기 세이브와 남은 기록을 그대로 두고 다음에 이어서. 올리는 동안 더한 기록도 이어서 올린다.
        /// done은 끝나면 한 번 (보낼 것이 없으면 null).
        /// </summary>
        public void Flush(Action<SyncResult> done)
        {
            if (done != null) _afterFlush.Add(done);
            if (_flushing) return;
            if (!OnlineEnabled || Link.Journal.Count == 0) { RunAfterFlush(null); return; }
            _flushing = true;
            Sync.FlushJournal(Link, State, r =>
            {
                _flushing = false;
                if (r.Outcome == SyncOutcomes.Queued) WriteLink(); // 올린 만큼 Revision이 올랐다
                else
                {
                    if (r.Outcome == SyncOutcomes.Rejected) OnlineStatus = r.Outcome;
                    Adopt(r);
                    if (r.Outcome == SyncOutcomes.Rejected) Reverted?.Invoke(r);
                }
                RunAfterFlush(r);
            });
        }

        private void RunAfterFlush(SyncResult r)
        {
            var list = new List<Action<SyncResult>>(_afterFlush);
            _afterFlush.Clear();
            foreach (var a in list) a?.Invoke(r);
        }

        /// <summary>병사 단위 전투 뒤 (R-166 · R-170): 명령 기록을 올린다 — 서버가 같은 출진 준비 · 기록으로 다시 돌려 확인. flagAction = take · remove (깃발전에서 이겼을 때).</summary>
        public void SubmitCrowdBattle(SortiePlan plan, Game.Battle.Model.Crowd.CrowdBattle battle, string flagAction, Action<SyncResult> done)
        {
            if (!OnlineEnabled) { done?.Invoke(null); return; }
            Link.Journal.Add(new JournalEntry { Battle = CrowdSorties.SubmissionOf(plan, battle, Link.Revision, flagAction) });
            WriteLink();
            Flush(r =>
            {
                if (r != null) OnlineStatus = r.Outcome;
                done?.Invoke(r);
            });
        }

        // ---- 고용·우편 (R-43, hiring.md) ----
        /// <summary>
        /// 그 출진에 넣을 고용 = 용병 탭에서 담아 둔 것 하나 (어느 깃발을 공격하든 같은 것, 출진하면 비운다).
        /// 전에는 출진 준비를 열 때 담은 것을 그 깃발의 초안으로 옮겨서, 열기만 하고 나와 다른 깃발을 공격하면 담은 용병이 말없이 사라졌고,
        /// 초안을 아무도 비우지 않아 같은 깃발을 다시 공격하면 지난 고용이 그대로 다시 들어갔다 (2026-12-06 검토 7-23).
        /// </summary>
        public HireDraft HiresFor(string stepId) => NextHires;

        private HireDraft _next;
        /// <summary>용병 탭에서 고른, 다음 출진에 넣을 고용 (09).</summary>
        public HireDraft NextHires => _next ?? (_next = new HireDraft(Defs));
        public void ClearNextHires() { _next = null; }

        /// <summary>출진했다: 담은 고용을 비운다 (그 전투의 고용은 출진 준비 plan에 들어 있다).</summary>
        public void ClearHires() { _next = null; }

        // ---- 닉네임 (공통 계정) ----
        /// <summary>내 닉네임 (아직 모르거나 없으면 null).</summary>
        public string Nickname { get; private set; }
        private readonly Dictionary<string, string> _names = new Dictionary<string, string>();

        /// <summary>서버가 마스터 계정이라고 했다 (R-86). 서버 없이는 false (개발 빌드면 화면은 그래도 연다).</summary>
        public bool IsMaster { get; private set; }

        /// <summary>개발 줄 탭·마스터 화면을 보여 줄지: 개발 빌드이거나 서버 마스터 계정.</summary>
        public bool DevToolsVisible => UnityEngine.Debug.isDebugBuild || IsMaster;

        /// <summary>닉네임 장수가 없는 예전 세이브면 만든다 (R-98, 행동 avatar.create).</summary>
        public void EnsureAvatar()
        {
            if (State != null && State.FindGeneral(AvatarGeneral.GeneralId) == null && Defs.Generals.ContainsKey(AvatarGeneral.GeneralId)) Do(PlayerActionRunner.AvatarCreate());
        }

        public void LoadProfile(Action<ProfileResponse> done) => Online.GetProfile(p =>
        {
            if (p != null) { Nickname = p.Nickname; IsMaster = p.IsMaster; Linked = p.Linked; }
            EnsureAvatar();
            if (p != null && p.DeletionCancelled) DeletionCancelled?.Invoke();
            if (p != null) SyncPushSettings(); // 알림 설정 (R-119): 서버 값으로 // R-102: 유예 안에 다시 들어와 삭제가 취소됨 → 알림 (15 시안)
            done?.Invoke(p);
        });

        /// <summary>계정 삭제 요청이 있었는데 다시 들어와 취소됐다 (R-102, 서버가 /me에서 한 번 알려 줌).</summary>
        public event Action DeletionCancelled;

        /// <summary>닉네임 미리 확인 (H7): 쓸 수 있는지만 묻고 저장하지 않는다. 서버가 없으면 null.</summary>
        public void CheckNickname(string nickname, Action<NicknameResponse> done) => Online.CheckNickname(nickname, done);

        public void SetNickname(string nickname, Action<NicknameResponse> done) => Online.SetNickname(nickname, r =>
        {
            if (r != null && r.Ok) { Nickname = r.Nickname; if (AccountId != null) _names[AccountId] = r.Nickname; }
            done?.Invoke(r);
        });

        /// <summary>모르는 계정의 닉네임을 받아 둔다 (화면에 이름으로 보이게). 다 받으면(또는 닿지 않으면) done.</summary>
        public void LoadNames(IEnumerable<string> accountIds, Action done)
        {
            var missing = new List<string>();
            foreach (var id in accountIds) if (id != null && !_names.ContainsKey(id) && !missing.Contains(id)) missing.Add(id);
            if (missing.Count == 0 || !OnlineEnabled) { done?.Invoke(); return; }
            Online.GetNames(missing, r =>
            {
                if (r != null) foreach (var kv in r.Names) _names[kv.Key] = kv.Value;
                done?.Invoke();
            });
        }

        /// <summary>계정 → 보일 이름: 닉네임, 없으면 id 앞부분.</summary>
        public string DisplayName(string accountId)
        {
            if (accountId == null) return "?";
            if (_names.TryGetValue(accountId, out var n)) return n;
            return accountId.Length > 12 ? accountId.Substring(0, 12) + "…" : accountId;
        }

        /// <summary>
        /// 로그인 (startup.md 2장): 지금은 게스트만 (기기 계정). 구글·Apple은 구현이 생기면 같은 자리에서 수단 id로 고른다.
        /// 되면 수단을 기록해 다음 실행에 자동 로그인.
        /// </summary>
        public void SignIn(string method, Action<bool> done)
        {
            var option = Startup.SignInOptions.Find(o => o.Id == method);
            if (option == null || !option.IsActive) { done?.Invoke(false); return; }
            // 방식마다 서비스 auth.<방식> (게스트는 auth). 설정에서 off면 로그인 실패 (막아 둔 방식)
            IAuthService provider;
            try { provider = method == "guest" ? Auth : _services.Create<IAuthService>(ServiceIds.AuthFor(method), _serviceConfig); }
            catch (Exception e) { Debug.LogWarning("로그인 방식 '" + method + "': " + e.Message); done?.Invoke(false); return; }
            provider.SignInAutomatically(ok =>
            {
                if (!ok) { done?.Invoke(false); return; }
                void Finish()
                {
                    Auth = provider;
                    KeepPhoto(provider);
                    StartupRecord.SignInMethod = method;
                    StartupFlow.WriteRecord(_saveStore, StartupRecord);
                    done?.Invoke(true);
                }
                // 서버(http)가 있고 로그인 증명이 있으면 서버 계정도 그 사용자 것으로 (Firebase, deploy-cloudrun.md 3장)
                // 가짜 계정으로 플레이 중이면(R-181) 서버 계정은 그대로 — 구글 로그인이 마스터 계정으로 되돌리지 않게
                if (provider.IdToken == null || !(Online is HttpOnlineService http) || PlayingAlt) { Finish(); return; }
                string before = http.AccountId;
                http.SignInWithFirebase(provider.IdToken, serverOk =>
                {
                    if (!serverOk) { Debug.LogWarning("서버 로그인(Firebase) 실패"); done?.Invoke(false); return; }
                    if (before != http.AccountId)
                    {
                        // 다른 계정: 처음 맞추는 것으로 (진행이 더 앞선 쪽이 남는다, CloudSync), 이전 계정의 보내지 못한 기록은 버린다
                        Link.Revision = 0;
                        Link.Journal.Clear();
                    }
                    KeepAccount();
                    Finish();
                });
            });
        }

        private bool _autoSigningIn;

        /// <summary>타이틀 상태: 기록된 로그인 수단(구글 등)으로 자동 로그인하지 못해 서버에 붙지 않았다 (게스트로 대신 들어가지 않음).</summary>
        public const string SignInFailedStatus = "signInFailed";

        /// <summary>게스트가 아닌 수단의 자동 로그인이 실패했다 (다시 시도하면 지움).</summary>
        public bool SignInFailed { get; private set; }

        /// <summary>타이틀의 [다시 로그인]: 기록된 수단으로 다시 자동 로그인한 뒤 서버 동기화.</summary>
        public void RetrySignIn(Action done)
        {
            string method = StartupRecord?.SignInMethod;
            if (method == null) { StartSync(done); return; }
            AutoSignIn(method);
            StartSync(done);
        }
        private readonly List<Action> _afterAutoSignIn = new List<Action>();

        /// <summary>시작할 때 기록된 수단으로 자동 로그인. 끝날 때까지 <see cref="StartSync"/>는 기다린다.</summary>
        public void AutoSignIn(string method)
        {
            // 이미 자동 로그인 중이면 새로 시작하지 않는다 (2026-11-21 사용자 폰: 시작 단계가 넘어갈 때마다 불려 구글 로그인 시트가 여러 번 떴음).
            // 끝을 기다리는 쪽은 StartSync가 _afterAutoSignIn으로 기다린다
            if (_autoSigningIn) return;
            _autoSigningIn = true;
            SignInFailed = false;
            SignIn(method, ok =>
            {
                Debug.Log("자동 로그인: " + (ok ? Auth.AccountId : "실패"));
                _autoSigningIn = false;
                SignInFailed = !ok && method != "guest";
                var waiting = new List<Action>(_afterAutoSignIn);
                _afterAutoSignIn.Clear();
                foreach (var a in waiting) a?.Invoke();
            });
        }

        /// <summary>지금 판 약관에 동의 (기기에 기록).</summary>
        public void AcceptTerms()
        {
            StartupRecord.TermsVersion = Startup.TermsVersion;
            StartupRecord.TermsAcceptedAtUnixSeconds = Clock.UtcNow.ToUnixTimeSeconds();
            StartupFlow.WriteRecord(_saveStore, StartupRecord);
        }

        private CampaignState CopyOfState() => SaveJson.Read(SaveJson.Write(State));

        /// <summary>
        /// 무작위를 서버가 정하는 행동 (<see cref="ActionKinds.ServerSeeded"/>: 모집 · 무료 모집 · 포로 등용, 2026-12-06 검토 7-3).
        /// 온라인이면 기기는 먼저 적용하지 않는다: 남은 기록을 다 올린 뒤 이 행동만 보내고, 서버가 쓴 시드와 반영한 세이브를 받는다
        /// (기기가 시드를 골라 좋은 결과를 뽑지 못하게). 서버가 없으면 (온라인 끔) 기기 시드로 바로.
        /// done(fail, seed, before): fail = null(됨) · <see cref="GachaResult.Offline"/>(서버에 닿지 않음, 아무것도 안 바뀜) ·
        /// <see cref="GachaResult.Rejected"/>(서버가 받지 않아 서버 세이브로 되돌림 — 알림 창은 <see cref="Reverted"/>가 띄운다),
        /// seed = 실제로 쓴 시드, before = 행동 전 상태 사본 (같은 시드로 결과를 다시 구해 보여 줄 때).
        /// </summary>
        private void DoSeeded(PlayerAction action, Action<string, ulong, CampaignState> done)
        {
            if (action.DoneAtUnixSeconds <= 0) action.DoneAtUnixSeconds = Clock.UtcNow.ToUnixTimeSeconds();
            if (!OnlineEnabled)
            {
                var local = CopyOfState();
                done(Do(action) ? null : GachaResult.Rejected, action.Seed, local);
                return;
            }
            Flush(f =>
            {
                if (f != null && f.Outcome == SyncOutcomes.Rejected) { done(GachaResult.Rejected, 0, null); return; } // 앞의 기록이 거절돼 되돌림 (알림은 Reverted)
                if (_flushing || Link.Journal.Count > 0) { done(GachaResult.Offline, 0, null); return; }             // 앞의 기록을 못 올림 = 서버에 닿지 않음
                var before = CopyOfState();
                _flushing = true; // 답을 기다리는 동안 다른 기록이 같은 판 번호로 올라가지 않게
                Sync.SubmitSeeded(Link, action, r =>
                {
                    _flushing = false;
                    if (r.Outcome == SyncOutcomes.Offline) { done(GachaResult.Offline, 0, null); Flush(null); return; }
                    OnlineStatus = r.Outcome == SyncOutcomes.Accepted ? SyncOutcomes.FromServer : r.Outcome;
                    Adopt(r);
                    if (r.Outcome == SyncOutcomes.Rejected) Reverted?.Invoke(r);
                    done(r.Outcome == SyncOutcomes.Accepted ? null : GachaResult.Rejected, r.Seed, before);
                    Flush(null); // 기다리는 동안 쌓인 기록
                });
            });
        }

        /// <summary>
        /// 장수 모집 (R-51): 규칙상 안 되는 것(재화 부족 · 닫힌 배너)은 사본으로 먼저 거르고, 행동으로 적용한 뒤 실제로 쓴 시드로 결과를 구해 돌려준다.
        /// 온라인이면 결과는 서버가 정한다 (<see cref="DoSeeded"/>) — done은 서버 답이 온 뒤. 실패하면 Ok = false + 까닭 (규칙 까닭 · offline · rejected).
        /// </summary>
        public void DrawGacha(string bannerId, int count, Action<GachaResult> done)
        {
            long now = Clock.UtcNow.ToUnixTimeSeconds();
            var check = Gacha.Draw(CopyOfState(), bannerId, count, 1, now);
            if (!check.Ok) { done(check); return; }
            var draw = PlayerActionRunner.DrawGacha(bannerId, count, NewSeed());
            draw.DoneAtUnixSeconds = now; // 기간 배너(R-121)는 미리 본 시각과 같은 시각으로
            DoSeeded(draw, (fail, seed, before) =>
            {
                _formation = null;
                done(fail != null ? GachaResult.Failed(fail) : Gacha.Draw(before, bannerId, count, seed, now));
            });
        }

        /// <summary>무료 모집 1회 (R-100): DrawGacha와 같게.</summary>
        public void DrawGachaFree(string bannerId, Action<GachaResult> done)
        {
            long now = Clock.UtcNow.ToUnixTimeSeconds();
            var check = Gacha.DrawFree(CopyOfState(), bannerId, 1, now);
            if (!check.Ok) { done(check); return; }
            DoSeeded(PlayerActionRunner.DrawGachaFree(bannerId, NewSeed(), now), (fail, seed, before) =>
            {
                _formation = null;
                done(fail != null ? GachaResult.Failed(fail) : Gacha.DrawFree(before, bannerId, seed, now));
            });
        }

        /// <summary>포로 등용 (R-66): 온라인이면 결과는 서버가 정한다 (<see cref="DoSeeded"/>). done(fail) — null이면 됨 (결과는 State에서 본다).</summary>
        public void RecruitPrisoner(string generalId, Action<string> done) =>
            DoSeeded(PlayerActionRunner.RecruitPrisoner(generalId, NewSeed()), (fail, seed, before) => done(fail));

        /// <summary>서버 계정 (고용 목록에서 내 등록을 가린다).</summary>
        public string AccountId => Online?.AccountId;

        /// <summary>고용 시장을 쓸 수 있는지 (온라인 fake / http).</summary>
        public bool HiringAvailable => OnlineEnabled;

        /// <summary>등록 목록 + 내 하루 고용 수·대기시간 (닿지 않으면 null).</summary>
        public void LoadListings(string kind, Action<HireListResponse> done) => Online.GetListings(kind, done);
        /// <summary>내 용병이 고용된 전투 녹화 (R-120, 서버가 검증 때 떠 둔 것). 없거나 볼 수 없으면 null.</summary>
        public void LoadHireReplay(string id, Action<HireReplayResponse> done) => Online.GetHireReplay(id, done);

        /// <summary>
        /// 용병 등록: 서버가 서버 세이브로 사본을 만들므로 남은 기록 (직전 편성 · 충원 행동)을 먼저 올린다.
        /// 깃발 꽂기 · 회수는 #355부터 이렇게 하고, 용병 등록 · 수비 등록 · 공성전 준비 · 수비판 저장은 바로 보내서 서버가 옛 병력 · 편성으로 보았다 (2026-12-06 검토 5-2).
        /// </summary>
        public void RegisterHire(HireListingRequest request, Action<HireListingResponse> done) => Flush(_ => Online.RegisterHire(request, done));

        public void Unregister(string listingId, Action<bool?> done) => Online.Unregister(listingId, done);

        public void LoadMail(Action<List<Mail>> done) => Online.GetMail(r => done?.Invoke(r?.Mail));

        /// <summary>내 장수들의 수비 · 깃발 기록 (R-217). 닿지 않으면 null.</summary>
        public void LoadFlagRecords(Action<FlagRecordResponse> done) => Online.GetFlagRecords(done);

        /// <summary>영토 주인 목록 (닿지 않으면 null, R-46).</summary>
        public void LoadTerritory(Action<TerritoryResponse> done) => Online.GetTerritory(done);
        /// <summary>지도 보기: 보는 가운데("위도,경도") · 반경(m) 주변 + 내 깃발 + 연합원 깃발만 (db.md 8.1, 읽기 줄이기).</summary>
        public void LoadTerritoryAround(string at, long radiusM, Action<TerritoryResponse> done) => Online.GetTerritoryAround(at, radiusM, done);

        /// <summary>깃발 하나만 수입 받기 (지도의 수입 표시 · 깃발 판).</summary>
        public void CollectFlag(string regionId, Action<MailListResponse> done) => Online.CollectFlag(regionId, done);

        // ---- 연합 (R-49) ----
        public void LoadAlliances(Action<AllianceListResponse> done) => Online.GetAlliances(done);
        public void CreateAlliance(string name, Action<AllianceResponse> done) => Online.CreateAlliance(name, done);
        public void JoinAlliance(string id, Action<AllianceResponse> done) => Online.JoinAlliance(id, done);
        public void LeaveAlliance(Action<AllianceResponse> done) => Online.LeaveAlliance(done);
        public void ManageAlliance(string action, string accountId, Action<AllianceResponse> done, string text = null) =>
            Online.ManageAlliance(new AllianceManageRequest { Action = action, AccountId = accountId, Text = text }, done);


        /// <summary>
        /// 깃발 꽂기 · 추가 파견 (R-96 · R-115). 병사가 집을 떠나므로 (R-195) 남은 기록을 먼저 올리고 그 판(BaseRevision)으로 보낸다.
        /// 서버가 병사를 뺀 세이브를 돌려주면 그것으로 바꾼다.
        /// </summary>
        public void PlantFlag(PlantRequest request, Action<PlantResponse> done) => PlantFlag(request, done, true);

        private void PlantFlag(PlantRequest request, Action<PlantResponse> done, bool retry) =>
            Flush(_ =>
            {
                if (request != null) request.BaseRevision = OnlineEnabled ? Link.Revision : 0;
                Online.PlantFlag(request, r =>
                {
                    if (r != null && r.Ok && OnlineEnabled) AdoptSave(r.Save);
                    else if (retry && StaleAdopted(r?.Reason == PlantReasons.StaleSave, r?.Save)) { PlantFlag(request, done, false); return; }
                    done?.Invoke(r);
                });
            });

        /// <summary>
        /// 깃발 파견 · 회수가 "기기 판이 서버와 다름"으로 거절됐다 (R-195): 올릴 기록이 없으면 서버가 돌려준 지금 세이브로 바꾸고 true — 부른 쪽이 한 번 더 보낸다.
        /// </summary>
        private bool StaleAdopted(bool stale, CloudSave save)
        {
            if (!stale || !OnlineEnabled || save?.Json == null || Link.Journal.Count > 0) return false;
            AdoptSave(save);
            return true;
        }

        /// <summary>서버가 깃발 파견 · 회수로 바꿔 저장한 세이브로 바꾼다 (R-195). null이면 그대로.</summary>
        private void AdoptSave(CloudSave save)
        {
            var st = save?.Json == null ? null : SaveJson.Read(save.Json);
            if (st == null) return;
            AdoptState(st, save.Revision);
        }
        private const string LocationConsentKey = "prefs.locationConsent";

        /// <summary>영토 위치 확인에 동의했다 (이 기기, 깃발 꽂기 · 공격 때 한 번 묻는다, 위치정보 안내).</summary>
        public bool LocationConsented => _saveStore.Exists(LocationConsentKey) && _saveStore.Read(LocationConsentKey) == "1";

        public void SetLocationConsent(bool on) => _saveStore.Write(LocationConsentKey, on ? "1" : "0");

        /// <summary>출석 (R-112): 서버가 오늘 보상을 우편으로. 닿지 않으면 null.</summary>
        public void CheckIn(Action<AttendanceResponse> done) => Online.CheckIn(r => { NoteAttendance(r); done?.Invoke(r); });
        /// <summary>출석 상태 보기 (R-185, 받지 않음). 닿지 않으면 null.</summary>
        public void AttendanceStatus(Action<AttendanceResponse> done) => Online.AttendanceStatus(r => { NoteAttendance(r); done?.Invoke(r); });

        // ---- 영토 지도의 출석 아이콘 (2026-12-13 사용자 "출석 도장 찍기 전에는 테두리에 번쩍번쩍한 효과") ----
        private bool? _attendDue;
        private long _attendUntil;
        private float _attendAskedAt = -999f;

        /// <summary>오늘 출석을 아직 안 받았나: true = 받을 차례, false = 오늘 받음 (· 출석 없음), null = 모름 (서버 없음 · 아직 안 물음 · 날이 바뀜).</summary>
        public bool? AttendanceDue =>
            _attendDue == false && _attendUntil > 0 && Clock.UtcNow.ToUnixTimeSeconds() >= _attendUntil ? null : _attendDue;

        private void NoteAttendance(AttendanceResponse r)
        {
            if (r == null) return;
            _attendDue = r.Result == AttendanceResults.Ready;
            _attendUntil = r.NextDayAtUnixSeconds;
        }

        /// <summary>출석 상태를 서버에 묻는다 (영토 탭에 들어올 때): 오늘 받은 것을 알면 묻지 않고, 그 밖에는 1분에 한 번만. 값이 바뀌면 changed.</summary>
        public void RefreshAttendance(Action changed)
        {
            if (!OnlineEnabled || AttendanceDue == false) return;
            if (UnityEngine.Time.realtimeSinceStartup - _attendAskedAt < 60f) return;
            _attendAskedAt = UnityEngine.Time.realtimeSinceStartup;
            var before = AttendanceDue;
            AttendanceStatus(r => { if (AttendanceDue != before) changed?.Invoke(); });
        }

        /// <summary>쿠폰 쓰기 (R-197): 되면 보상 우편. 닿지 않으면 null.</summary>
        public void RedeemCoupon(string code, Action<CouponResponse> done) => Online.RedeemCoupon(code, done);
        /// <summary>공성전 준비 시작 (R-113): 준비 시간 뒤 출진. 닿지 않으면 null.</summary>
        public void StartSiege(SiegeRequest request, Action<SiegeResponse> done) => Flush(_ => Online.StartSiege(request, done)); // 남은 기록 먼저 (5-2: 서버가 세이브의 장수 · 편성을 본다)
        public void CancelSiege(string flagKey, Action<bool?> done) => Online.CancelSiege(flagKey, done);

        /// <summary>깃발에서 장수 회수 (R-109): 남은 병사가 집으로 (R-195) — 꽂기처럼 기록을 먼저 올리고, 돌려받은 세이브로 바꾼다.</summary>
        public void RecallFlag(RecallRequest request, Action<RecallResponse> done) => RecallFlag(request, done, true);

        private void RecallFlag(RecallRequest request, Action<RecallResponse> done, bool retry) =>
            Flush(_ =>
            {
                if (request != null) request.BaseRevision = OnlineEnabled ? Link.Revision : 0;
                Online.RecallFlag(request, r =>
                {
                    if (r != null && r.Ok && OnlineEnabled) AdoptSave(r.Save);
                    else if (retry && StaleAdopted(r?.Reason == RecallReasons.StaleSave, r?.Save)) { RecallFlag(request, done, false); return; }
                    done?.Invoke(r);
                });
            });
        /// <summary>내 깃발 수비판 저장 (R-167).</summary>
        public void SetFlagBoard(FlagBoardRequest request, Action<PlantResponse> done) => Flush(_ => Online.SetFlagBoard(request, done)); // 남은 기록 먼저 (5-2: 진형 바꾸기는 세이브의 익힌 진형을 본다, R-191)
        /// <summary>개발 · 마스터 적 깃발 (R-169).</summary>
        public void DevSeedFlags(DevSeedRequest request, Action<TerritoryResponse> done) => Online.DevSeedFlags(request, done);

        /// <summary>우편 받기 = 행동 mail.claim (서버가 우편이 있는지 확인하고 같은 규칙으로 더한다).</summary>
        public bool ClaimMail(Mail mail)
        {
            if (mail?.Id == null || ClaimedMail.Contains(mail.Id) || !Do(PlayerActionRunner.ClaimMail(mail))) return false;
            ClaimedMail.Add(mail.Id);
            return true;
        }

        /// <summary>받을 것 없는 우편을 읽고 지우기 (행동 mail.read, R-214).</summary>
        public bool ReadMail(Mail mail)
        {
            if (mail?.Id == null || ClaimedMail.Contains(mail.Id) || !Do(PlayerActionRunner.ReadMail(mail))) return false;
            ClaimedMail.Add(mail.Id);
            return true;
        }

        /// <summary>
        /// 우편함을 다시 읽어 맞는 우편을 모두 바로 받는다 → 자원별 합 (닿지 않으면 null).
        /// 수입 받기 · 출석 직후에 쓴다: 서버 응답의 우편에는 id가 없으므로 우편함에서 id를 얻는다 (2026-11-16).
        /// </summary>
        public void ClaimMailWhere(Func<Mail, bool> match, Action<SortedDictionary<string, long>> done)
        {
            LoadMail(list =>
            {
                if (list == null) { done?.Invoke(null); return; }
                var sum = new SortedDictionary<string, long>(StringComparer.Ordinal);
                foreach (var m in list)
                    if (m.Amount > 0 && m.Resource != null && match(m) && ClaimMail(m))
                        sum[m.Resource] = (sum.TryGetValue(m.Resource, out var v) ? v : 0) + m.Amount;
                done?.Invoke(sum);
            });
        }

        /// <summary>이번 실행에서 받은 우편 (서버가 지우기 전에 다시 보여 두 번 받지 않게).</summary>
        public HashSet<string> ClaimedMail { get; } = new HashSet<string>();

        // ---- 마스터 가짜 계정 (R-181, 2026-12-03 사용자) ----
        private const string MasterReturnKey = "prefs.masterReturn";

        /// <summary>마스터가 만든 가짜 계정으로 플레이 중 (돌아갈 마스터 계정이 기기에 있음).</summary>
        public bool PlayingAlt => _saveStore.Exists(MasterReturnKey) && !string.IsNullOrEmpty(_saveStore.Read(MasterReturnKey));

        /// <summary>가짜 계정 기능을 쓸 수 있나: 서버(http)에 붙은 마스터.</summary>
        public bool CanUseAlts => IsMaster && Online is HttpOnlineService && !PlayingAlt;

        public void LoadAlts(Action<AltListResponse> done)
        {
            if (Online is HttpOnlineService http) http.GetAlts(done); else done?.Invoke(null);
        }

        public void CreateAlt(string nickname, Action<AltCreateResponse> done)
        {
            if (Online is HttpOnlineService http) http.CreateAlt(nickname, done); else done?.Invoke(null);
        }

        /// <summary>가짜 계정 지우기 (R-181): 됐으면 true, 서버가 거절하면 false, 닿지 않으면 null.</summary>
        public void DeleteAlt(string accountId, Action<bool?> done)
        {
            if (Online is HttpOnlineService http) http.DeleteAlt(accountId, done); else done?.Invoke(null);
        }

        /// <summary>
        /// 가짜 계정으로 바꿔 타기: 남은 기록을 올리고(못 올리면 "pending"), 서버에서 그 계정 토큰을 받아(마스터가 만든 계정만) 마스터 토큰은 기기에 따로 두고,
        /// 이 기기의 세이브 · 연결을 그 계정 것으로 비운다. done(null)이면 부르는 쪽이 다시 시작 → 그 계정의 서버 세이브를 받는다.
        /// </summary>
        public void SwitchToAlt(string altAccountId, Action<string> done)
        {
            if (!(Online is HttpOnlineService http) || PlayingAlt) { done?.Invoke("unavailable"); return; }
            Flush(_ =>
            {
                if (Link.Journal.Count > 0) { done?.Invoke("pending"); return; }
                http.SwitchToAlt(altAccountId, r =>
                {
                    if (r?.Token == null) { done?.Invoke("failed"); return; }
                    _saveStore.Write(MasterReturnKey, OnlineJson.Write(new OnlineLink { AccountId = Link.AccountId ?? http.AccountId, Token = Link.Token ?? http.Token }));
                    UseAccount(r.AccountId, r.Token);
                    done?.Invoke(null);
                });
            });
        }

        /// <summary>마스터 계정으로 돌아가기: 남은 기록을 올리고(못 올리면 "pending") 기기에 둔 마스터 토큰으로. done(null)이면 부르는 쪽이 다시 시작.</summary>
        public void ReturnToMaster(Action<string> done)
        {
            OnlineLink back = null;
            try { back = PlayingAlt ? OnlineJson.Read<OnlineLink>(_saveStore.Read(MasterReturnKey)) : null; } catch (Exception) { }
            if (back?.Token == null) { done?.Invoke("unavailable"); return; }
            Flush(_ =>
            {
                if (OnlineEnabled && Link.Journal.Count > 0) { done?.Invoke("pending"); return; }
                UseAccount(back.AccountId, back.Token);
                _saveStore.Write(MasterReturnKey, "");
                done?.Invoke(null);
            });
        }

        /// <summary>이 기기의 세이브 · 연결을 그 계정 것으로 비운다 (다음 시작에 그 계정의 서버 세이브를 받는다).</summary>
        private void UseAccount(string accountId, string token)
        {
            ClearSuspendedBattle();
            ResetSave();
            Link.AccountId = accountId;
            Link.Token = token;
            WriteLink();
            if (Online is HttpOnlineService http) http.Restore(accountId, token);
            Nickname = null;
            IsMaster = false;
        }

        private void KeepAccount()
        {
            if (Online is HttpOnlineService http) { Link.AccountId = http.AccountId; Link.Token = http.Token; }
            WriteLink();
        }

        private void Adopt(SyncResult r) => AdoptState(r.State, r.Revision);

        private void AdoptState(CampaignState state, long revision)
        {
            State = state;
            Link.Revision = revision;
            if (Online is HttpOnlineService http) { Link.AccountId = http.AccountId; Link.Token = http.Token; }
            _formation?.Rebase(state); // 고치던 편성은 그대로 (검토 7-33)
            KeepCodexSeenFor(Link.AccountId);
            Save();
            WriteLink();
        }

        private OnlineLink ReadLink()
        {
            try { return (_saveStore.Exists(OnlineLink.SaveKey) ? OnlineJson.Read<OnlineLink>(_saveStore.Read(OnlineLink.SaveKey)) ?? new OnlineLink() : new OnlineLink()).Upgrade(); }
            catch (Exception) { return new OnlineLink(); }
        }

        private void WriteLink() => _saveStore.Write(OnlineLink.SaveKey, OnlineJson.Write(Link));

        /// <summary>테마 문자열. 없는 키는 키를 그대로 (빠진 문구가 화면에서 보이도록).</summary>
        public string T(string key) => key != null && Defs.Strings.TryGetValue(key, out var s) ? s : key ?? "";

        public string T(string key, params object[] args) => string.Format(T(key), args);

        public string GeneralName(string generalId)
        {
            if (generalId == AvatarGeneral.GeneralId && !string.IsNullOrEmpty(Nickname)) return Nickname; // 닉네임 장수 (R-98)
            if (generalId != null && Defs.Generals.TryGetValue(generalId, out var g)) return T(g.NameKey);
            var opp = generalId == null ? null : Defs.Practice?.Opponent(generalId); // 연습 상대 (대결 연습)
            return opp != null ? T(opp.NameKey) : generalId ?? "?";
        }

        /// <summary>초상 · 차림에 쓸 장수 id: 연습 상대는 데이터의 얼굴 장수 (practice.json face), 나머지는 그대로.</summary>
        public string FaceId(string generalId)
        {
            var opp = generalId == null || Defs.Generals.ContainsKey(generalId) ? null : Defs.Practice?.Opponent(generalId);
            return opp?.Face ?? generalId;
        }

        public long Resource(string id) => new Wallet(State.Wallet).Get(id);

        /// <summary>
        /// 화면에 보이는 부대 이름 "제N부대" (기본 부대의 보유 순서 — 승급 부대는 번호를 차지하지 않는다). 내부 id(u01…)는 보이지 않게.
        /// 승급으로 갈라져 나온 부대는 맨 위 기본 부대 이름 + " ›" (예: "제1부대 ›"). 고용 부대는 "고용 부대".
        /// </summary>
        public string UnitLabel(string unitId)
        {
            if (Game.Flow.HireRules.IsHiredUnit(unitId)) return T("ui.unit.hired");
            var unit = State.FindUnit(unitId);
            if (unit == null) return unitId ?? "?";
            if (unit.UnitId == unit.TroopType && Defs.TroopTypes.TryGetValue(unit.TroopType ?? "", out var tt)) return T(tt.NameKey); // 병종 묶음 (army-v2.md)
            if (unit.ParentUnitId != null && State.FindUnit(unit.ParentUnitId) != null)
            {
                var top = unit;
                for (int guard = 0; guard < 8 && top.ParentUnitId != null && State.FindUnit(top.ParentUnitId) != null; guard++) top = State.FindUnit(top.ParentUnitId);
                return T("ui.unit.childLabel", UnitLabel(top.UnitId));
            }
            int n = 0;
            foreach (var u in State.Units)
            {
                if (u.ParentUnitId == null || State.FindUnit(u.ParentUnitId) == null) n++;
                if (u.UnitId == unitId) break;
            }
            return T("ui.unit.label", n);
        }

        public void Save() => Saves.Save(State);

        // ---- 전투 녹화 (replay.md, 기기에만) ----
        public ReplayRules ReplayRules { get; private set; }
        public ReplayService ReplayService { get; private set; }
        public ReplayLibrary Replays { get; private set; } = new ReplayLibrary();

        private Game.Battle.Model.Simulation.BattleResult _recentOf;
        private ReplayRecord _recentRecord;

        /// <summary>끝난 전투를 최근 녹화에 저절로 남긴다 (R-101, 같은 결과는 한 번만). flagMap = 깃발전 전장 맵.</summary>
        public ReplayRecord RecordRecent(SortiePlan plan, Game.Battle.Model.Simulation.BattleResult result, string flagMap = null)
        {
            if (ReferenceEquals(_recentOf, result)) return _recentRecord;
            var r = ReplayService.Capture(plan, result, Clock.UtcNow.ToUnixTimeSeconds(), flagMap);
            Replays.AddRecent(r, ReplayRules.RecentKeep);
            Replays.Write(_saveStore);
            _recentOf = result;
            _recentRecord = r;
            return r;
        }

        /// <summary>최근 녹화를 저장 목록으로 (한도를 넘으면 가장 오래된 저장을 지운다).</summary>
        /// <summary>재생 확인에서 다시 볼 수 없던 녹화를 표시해 둔다 (목록에서 흐리게, 14 시안). 이미 표시됐으면 그대로.</summary>
        public void MarkReplayUnplayable(string id)
        {
            var r = Replays.Find(id);
            if (r == null || r.Unplayable) return;
            r.Unplayable = true;
            Replays.Write(_saveStore);
        }

        // ---- 도감 NEW (13 시안): 새로 찾은 숨은 보상은 눌러 볼 때까지 NEW. 기기에 본 것 목록 ----
        private const string CodexSeenKey = "prefs.codexSeen", CodexSeenOwnerKey = "prefs.codexSeenOwner";
        private const string NoOwner = "-";
        private HashSet<string> _codexSeen;
        private HashSet<string> CodexSeen
        {
            get
            {
                if (_codexSeen != null) return _codexSeen;
                if (_saveStore.Exists(CodexSeenKey))
                    _codexSeen = new HashSet<string>(_saveStore.Read(CodexSeenKey).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                else
                {
                    // 처음: 이미 찾은 것은 본 것으로 (NEW가 한꺼번에 뜨지 않게)
                    _codexSeen = new HashSet<string>(State?.FoundSecrets ?? new List<string>());
                    _saveStore.Write(CodexSeenKey, string.Join(",", _codexSeen));
                }
                return _codexSeen;
            }
        }

        /// <summary>
        /// 본 것 목록은 계정의 것 (2026-12-06 검토 7-41): 다른 계정의 세이브를 받으면 그 계정이 이미 찾은 것을 본 것으로 다시 시작한다
        /// (예전에는 앞 계정이 본 id 때문에 새 계정에서 NEW가 빠졌다). 주인을 적기 전의 목록은 지금 계정 것으로 본다.
        /// </summary>
        private void KeepCodexSeenFor(string accountId)
        {
            if (string.IsNullOrEmpty(accountId)) return;
            string owner = _saveStore.Exists(CodexSeenOwnerKey) ? _saveStore.Read(CodexSeenOwnerKey) : null;
            if (owner == accountId) return;
            _saveStore.Write(CodexSeenOwnerKey, accountId);
            if (string.IsNullOrEmpty(owner)) return;
            _codexSeen = new HashSet<string>(State?.FoundSecrets ?? new List<string>());
            _saveStore.Write(CodexSeenKey, string.Join(",", _codexSeen));
        }

        public bool CodexIsNew(string secretId) => State != null && State.FoundSecrets.Contains(secretId) && !CodexSeen.Contains(secretId);
        public bool CodexHasNew { get { if (State == null) return false; foreach (var id in State.FoundSecrets) if (!CodexSeen.Contains(id)) return true; return false; } }
        public void SeeCodex(string secretId)
        {
            if (secretId == null || !CodexSeen.Add(secretId)) return;
            _saveStore.Write(CodexSeenKey, string.Join(",", CodexSeen));
        }

        public bool KeepReplay(string id)
        {
            if (!Replays.Keep(id, ReplayRules.MaxSaved)) return false;
            Replays.Write(_saveStore);
            return true;
        }

        // ---- 전투 이어하기 (R-55, 기기에만) ----
        /// <summary>하다 만 전투 (없으면 null).</summary>
        public SuspendedBattle SuspendedBattle { get; private set; }

        /// <summary>지금 병사 단위 전투를 이어하기 기록으로 남긴다 (R-171, 끝난 전투는 남기지 않는다). flagMap = 깃발전 맵.</summary>
        public void SuspendCrowdBattle(SortiePlan plan, Game.Battle.Model.Crowd.CrowdBattle battle, string flagMap)
        {
            var s = BattleResume.Capture(plan, battle, Clock.UtcNow.ToUnixTimeSeconds(), flagMap);
            if (s == null) return;
            SuspendedBattle = s;
            BattleResume.Write(_saveStore, s);
        }


        public void ClearSuspendedBattle()
        {
            SuspendedBattle = null;
            BattleResume.Clear(_saveStore);
        }

        public void DeleteReplay(string id)
        {
            if (Replays.Remove(id)) Replays.Write(_saveStore);
        }

        /// <summary>세이브를 지우고 새 게임 상태로.</summary>
        public void ResetSave()
        {
            State = StartingKitService.CreateNewGame(Defs);
            _formation = null;
            Saves.Save(State);
            // 도감 "본 것"도 새로 (새 게임 = 찾은 것 없음). 다음에 받는 세이브의 계정이 주인이 된다 (검토 7-41)
            _codexSeen = new HashSet<string>();
            _saveStore.Write(CodexSeenKey, "");
            _saveStore.Write(CodexSeenOwnerKey, NoOwner);
            // 서버와의 연결도 새로 (다음 시작에 서버 세이브를 받는다)
            Link = new OnlineLink();
            WriteLink();
        }

        /// <summary>출진 시드: 시간 서비스에서 (규칙 계산 밖, 리플레이는 시드가 결과에 남는다).</summary>
        public ulong NewSeed() => (ulong)Time.UtcNow.ToUnixTimeMilliseconds();
    }


    /// <summary>메인 화면 탭 하나 (main-screen.md 3장, `Ui/mainTabs.json`).</summary>
    public sealed class MainTabEntry
    {
        public const string Active = "active";
        public const string Hidden = "hidden";
        public const string File = "Ui/mainTabs.json";

        public string Id { get; private set; }
        public string NameKey { get; private set; }
        public string Status { get; private set; }
        /// <summary>줄: release(아래, 배포) / dev(그 위, 개발 빌드·마스터만).</summary>
        public string Row { get; private set; }
        public const string RowRelease = "release";
        public const string RowDev = "dev";
        /// <summary>아래 줄에 그리지 않고 위 아이콘(상점 · 우편 · 설정)으로만 여는 탭 (2026-11-16 사용자).</summary>
        public const string RowTop = "top";

        public static List<MainTabEntry> Load(IDataSource data)
        {
            var list = new List<MainTabEntry>();
            foreach (JObject t in (JArray)JObject.Parse(data.ReadText(File))["tabs"])
                list.Add(new MainTabEntry { Id = t.Value<string>("id"), NameKey = t.Value<string>("nameKey"), Status = t.Value<string>("status") ?? Active, Row = t.Value<string>("row") ?? RowRelease });
            return list;
        }
    }
}
