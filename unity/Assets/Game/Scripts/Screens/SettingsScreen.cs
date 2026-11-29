using System.Collections.Generic;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>닉네임 정하기 (공통 계정, 2~10자·글자·숫자·밑줄, 겹치면 안 됨). 입력을 멈추면 서버에 미리 확인해 "쓸 수 있음 / 이미 있음" (H7), 저장 때도 서버가 다시 확인.</summary>
    public sealed class NicknameScreen : GameScreen
    {
        private const float CheckDelay = 0.6f; // 입력을 멈추고 이만큼 지나면 묻는다
        private Text _check;
        private string _pending;
        private float _wait;
        private int _asked;
        /// <param name="notice">저장 실패 까닭 → 공통 토스트 (2026-11-20).</param>
        public NicknameScreen(string notice = null) { if (notice != null) Toast.Show(notice, bad: true); }

        public override void Tick(float deltaTime)
        {
            if (_pending == null || (_wait -= deltaTime) > 0f) return;
            string name = _pending.Trim();
            _pending = null;
            if (_check == null) return;
            if (name.Length == 0) { _check.text = ""; return; }
            if (Ctx.Nickname != null && string.Equals(name, Ctx.Nickname, System.StringComparison.OrdinalIgnoreCase)) { Show(T("ui.nickname.current"), Palette.TextDim); return; }
            int ask = ++_asked;
            Show(T("ui.nickname.checking"), Palette.TextDim);
            Ctx.CheckNickname(name, r =>
            {
                if (_check == null || ask != _asked) return; // 화면이 닫혔거나 더 새 입력이 있다
                if (r == null) _check.text = ""; // 서버가 없으면 저장 때 확인
                else if (r.Ok) Show(T("ui.nickname.available"), Palette.Good);
                else Show(T("ui.nickname." + r.Reason), Palette.Bad);
            });
        }

        private void Show(string text, Color color) { _check.text = text; _check.color = color; }

        public override void Build()
        {
            Ui.Column(Root, 16, 32);
            Ui.TitleBar(Root, T("ui.nickname.title"), () => Replace(new SettingsScreen()), infoGap: false);
            Ui.Label(Root, T("ui.nickname.note"), Ui.FontSmall, TextAnchor.MiddleLeft, Palette.TextDim);
            var input = Ui.TextInput(Root, Ctx.Nickname ?? T("ui.nickname.placeholder"), Game.Online.NicknameRules.Max, 110, 34);
            _check = Ui.Label(Root, "", Ui.FontSmall, TextAnchor.MiddleLeft, Palette.TextDim);
            input.onValueChanged.AddListener(text => { _pending = text; _wait = CheckDelay; });
            Ui.Size(Ui.Label(Root, "", Ui.FontSmall), flexibleHeight: 1);
            var row = Ui.Row(Root, "Buttons", Ui.ButtonHeight);
            Ui.Button(row, T("ui.nickname.save"), () => Ctx.SetNickname(input.text, Loading.Wrap<Game.Online.NicknameResponse>(r =>
            {
                if (Root == null) return;
                if (r != null && r.Ok) Replace(new SettingsScreen());
                else App.Show(new NicknameScreen(r == null ? T("ui.hire.failed") : T("ui.nickname." + r.Reason)));
            })));
        }
    }

    /// <summary>
    /// 설정 (15 시안): 한 페이지 + 구역 머리. 내 장수 · 계정(로그인 · 계정 번호 복사 · 로그아웃 · 계정 삭제 R-102) · 게임(난이도 · 시작 배속) · 소리(배경음 · 효과음) ·
    /// 알림(종류별) · 위치 · 구매(광고 제거 · 구매 복원) · 도움(안내 다시 · 문의 · 약관 · 버전) · 개발용(개발 빌드 · 마스터만: 서버 · 화면 스타일 · 세이브 위치 · 초기화).
    /// </summary>
    public sealed class SettingsScreen : GameScreen
    {
        private static readonly string[] NotifyKinds = { "attacked", "allyHelp", "incomeFull" };
        private bool _confirmReset;
        private Text _resetNote;
        private Text _serverNote;

        /// <param name="notice">결과 알림 → 공통 토스트 (2026-11-20: 위 글줄 대신).</param>
        public SettingsScreen(string notice = null, bool bad = false) { if (notice != null) Toast.Show(notice, bad); }

        public override void Build()
        {
            var (header, body, _) = Ui.PageLayout(Root, 0);
            Ui.TitleBar(header, T("ui.settings.header"), () => App.ShowMain(), infoGap: false);
            BuildMe(body);
            BuildAccount(body);
            BuildGame(body);
            BuildSound(body);
            BuildNotify(body);
            BuildLocation(body);
            BuildPurchase(body);
            BuildHelp(body);
            if (Ctx.DevToolsVisible) BuildDev(body);
        }

        private RectTransform Section(RectTransform body, string key)
        {
            Ui.Label(body, T("ui.settings.sec." + key), 24, TextAnchor.MiddleLeft, Palette.TextDim);
            return Ui.Card(body, key, 16, 6);
        }

        /// <summary>설정 줄: 아이콘 원 · 이름 (+ 작은 설명) · 오른쪽 칸.</summary>
        private RectTransform Line(RectTransform card, string icon, string name, string sub = null, Color? nameColor = null)
        {
            var row = Ui.Row(card, name, 90, 12);
            var dot = Ui.Rect(row, "Icon");
            Ui.Size(dot, 56, 56);
            Ui.Background(dot, new Color(0.9f, 0.86f, 0.78f)).sprite = UiShapes.Circle;
            var glyph = Ui.Label(dot, icon, 26, TextAnchor.MiddleCenter, Palette.Text);
            glyph.font = Ui.TitleFont; // 한자 아이콘은 제목 글꼴(본명조)에 있다
            Ui.Fill(glyph.rectTransform);
            var col = Ui.Rect(row, "Name");
            Ui.Size(col, flexibleWidth: 1);
            Ui.Column(col, 0, 0).childAlignment = TextAnchor.MiddleLeft;
            Ui.Label(col, name, 28, TextAnchor.MiddleLeft, nameColor);
            if (sub != null) Ui.Label(col, sub, 20, TextAnchor.MiddleLeft, Palette.TextDim);
            return row;
        }

        private Button Toggle(RectTransform row, bool on, System.Action flip)
        {
            var b = Ui.Button(row, T(on ? "ui.settings.on" : "ui.settings.off"), flip, 56, on ? Palette.Good : (Color?)null, 24);
            Ui.Size(b, width: 120);
            return b;
        }

        private void Arrow(RectTransform row, string text, System.Action go, bool enabled = true)
        {
            var b = Ui.Button(row, text, go, 60, fontSize: 24);
            Ui.Size(b, width: 210);
            Ui.SetEnabled(b, enabled);
        }

        // ---- 내 장수 ----
        private void BuildMe(RectTransform body)
        {
            var card = Ui.Card(body, "Me", 18, 6);
            var row = Ui.Row(card, "Row", 150, 16);
            var pic = Ui.Rect(row, "Pic");
            Ui.Size(pic, 140, 140);
            var me = Ctx.State.FindGeneral(Game.Flow.AvatarGeneral.GeneralId);
            new Portrait(pic, 140, true).Show(Game.Flow.AvatarGeneral.GeneralId, Ctx.GeneralName(Game.Flow.AvatarGeneral.GeneralId), Palette.Seal);
            var col = Ui.Rect(row, "Name");
            Ui.Size(col, flexibleWidth: 1);
            Ui.Column(col, 6, 0).childAlignment = TextAnchor.MiddleLeft;
            var name = Ui.Label(col, Ctx.Nickname ?? T("ui.settings.noNickname"), 40);
            var tags = Ui.Row(col, "Tags", 44, 8);
            Ui.Size(Ui.Tag(tags, T("ui.settings.rank", Ctx.State.LordLevel), Palette.Ally, 20, 40), width: 150);
            if (me != null) Ui.Size(Ui.Tag(tags, "Lv." + me.Level, new Color(0.16f, 0.13f, 0.1f), 20, 40), width: 110);
            var change = Ui.Button(row, T("ui.settings.change"), () => App.Show(new NicknameScreen()), 70, fontSize: 24);
            Ui.Size(change, width: 210);
            Ui.SetEnabled(change, Ctx.OnlineEnabled);
            if (Ctx.OnlineEnabled) Ctx.LoadProfile(p => { if (name != null && p != null && p.Nickname != null) name.text = p.Nickname; });
        }

        // ---- 계정 ----
        private void BuildAccount(RectTransform body)
        {
            var card = Section(body, "account");
            string method = Ctx.StartupRecord?.SignInMethod ?? "guest";
            bool guest = Ctx.IsGuestAccount;
            var signIn = Line(card, guest ? "客" : method == "apple" ? "A" : "G", T(guest ? "ui.signIn.method.guest" : "ui.signIn.method." + (method == "guest" ? "google" : method)), guest ? T("ui.settings.guestNote") : null);
            Ui.Size(Ui.Tag(signIn, guest ? T("ui.settings.guest") : T("ui.settings.linked"), guest ? Palette.TextDim : Palette.Good, 20, 44), width: 160);
            if (guest && Ctx.OnlineEnabled)
            {
                // 구글 연동 (R-105): 기기를 바꾸거나 앱을 지워도 이어서 할 수 있게 (추천)
                var link = Line(card, "連", T("ui.settings.linkGoogle"), T("ui.settings.linkGoogleSub"), Palette.Good);
                Arrow(link, T("ui.settings.recommend"), LinkGoogle);
            }
            if (Ctx.OnlineEnabled && Ctx.AccountId != null)
            {
                var id = Line(card, "番", T("ui.settings.accountId"), Ctx.AccountId);
                Arrow(id, T("ui.settings.copy"), () => { GUIUtility.systemCopyBuffer = Ctx.AccountId; Replace(new SettingsScreen(T("ui.settings.copied"))); });
            }
            var logout = Line(card, "出", T("ui.settings.logout"));
            Arrow(logout, "›", ConfirmLogout);
            var del = Line(card, "削", T("ui.settings.deleteAccount"), T("ui.settings.irreversible"), Palette.Bad);
            Arrow(del, "›", DeleteDialog, Ctx.OnlineEnabled);
        }

        /// <summary>
        /// 로그아웃 (R-105): 게스트는 경고 + 구글 연동 추천 ("이 기기에만 저장돼 다시 찾을 수 없음"), 연동된 계정은 확인만.
        /// 로그아웃하면 이 기기의 계정 · 세이브를 지우고 처음 화면으로.
        /// </summary>
        private void ConfirmLogout()
        {
            if (Ctx.IsGuestAccount && Ctx.OnlineEnabled)
                Ui.Confirm(Root, T("ui.settings.guestLogoutTitle"), T("ui.settings.guestLogoutBody"), T("ui.settings.linkGoogleFirst"), LinkGoogle,
                    (T("ui.settings.logoutAnyway"), () => DoLogout(false)), (T("ui.common.cancel"), () => { }));
            else
                Ui.Confirm(Root, T("ui.settings.logout"), T("ui.settings.logoutBody"), T("ui.settings.logout"), () => DoLogout(false), (T("ui.common.cancel"), () => { }));
        }

        private void DoLogout(bool force)
        {
            Ctx.LogOut(force, Loading.Wrap<bool>(ok =>
            {
                if (ok) { App.Reboot(); return; }
                // 올리지 못한 기록이 있다: 그래도 지울지 묻는다
                Ui.Confirm(Root, T("ui.settings.logout"), T("ui.settings.logoutPending"), T("ui.settings.logoutAnyway"), () => DoLogout(true), (T("ui.common.cancel"), () => { }));
            }));
        }

        private void LinkGoogle() => LinkFlow.Run(App, Ctx, () => Root, reason => new SettingsScreen(T("ui.settings.link." + reason)));

        /// <summary>계정 삭제 확인 창: 사라지는 것 · 7일 유예 · "삭제"를 입력해야 [삭제] 켜짐 (R-102).</summary>
        private void DeleteDialog()
        {
            var dim = Ui.Rect(Root, "DeleteDim");
            dim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Fill(dim);
            Ui.Background(dim, new Color(0.08f, 0.06f, 0.05f, 0.6f));
            dim.SetAsLastSibling();
            var box = Ui.Rect(dim, "Box");
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.sizeDelta = new Vector2(960, 820);
            Ui.Round(Ui.Background(box, Palette.Background));
            var outline = box.gameObject.AddComponent<Outline>();
            outline.effectColor = Palette.Bad;
            outline.effectDistance = new Vector2(4, -4);
            Ui.Column(box, 14, 36);
            Ui.Size(Ui.Label(box, T("ui.settings.delete.title"), 44, TextAnchor.MiddleCenter, Palette.Bad), 80);
            Ui.Label(box, T("ui.settings.delete.lost"), 24, TextAnchor.MiddleLeft, Palette.Text);
            Ui.Label(box, T("ui.settings.delete.grace", Game.Online.AccountDeletion.GraceSeconds / 86400), 24, TextAnchor.MiddleLeft, Palette.Good);
            Ui.Label(box, T("ui.settings.delete.type"), 22, TextAnchor.MiddleLeft, Palette.TextDim);
            var input = Ui.TextInput(box, T("ui.settings.delete.word"), 10, 90, 30);
            var row = Ui.Row(box, "Buttons", 96, 16);
            Ui.Button(row, T("ui.common.cancel"), () => Object.Destroy(dim.gameObject), 96, fontSize: 28);
            var go = Ui.Button(row, T("ui.settings.delete.button"), () =>
            {
                var end = Loading.Begin(); // 삭제 요청 → 로그아웃까지 한 번에 (H5)
                Ctx.RequestAccountDeletion(r =>
                {
                    if (r == null || !r.Ok) { end(); Replace(new SettingsScreen(T("ui.hire.failed"), bad: true)); return; }
                    Ctx.LogOut(true, _ => { end(); App.Reboot(); }); // 토큰까지 지워야 다시 시작할 때 /me가 삭제를 취소하지 않는다 (7일 안에 직접 로그인해야 취소)
                });
            }, 96, Palette.Danger, 28);
            Ui.SetEnabled(go, false);
            input.onValueChanged.AddListener(v => Ui.SetEnabled(go, v.Trim() == T("ui.settings.delete.word")));
        }

        // ---- 게임 ----
        private void BuildGame(RectTransform body)
        {
            var card = Section(body, "game");
            var diff = Line(card, "難", T("ui.settings.difficulty"));
            string current = Ctx.State.Difficulty ?? "normal";
            var levels = new List<(string, string)>();
            foreach (var id in Ctx.Defs.Ai.SettingShift.Keys) levels.Add((id, T("ui.difficulty." + id)));
            Ui.MinorTabs(diff, levels, current, id => { Ctx.Do(Game.Flow.PlayerActionRunner.SetDifficulty(id)); Replace(new SettingsScreen()); }, fill: false);
            Ui.Label(card, T("ui.settings.difficultyNote." + current), 20, TextAnchor.MiddleLeft, Palette.TextDim);
            var speed = Line(card, "速", T("ui.settings.battleSpeed"));
            Ui.MinorTabs(speed, new[] { ("1", "×1"), ("2", "×2"), ("4", "×4") }, Ctx.DefaultBattleSpeed.ToString(), id => { Ctx.SetDefaultBattleSpeed(int.Parse(id)); Replace(new SettingsScreen()); }, fill: false);
        }

        // ---- 소리 ----
        private void BuildSound(RectTransform body)
        {
            var card = Section(body, "sound");
            Volume(card, "樂", T("ui.settings.bgm"), Ctx.BgmVolume, Ctx.SetBgmVolume);
            Volume(card, "音", T("ui.settings.sfx"), Ctx.SfxVolume, v => { Ctx.SetSfxVolume(v); Sfx.Play("click"); });
        }

        /// <summary>막대 조절: 아이콘 = 음소거, − 막대 + , 값.</summary>
        private void Volume(RectTransform card, string icon, string name, int value, System.Action<int> set)
        {
            var row = Ui.Row(card, name, 80, 10);
            var mute = Ui.Button(row, icon, () => { set(value == 0 ? 100 : 0); Replace(new SettingsScreen()); }, 64, value == 0 ? Palette.Card : (Color?)null, 28);
            Ui.Size(mute, width: 70);
            var muteText = mute.GetComponentInChildren<Text>();
            if (muteText != null) { muteText.font = Ui.TitleFont; if (value == 0) muteText.color = Palette.TextDim; }
            Ui.Size(Ui.Label(row, name, 26), width: 140);
            Ui.Size(Ui.Button(row, "−", () => { set(value - 10); Replace(new SettingsScreen()); }, 60, fontSize: 30), width: 70);
            var g = Ui.Gauge(row, Palette.Ally, 22);
            Ui.Size(g.parent, flexibleWidth: 1);
            Ui.SetGauge(g, value / 100f);
            Ui.Size(Ui.Button(row, "+", () => { set(value + 10); Replace(new SettingsScreen()); }, 60, fontSize: 30), width: 70);
            Ui.Size(Ui.Label(row, value.ToString(), 24, TextAnchor.MiddleRight), width: 60);
        }

        // ---- 알림 ----
        private void BuildNotify(RectTransform body)
        {
            var card = Section(body, "notify");
            foreach (var k in NotifyKinds)
            {
                string kind = k;
                bool on = Ctx.NotifyOn(kind);
                var row = Line(card, "鈴", T("ui.settings.notify." + kind), T("ui.settings.notifySub." + kind));
                Toggle(row, on, () => { var end = Loading.Begin(); Ctx.SetNotify(kind, !on, () => { end(); Replace(new SettingsScreen()); }); }); // 서버 저장을 기다림 (H5)
            }
            Ui.Label(card, T("ui.settings.notifyNote"), 20, TextAnchor.MiddleLeft, Palette.TextDim);
        }

        // ---- 위치 ----
        private void BuildLocation(RectTransform body)
        {
            var card = Section(body, "location");
            bool available = Ctx.Location != null && Ctx.Location.IsAvailable;
            var row = Line(card, "地", T("ui.settings.locationPerm"), T("ui.settings.locationSub"));
            Ui.Size(Ui.Tag(row, T(available ? "ui.settings.allowed" : "ui.settings.off"), available ? Palette.Good : Palette.TextDim, 20, 44), width: 130);
            // 권한은 기기 설정에서만 바꿀 수 있다 (한 번 거절하면 앱이 다시 묻지 못함) → [기기 설정 ›]
            Arrow(row, T("ui.settings.osSettings"), OpenAppSettings);
        }

        /// <summary>이 앱의 기기 설정 화면 (안드로이드: 앱 정보 → 권한, iOS: 설정 앱의 이 앱). 에디터에서는 없음.</summary>
        public static void OpenAppSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", "package:" + Application.identifier))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri))
                {
                    intent.Call<AndroidJavaObject>("addFlags", 0x10000000); // FLAG_ACTIVITY_NEW_TASK
                    activity.Call("startActivity", intent);
                }
            }
            catch (System.Exception e) { Debug.LogException(e); }
#elif UNITY_IOS && !UNITY_EDITOR
            Application.OpenURL("app-settings:");
#else
            Debug.Log("기기 설정 열기 — 에디터에서는 없음 (폰에서 앱 정보 → 권한)");
#endif
        }

        // ---- 구매 ----
        private void BuildPurchase(RectTransform body)
        {
            var card = Section(body, "purchase");
            long now = Ctx.Clock.UtcNow.ToUnixTimeSeconds();
            bool adFree = Ctx.State.AdFreeForever || Ctx.State.AdFreeUntilUnixSeconds > now;
            var ad = Line(card, "広", T("ui.settings.adFree"));
            if (adFree) Ui.Size(Ui.Tag(ad, T("ui.settings.inUse"), Palette.Good, 20, 44), width: 160);
            else Arrow(ad, T("ui.settings.toShop"), () => App.ShowMain("shop"));
            var restore = Line(card, "復", T("ui.settings.restore"));
            Arrow(restore, "›", () =>
            {
                if (Ctx.Store == null) return;
                var end = Loading.Begin(); // 스토어 확인 → 서버 복원까지 (H5)
                Ctx.Store.RestorePurchases(list => { end(); Replace(new SettingsScreen(T("ui.settings.restored", list?.Count ?? 0))); });
            }, Ctx.Store != null && Ctx.Store.IsAvailable);
        }

        // ---- 도움 ----
        private void BuildHelp(RectTransform body)
        {
            var card = Section(body, "help");
            var guides = Line(card, "導", T("ui.settings.guidesAgain"));
            Arrow(guides, "›", () =>
            {
                bool ok = Ctx.Do(Game.Flow.PlayerActionRunner.ResetGuides());
                Replace(new SettingsScreen(T(ok ? "ui.settings.guidesReset" : "ui.settings.guidesNone")));
            });
            foreach (var k in new[] { "contact", "terms", "privacy", "locationTerms" })
            {
                string key = k;
                Ctx.Startup.Links.TryGetValue(key, out var url);
                var row = Line(card, key == "contact" ? "問" : "約", T("ui.settings." + key));
                Arrow(row, string.IsNullOrEmpty(url) ? T("ui.settings.soon") : "›", () =>
                {
                    if (key == "contact" && Ctx.AccountId != null) GUIUtility.systemCopyBuffer = Ctx.AccountId; // 문의에 계정 번호가 같이 가게
                    Application.OpenURL(url);
                }, !string.IsNullOrEmpty(url));
            }
            var ver = Line(card, "版", T("ui.settings.versionLine"));
            Ui.Size(Ui.Label(ver, Application.version, 24, TextAnchor.MiddleRight, Palette.TextDim), width: 200);
        }

        // ---- 개발용 (개발 빌드 · 마스터만) ----
        private void BuildDev(RectTransform body)
        {
            var card = Section(body, "dev");
            var outline = card.gameObject.AddComponent<Outline>();
            outline.effectColor = Palette.TextDim;
            outline.effectDistance = new Vector2(3, -3);
            Ui.Size(Ui.Tag(card, T("ui.settings.devOnly"), Palette.TextDim, 20, 40), width: 360);

            string now = T("ui.settings.mode." + Ctx.OnlineMode) + (Ctx.OnlineMode == Game.Online.OnlineConfig.Http ? "  " + Ctx.OnlineUrl : "");
            Ui.Label(card, T("ui.settings.server") + "  " + Ui.Colored(now, Palette.TextDim), 24);
            var url = Ui.TextInput(card, "http://192.168.0.10:5000", 80, 80, 26);
            url.text = Ctx.OnlineOverride?.Url ?? Ctx.OnlineUrl ?? "";
            var modes = Ui.Row(card, "Modes", 80, 8);
            Ui.Button(modes, T("ui.settings.mode.off"), () => ApplyServer(Game.Online.OnlineConfig.Off, null), 80, fontSize: 24);
            Ui.Button(modes, T("ui.settings.mode.fake"), () => ApplyServer(Game.Online.OnlineConfig.Fake, null), 80, fontSize: 24);
            Ui.Button(modes, T("ui.settings.mode.http"), () => ApplyServer(Game.Online.OnlineConfig.Http, url.text.Trim()), 80, fontSize: 24);
            _serverNote = Ui.Label(card, T("ui.settings.serverNote"), 20, TextAnchor.MiddleLeft, Palette.TextDim);

            Ui.Label(card, T("ui.settings.style"), 24);
            var styles = Ui.Row(card, "Styles", 80, 8);
            foreach (var kv in UiStyle.Available)
            {
                string id = kv.Key;
                Ui.Button(styles, T(kv.Value), () => { Ctx.SetStyleOverride(id); App.Reboot(); }, 80, id == UiStyle.Current ? Palette.ButtonActive : (Color?)null, 24);
            }

            var save = Line(card, "存", T("ui.settings.savePath"), Application.persistentDataPath);
            Arrow(save, T("ui.settings.copy"), () => { GUIUtility.systemCopyBuffer = Application.persistentDataPath; Replace(new SettingsScreen(T("ui.settings.copied"))); });
            foreach (var kv in Ctx.ServiceChoices) Ui.Label(card, kv.Key + ": " + kv.Value, 20, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Button(card, T("ui.settings.reset"), OnReset, 80, Palette.Danger, 26);
            _resetNote = Ui.Label(card, "", 22, TextAnchor.MiddleLeft, Palette.TextDim);
        }

        /// <summary>고른 서버 연결을 저장하고 처음부터 다시 시작한다.</summary>
        private void ApplyServer(string mode, string url)
        {
            if (mode == Game.Online.OnlineConfig.Http && (string.IsNullOrEmpty(url) || !(url.StartsWith("http://") || url.StartsWith("https://"))))
            {
                _serverNote.text = Ui.Colored(T("ui.settings.serverBadUrl"), Palette.Bad);
                return;
            }
            Ctx.SetOnlineOverride(mode, url);
            App.Reboot();
        }

        private void OnReset()
        {
            if (!_confirmReset)
            {
                _confirmReset = true;
                _resetNote.text = T("ui.settings.resetConfirm");
                return;
            }
            Ctx.ResetSave();
            _confirmReset = false;
            _resetNote.text = T("ui.settings.resetDone");
        }
    }

    /// <summary>
    /// 내 정보 (좌상단 사진을 누름, 2026-11-29 사용자: 글보다 아이콘): 사진 · 닉네임 · [바꾸기] 한 줄 (계급 · Lv 꼬리표는 닉네임 아래) ·
    /// 계정(게스트 / 연동 꼬리표 · 게스트면 [구글 계정 연동] · 계정 번호 [복사]) · 기록 칸 셋(아이콘 · 큰 값 · 작은 이름: 장수 · 플레이 시간 · 처음 시작) · 타이틀 오른쪽 설정 톱니.
    /// </summary>
    public sealed class ProfileScreen : GameScreen
    {
        /// <param name="notice">결과 알림 → 공통 토스트 (2026-11-20).</param>
        public ProfileScreen(string notice = null) { if (notice != null) Toast.Show(notice); }

        public override void Build()
        {
            Ctx.EnsureAvatar(); // 닉네임 장수 (장수 수 · Lv)
            var (header, body, _) = Ui.PageLayout(Root, 0);
            var right = Ui.TitleBar(header, T("ui.profile.title"), () => App.ShowMain(), infoGap: false);
            Ui.IconButton(right, "settings", "⚙", () => Replace(new SettingsScreen()));

            // 사진 · 닉네임 · [바꾸기] 한 줄
            var card = Ui.Card(body, "Me", 24, 10);
            var row = Ui.Row(card, "Row", 180, 20);
            var rh = row.GetComponent<HorizontalLayoutGroup>();
            rh.childForceExpandHeight = false; // [바꾸기]가 줄 높이만큼 늘지 않게 (캡처 2026-11-29)
            rh.childAlignment = TextAnchor.MiddleLeft;
            ProfilePhoto.Make(Ctx, row, 170);
            var col = Ui.Rect(row, "Info");
            Ui.Size(col, flexibleWidth: 1);
            Ui.Column(col, 8, 0).childAlignment = TextAnchor.MiddleLeft;
            var name = Ui.Label(col, Ctx.Nickname ?? T("ui.settings.noNickname"), 44);
            var tags = Ui.Row(col, "Tags", 44, 8);
            tags.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false; // 꼬리표끼리 붙여서
            Ui.Tag(tags, T("ui.settings.rank", Ctx.State.LordLevel), Palette.Ally, 20, 40);
            var me = Ctx.State.FindGeneral(Game.Flow.AvatarGeneral.GeneralId);
            if (me != null) Ui.Tag(tags, "Lv." + me.Level, new Color(0.16f, 0.13f, 0.1f), 20, 40);
            var change = Ui.SecondaryButton(row, T("ui.settings.change"), () => App.Show(new NicknameScreen()), 84, 26);
            Ui.Size(change, width: 180).flexibleWidth = 0;
            Ui.SetEnabled(change, Ctx.OnlineEnabled);
            if (Ctx.OnlineEnabled) Ctx.LoadProfile(p => { if (name != null && p?.Nickname != null) name.text = p.Nickname; });

            // 계정: 꼬리표 하나 + (게스트면) 연동 버튼 · 계정 번호 [복사]
            var acc = Ui.Card(body, "Account", 18, 10);
            bool guest = Ctx.IsGuestAccount;
            var login = Ui.Row(acc, "Login", 56, 12);
            login.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Ui.Tag(login, T(guest ? "ui.settings.guest" : "ui.settings.linked"), guest ? Palette.TextDim : Palette.Good, 22, 48);
            if (guest) Ui.Size(Ui.Label(login, T("ui.settings.guestNote"), 22, TextAnchor.MiddleLeft, Palette.TextDim), 56, -1, -1, 1);
            if (guest && Ctx.OnlineEnabled)
                Ui.Button(acc, T("ui.settings.linkGoogleFirst"), () => LinkFlow.Run(App, Ctx, () => Root, r => new ProfileScreen(T("ui.settings.link." + r))), 80, Palette.Good, 26)
                    .GetComponentInChildren<Text>().color = Ui.OnAccent;
            if (Ctx.AccountId != null)
            {
                var id = Ui.Row(acc, "Id", 64, 10);
                Ui.Size(Ui.Label(id, Ui.Colored(Ctx.AccountId, Palette.TextDim), 22), flexibleWidth: 1);
                Ui.Size(Ui.SecondaryButton(id, T("ui.settings.copy"), () => { GUIUtility.systemCopyBuffer = Ctx.AccountId; App.Show(new ProfileScreen(T("ui.settings.copied"))); }, 60, 22), width: 140);
            }

            // 기록 칸 셋: 아이콘 · 큰 값 · 작은 이름
            var rec = Ui.Row(body, "Records", 220, 14);
            long play = Ctx.PlaySeconds;
            Tile(rec, "ico.group", Ctx.State.Generals.Count.ToString(), T("ui.profile.generals"));
            Tile(rec, "ico.march", T("ui.profile.hoursMinutes", play / 3600, play % 3600 / 60), T("ui.profile.playTime"));
            long since = Ctx.StartupRecord?.TermsAcceptedAtUnixSeconds ?? 0;
            Tile(rec, "ico.flag", since > 0 ? System.DateTimeOffset.FromUnixTimeSeconds(since).ToLocalTime().ToString("yyyy.MM.dd") : "-", T("ui.profile.since"));
        }

        /// <summary>기록 칸: 위 아이콘(코드 그림, 먹색) · 가운데 큰 값 · 아래 작은 이름.</summary>
        private static void Tile(RectTransform row, string icon, string value, string label)
        {
            var card = Ui.Card(row, "Tile_" + icon, 14, 4);
            Ui.Size(card, 220, flexibleWidth: 1);
            card.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            var holder = Ui.Rect(card, "Icon");
            Ui.Size(holder, 64);
            var pic = Ui.Rect(holder, "Pic");
            pic.anchorMin = pic.anchorMax = new Vector2(0.5f, 0.5f);
            pic.sizeDelta = new Vector2(60, 60);
            var img = Ui.Background(pic, Palette.Text);
            img.sprite = SegmentArt.Icon(icon);
            img.preserveAspect = true;
            img.raycastTarget = false;
            var v = Ui.Label(card, value, 30, TextAnchor.MiddleCenter);
            v.fontStyle = FontStyle.Bold;
            Ui.Size(v, 48);
            Ui.Size(Ui.Label(card, label, 20, TextAnchor.MiddleCenter, Palette.TextDim), 34);
        }
    }

    /// <summary>
    /// 구글 연동 흐름 (R-105): 연동 → 결과 화면. 그 구글에 이미 진행이 있으면(taken) "그 계정으로 바꿀까요?" — 바꾸면 이 기기의 게스트 진행을 지우고
    /// 구글로 다시 시작해 그 계정의 진행을 받는다 (두 진행을 섞지 않는다, 2026-11-15 폰 확인).
    /// </summary>
    internal static class LinkFlow
    {
        public static void Run(Game.Unity.Boot.GameApp app, Game.Unity.Boot.GameContext ctx, System.Func<RectTransform> root, System.Func<string, GameScreen> result)
        {
            ctx.LinkGoogle(Loading.Wrap<string>(reason =>
            {
                if (reason != Game.Online.LinkReasons.Taken) { app.Show(result(reason)); return; }
                Ui.Confirm(root(), ctx.T("ui.settings.switch.title"), ctx.T("ui.settings.switch.body"), ctx.T("ui.settings.switch.yes"),
                    () => ctx.SwitchToGoogle(Loading.Wrap(() => app.Reboot())), (ctx.T("ui.common.cancel"), () => { }));
            }));
        }
    }
}
