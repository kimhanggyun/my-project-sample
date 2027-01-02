using System.Collections.Generic;
using Game.Unity.Boot;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 닉네임 바꾸기 창 (2027-01-02 사용자 시안: 한 화면 → 작은 창): 입력 · 글자 수 · 쓸 수 있는지 (입력을 멈추면 서버에 묻는다) · [취소] [저장].
    /// 안 되는 이름이면 까닭을 입력 칸 아래에 보이고 창은 그대로, 되면 내 정보를 새 이름으로 다시 그린다.
    /// </summary>
    internal sealed class NicknamePopup : MonoBehaviour
    {
        private const float CheckDelay = 0.6f; // 입력을 멈추고 이만큼 지나면 묻는다
        private GameContext _ctx;
        private Text _check;
        private string _pending;
        private float _wait;
        private int _asked;

        public static void Open(GameApp app)
        {
            var ctx = app.Context;
            var (page, close) = PopupBox.Open(app, 940, 500);
            var me = page.gameObject.AddComponent<NicknamePopup>();
            me._ctx = ctx;
            Ui.Column(page, 14, 40);
            var t = Ui.Label(page, ctx.T(ctx.Nickname == null ? "ui.top.setNickname" : "ui.nickname.title"), 40, TextAnchor.MiddleCenter);
            t.font = Ui.TitleFont; Ui.Size(t, 66);
            int max = Game.Online.NicknameRules.Max;
            var input = Ui.TextInput(page, ctx.T("ui.nickname.placeholder"), max, 96, 34);
            input.text = ctx.Nickname ?? "";
            input.textComponent.rectTransform.offsetMax = new Vector2(-130, 0);
            var count = Ui.Label(input.transform, "", 24, TextAnchor.MiddleRight, Palette.TextDim);
            count.raycastTarget = false;
            Ui.Fill(count.rectTransform); count.rectTransform.offsetMax = new Vector2(-24, 0);
            void Count(string text) => count.text = text.Length + " / " + max;
            Count(input.text);
            me._check = Ui.Label(page, "", 26, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Size(me._check, 38);
            Ui.Size(Ui.Label(page, ctx.T("ui.nickname.rule", Game.Online.NicknameRules.Min, max), 24, TextAnchor.MiddleLeft, Palette.TextDim), 38);
            input.onValueChanged.AddListener(text => { Count(text); me._pending = text; me._wait = CheckDelay; me._asked++; me.Show("", Palette.TextDim); });
            var row = Ui.Row(page, "Buttons", 92, 16);
            Ui.Size(Ui.SecondaryButton(row, ctx.T("ui.common.cancel"), close, 92, 28), 92, 0).flexibleWidth = 1;
            Ui.Size(Ui.PrimaryButton(row, ctx.T("ui.nickname.save"), () => me.Save(app, input.text.Trim(), close), 92, 30), 92, 0).flexibleWidth = 1;
        }

        private void Save(GameApp app, string name, System.Action close)
        {
            if (name.Length == 0) { Show(_ctx.T("ui.nickname.badName"), Palette.Bad); return; }
            if (name == _ctx.Nickname) { close(); return; }
            _pending = null; _asked++; // 저장 중에는 묻던 답을 버린다
            _ctx.SetNickname(name, Loading.Wrap<Game.Online.NicknameResponse>(r =>
            {
                if (this == null) return; // 창이 닫힘
                if (r == null) Toast.Error(_ctx, _ctx.T("ui.hire.failed"));
                else if (!r.Ok) Show(_ctx.T("ui.nickname." + r.Reason), Palette.Bad);
                else app.Show(new ProfileScreen(_ctx.T("ui.nickname.saved")));
            }));
        }

        private void Update()
        {
            if (_pending == null || (_wait -= Time.unscaledDeltaTime) > 0f) return;
            string name = _pending.Trim();
            _pending = null;
            if (name.Length == 0) return;
            if (_ctx.Nickname != null && string.Equals(name, _ctx.Nickname, System.StringComparison.OrdinalIgnoreCase)) { Show(_ctx.T("ui.nickname.current"), Palette.TextDim); return; }
            int ask = ++_asked;
            Show(_ctx.T("ui.nickname.checking"), Palette.TextDim);
            _ctx.CheckNickname(name, r =>
            {
                if (this == null || ask != _asked) return; // 창이 닫혔거나 더 새 입력이 있다
                if (r == null) Show("", Palette.TextDim); // 서버가 없으면 저장 때 확인
                else if (r.Ok) Show(_ctx.T("ui.nickname.available"), Palette.Good);
                else Show(_ctx.T("ui.nickname." + r.Reason), Palette.Bad);
            });
        }

        private void Show(string text, Color color) { _check.text = text; _check.color = color; }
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
        public SettingsScreen(string notice = null, bool bad = false)
        {
            if (notice != null) Toast.Show(notice, bad);
            _fresh = !_redraw;
            _redraw = false;
        }

        /// <summary>
        /// 값만 바꿔 다시 그릴 때 (볼륨 [−][+] · 스위치 · 탭 고르기): 프로필 · 알림 설정을 서버에 다시 묻지 않는다 — 화면을 처음 열 때만 묻는다
        /// (예전에는 다시 그릴 때마다 요청 2번, 2026-12-06 검토 7-34).
        /// </summary>
        private static bool _redraw;
        private readonly bool _fresh;
        private void Redraw() { _redraw = true; Replace(new SettingsScreen()); }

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

        /// <summary>
        /// 설정 줄 (2026-11-29 사용자: 아이콘 위주): 아이콘 원(한자 낙관) · 이름 (+ 꼭 필요한 작은 글) · 오른쪽 꼬리표(mark) · ›.
        /// go가 있으면 줄 전체를 누르고 오른쪽 끝에 ›(빈 버튼 대신). enabled가 아니면 흐리게 · 안 눌림.
        /// </summary>
        private RectTransform Line(RectTransform card, string icon, string name, string sub = null, Color? nameColor = null, System.Action go = null, bool enabled = true, string mark = null, Color? markColor = null)
        {
            var row = Ui.Row(card, name, 90, 12);
            var rh = row.GetComponent<HorizontalLayoutGroup>();
            rh.childAlignment = TextAnchor.MiddleLeft;
            // 남는 너비는 이름 칸만 (꼬리표가 줄 가운데 뜨던 것), 스위치 · 버튼은 제 높이 (캡처 2026-11-29)
            rh.childForceExpandWidth = false;
            rh.childForceExpandHeight = false;
            var dot = Ui.Rect(row, "Icon");
            Ui.Size(dot, 56, 56).flexibleWidth = 0;
            Ui.Background(dot, new Color(0.9f, 0.86f, 0.78f)).sprite = UiShapes.Circle;
            if (icon != null && icon.StartsWith("ico."))
            {
                // 그림 아이콘 (2026-12-13 사용자: 한자 아이콘 대신 그림 — 화면에 한자를 쓰지 않음)
                var pic = Ui.Rect(dot, "Pic");
                pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 0.5f);
                pic.sizeDelta = new Vector2(32, 32);
                var img = Ui.Background(pic, enabled ? (nameColor ?? Palette.Text) : Palette.TextDim);
                img.sprite = SegmentArt.Icon(icon);
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            else
            {
                var glyph = Ui.Label(dot, icon, 26, TextAnchor.MiddleCenter, enabled ? Palette.Text : Palette.TextDim);
                glyph.font = Ui.TitleFont;
                Ui.Fill(glyph.rectTransform);
            }
            var col = Ui.Rect(row, "Name");
            Ui.Size(col, flexibleWidth: 1);
            Ui.Column(col, 0, 0).childAlignment = TextAnchor.MiddleLeft;
            Ui.Label(col, name, 28, TextAnchor.MiddleLeft, enabled ? nameColor : Palette.TextDim);
            if (sub != null) Ui.Label(col, sub, 20, TextAnchor.MiddleLeft, Palette.TextDim);
            // 꼬리표 줄은 안 글자의 늘어남을 물려받아 남는 너비를 나눠 받는다 → 0으로 막아 오른쪽에 붙임 (캡처 2026-11-29)
            if (mark != null) Ui.Tag(row, mark, markColor ?? Palette.TextDim, 20, 44).GetComponent<LayoutElement>().flexibleWidth = 0;
            if (go != null) Tappable(row, go, enabled);
            return row;
        }

        /// <summary>줄 전체를 누르게 하고 오른쪽 끝에 › (꾸밈 없는 흐린 글자).</summary>
        private static void Tappable(RectTransform row, System.Action go, bool enabled = true)
        {
            var hit = Ui.Background(row, new Color(0, 0, 0, 0));
            var b = row.gameObject.AddComponent<Button>();
            b.targetGraphic = hit;
            b.interactable = enabled;
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); go(); });
            Ui.Size(Ui.Label(row, "›", 44, TextAnchor.MiddleRight, Palette.TextDim), 90, 40).flexibleWidth = 0;
        }

        /// <summary>오른쪽 작은 버튼 (복사처럼 그 자리에서 끝나는 것만).</summary>
        private static void Small(RectTransform row, string text, System.Action act) =>
            Ui.Size(Ui.SecondaryButton(row, text, act, 60, 22), width: 130).flexibleWidth = 0;

        // ---- 내 장수: 사진 · 닉네임 · 꼬리표 한 줄, 누르면 내 정보 (닉네임 바꾸기 · 계정 번호는 거기서) ----
        private void BuildMe(RectTransform body)
        {
            var card = Ui.Card(body, "Me", 16, 6);
            var row = Ui.Row(card, "Row", 130, 16);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            ProfilePhoto.Make(Ctx, row, 120);
            var col = Ui.Rect(row, "Name");
            Ui.Size(col, flexibleWidth: 1);
            Ui.Column(col, 6, 0).childAlignment = TextAnchor.MiddleLeft;
            var name = Ui.Label(col, Ctx.Nickname ?? T("ui.settings.noNickname"), 36);
            var tags = Ui.Row(col, "Tags", 44, 8);
            tags.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Ui.Tag(tags, T("ui.settings.rank", Ctx.State.LordLevel), Palette.Ally, 20, 40);
            var me = Ctx.State.FindGeneral(Game.Flow.AvatarGeneral.GeneralId);
            if (me != null) Ui.Tag(tags, "Lv." + me.Level, new Color(0.16f, 0.13f, 0.1f), 20, 40);
            Tappable(row, () => Replace(new ProfileScreen()));
            if (_fresh && Ctx.OnlineEnabled) Ctx.LoadProfile(p => { if (name != null && p != null && p.Nickname != null) name.text = p.Nickname; });
        }

        // ---- 계정 ----
        private void BuildAccount(RectTransform body)
        {
            var card = Section(body, "account");
            string method = Ctx.StartupRecord?.SignInMethod ?? "guest";
            bool guest = Ctx.IsGuestAccount;
            Line(card, guest ? "ico.user" : method == "apple" ? "A" : "G", T(guest ? "ui.signIn.method.guest" : "ui.signIn.method." + (method == "guest" ? "google" : method)),
                mark: T(guest ? "ui.settings.guest" : "ui.settings.linked"), markColor: guest ? Palette.TextDim : Palette.Good);
            // 구글 연동 (R-105): 기기를 바꾸거나 앱을 지워도 이어서 할 수 있게 (추천)
            if (guest && Ctx.OnlineEnabled)
                Line(card, "ico.link", T("ui.settings.linkGoogle"), null, Palette.Good, LinkGoogle, mark: T("ui.settings.recommend"), markColor: Palette.Good);
            if (Ctx.OnlineEnabled && Ctx.AccountId != null)
            {
                var id = Line(card, "ico.id", T("ui.settings.accountId"), Ctx.AccountId);
                Small(id, T("ui.settings.copy"), () => { GUIUtility.systemCopyBuffer = Ctx.AccountId; Replace(new SettingsScreen(T("ui.settings.copied"))); });
            }
            Line(card, "ico.exit", T("ui.settings.logout"), go: ConfirmLogout);
            Line(card, "ico.trash", T("ui.settings.deleteAccount"), null, Palette.Bad, DeleteDialog, Ctx.OnlineEnabled);
        }

        /// <summary>
        /// 로그아웃 (R-105): 게스트는 경고 + 구글 연동 추천 ("이 기기에만 저장돼 다시 찾을 수 없음"), 연동된 계정은 확인만.
        /// 로그아웃하면 이 기기의 계정 · 세이브를 지우고 처음 화면으로.
        /// </summary>
        private void ConfirmLogout()
        {
            if (Ctx.IsGuestAccount && Ctx.OnlineEnabled)
                Ui.ConfirmWith(Root, T("ui.settings.guestLogoutTitle"), T("ui.settings.guestLogoutBody"), (T("ui.settings.linkGoogleFirst"), LinkGoogle, Ui.ConfirmTone.Primary),
                    (T("ui.settings.logoutAnyway"), () => DoLogout(false), Ui.ConfirmTone.Danger), (T("ui.common.cancel"), null, Ui.ConfirmTone.Plain));
            else
                Ui.Confirm(Root, T("ui.settings.logout"), T("ui.settings.logoutBody"), T("ui.settings.logout"), () => DoLogout(false), (T("ui.common.cancel"), () => { }));
        }

        private void DoLogout(bool force)
        {
            Ctx.LogOut(force, Loading.Wrap<bool>(ok =>
            {
                if (ok) { App.Reboot(); return; }
                // 올리지 못한 기록이 있다: 그래도 지울지 묻는다
                Ui.ConfirmDanger(Root, T("ui.settings.logout"), T("ui.settings.logoutPending"), T("ui.settings.logoutAnyway"), () => DoLogout(true), (T("ui.common.cancel"), () => { }));
            }));
        }

        private void LinkGoogle() => LinkFlow.Run(App, Ctx, () => Root, reason => new SettingsScreen(reason == null ? null : T("ui.settings.link." + reason)));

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
                    if (r == null || !r.Ok) { end(); Toast.Error(Ctx, T("ui.hire.failed")); Redraw(); return; }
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
            var speed = Line(card, "ico.fast", T("ui.settings.battleSpeed"));
            Ui.MinorTabs(speed, new[] { ("1", "×1"), ("2", "×2"), ("4", "×4") }, Ctx.DefaultBattleSpeed.ToString(), id => { Ctx.SetDefaultBattleSpeed(int.Parse(id)); Redraw(); }, fill: false);
            // 영토 지도 색 (2026-11-29 사용자: 설정에서 지도 표시만 바꿈)
            var map = Line(card, "ico.globe", T("ui.settings.mapStyle"));
            var styles = new List<(string, string)>();
            foreach (var s in GeoBackdrop.Styles(Ctx)) styles.Add((s.Id, T(s.NameKey)));
            Ui.MinorTabs(map, styles, GeoBackdrop.Current(Ctx).Id, id => { Ctx.SetMapStyle(id); Redraw(); }, fill: false);
        }

        // ---- 소리 ----
        private void BuildSound(RectTransform body)
        {
            var card = Section(body, "sound");
            Volume(card, "ico.sound", T("ui.settings.sfx"), Ctx.SfxVolume, v => { Ctx.SetSfxVolume(v); Sfx.Play("click"); });
        }

        /// <summary>소리 줄: 아이콘 원 · 이름 · − 막대(먹색) + · 값. 오른쪽 스위치 = 끄기 · 켜기 (끄면 0, 켜면 100).</summary>
        private void Volume(RectTransform card, string icon, string name, int value, System.Action<int> set)
        {
            var row = Line(card, icon, name, enabled: value > 0);
            var nameCol = row.Find("Name");
            if (nameCol != null) Ui.Size((RectTransform)nameCol, width: 150).flexibleWidth = 0;
            Ui.Size(Ui.SecondaryButton(row, "−", () => { set(value - 10); Redraw(); }, 56, 28), width: 60).flexibleWidth = 0;
            var g = Ui.Gauge(row, Palette.Text, 14);
            Ui.Size(g.parent, flexibleWidth: 1);
            Ui.SetGauge(g, value / 100f);
            Ui.Size(Ui.SecondaryButton(row, "+", () => { set(value + 10); Redraw(); }, 56, 28), width: 60).flexibleWidth = 0;
            Ui.Size(Ui.Label(row, value.ToString(), 22, TextAnchor.MiddleRight, Palette.TextDim), width: 56).flexibleWidth = 0;
            Ui.Switch(row, value > 0, () => { set(value > 0 ? 0 : 100); Redraw(); });
        }

        // ---- 알림 ----
        private void BuildNotify(RectTransform body)
        {
            var card = Section(body, "notify");
            foreach (var k in NotifyKinds)
            {
                string kind = k;
                bool on = Ctx.NotifyOn(kind);
                var row = Line(card, "ico.bell", T("ui.settings.notify." + kind));
                Ui.Switch(row, on, () => { var end = Loading.Begin(); Ctx.SetNotify(kind, !on, ok => { end(); if (!ok) Toast.Error(Ctx, T("ui.hire.failed")); Redraw(); }); }); // 서버 저장을 기다림 (H5), 못 하면 되돌리고 확인 창 (검토 7-34)
            }
        }

        // ---- 위치 ----
        private void BuildLocation(RectTransform body)
        {
            var card = Section(body, "location");
            bool available = Ctx.Location != null && Ctx.Location.IsAvailable;
            // 권한은 기기 설정에서만 바꿀 수 있다 (한 번 거절하면 앱이 다시 묻지 못함) → 줄을 누르면 기기 설정
            Line(card, "ico.pin", T("ui.settings.locationPerm"), null, null, OpenAppSettings,
                mark: T(available ? "ui.settings.allowed" : "ui.settings.off"), markColor: available ? Palette.Good : Palette.TextDim);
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
            if (adFree) Line(card, "ico.shop", T("ui.settings.adFree"), mark: T("ui.settings.inUse"), markColor: Palette.Good);
            else Line(card, "ico.shop", T("ui.settings.adFree"), go: () => App.ShowMain("shop"));
            Line(card, "ico.restore", T("ui.settings.restore"), null, null, () =>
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
            Line(card, "ico.codex", T("ui.settings.guidesAgain"), go: () =>
            {
                bool ok = Ctx.Do(Game.Flow.PlayerActionRunner.ResetGuides());
                Replace(new SettingsScreen(T(ok ? "ui.settings.guidesReset" : "ui.settings.guidesNone")));
            });
            foreach (var k in new[] { "contact", "terms", "privacy", "locationTerms" })
            {
                string key = k;
                Ctx.Startup.Links.TryGetValue(key, out var url);
                bool has = !string.IsNullOrEmpty(url);
                Line(card, key == "contact" ? "ico.mail" : "ico.doc", T("ui.settings." + key), null, null, () =>
                {
                    if (key == "contact" && Ctx.AccountId != null) GUIUtility.systemCopyBuffer = Ctx.AccountId; // 문의에 계정 번호가 같이 가게
                    Application.OpenURL(url);
                }, has, mark: has ? null : T("ui.settings.soon"));
            }
            var ver = Line(card, "ico.info", T("ui.settings.versionLine"));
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

            var save = Line(card, "ico.save", T("ui.settings.savePath"), Application.persistentDataPath);
            Small(save, T("ui.settings.copy"), () => { GUIUtility.systemCopyBuffer = Application.persistentDataPath; Replace(new SettingsScreen(T("ui.settings.copied"))); });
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
            // 이어하기 기록도 지우고 다시 시작한다 — 예전에는 토큰까지 비우고도 메모리의 서버 연결 · 화면은 옛 상태였다 (검토 7-42)
            Ctx.ClearSuspendedBattle();
            Ctx.ResetSave();
            _confirmReset = false;
            App.Reboot();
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
            var change = Ui.SecondaryButton(row, T("ui.settings.change"), () => NicknamePopup.Open(App), 84, 26);
            Ui.Size(change, width: 180).flexibleWidth = 0;
            Ui.SetEnabled(change, Ctx.OnlineEnabled);
            RectTransform masterSlot = null;
            if (Ctx.OnlineEnabled) Ctx.LoadProfile(p =>
            {
                if (name != null && p?.Nickname != null) name.text = p.Nickname;
                if (masterSlot != null && p != null && p.IsMaster && masterSlot.childCount == 0) MasterCard(masterSlot);
            });

            // 계정: 꼬리표 하나 + (게스트면) 연동 버튼 · 계정 번호 [복사]
            var acc = Ui.Card(body, "Account", 18, 10);
            bool guest = Ctx.IsGuestAccount;
            var login = Ui.Row(acc, "Login", 56, 12);
            login.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Ui.Tag(login, T(guest ? "ui.settings.guest" : "ui.settings.linked"), guest ? Palette.TextDim : Palette.Good, 22, 48);
            if (guest) Ui.Size(Ui.Label(login, T("ui.settings.guestNote"), 22, TextAnchor.MiddleLeft, Palette.TextDim), 56, -1, -1, 1);
            if (guest && Ctx.OnlineEnabled)
                Ui.Button(acc, T("ui.settings.linkGoogleFirst"), () => LinkFlow.Run(App, Ctx, () => Root, r => new ProfileScreen(r == null ? null : T("ui.settings.link." + r))), 80, Palette.Good, 26)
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

            CouponCard(body);
            PayCard(body);
            // 마스터 카드 (2026-12-13 사용자 "개발 서버든 실제 서버든 계정 페이지에 마스터 설정도"): 서버가 마스터라고 한 계정에만 보인다
            masterSlot = Ui.Rect(body, "MasterSlot");
            Ui.Column(masterSlot, 0, 0);
            masterSlot.gameObject.SetActive(false); // 빈 자리가 목록 간격을 먹지 않게
            if (Ctx.IsMaster) MasterCard(masterSlot);
        }

        /// <summary>카드 머리: 그림 아이콘 + 굵은 제목 (+ 오른쪽 꼬리표).</summary>
        private RectTransform Head(RectTransform card, string icon, string title, Color ink, string mark = null, string info = null)
        {
            var head = Ui.Row(card, "Head", 48, 12);
            var hh = head.GetComponent<HorizontalLayoutGroup>();
            hh.childForceExpandWidth = false; hh.childForceExpandHeight = false; hh.childAlignment = TextAnchor.MiddleLeft;
            var pic = Ui.Rect(head, "Icon");
            Ui.Size(pic, 40, 40).flexibleWidth = 0;
            var img = Ui.Background(pic, ink);
            img.sprite = SegmentArt.Icon(icon);
            img.preserveAspect = true;
            img.raycastTarget = false;
            var t = Ui.Label(head, title, 28, TextAnchor.MiddleLeft, ink);
            t.fontStyle = FontStyle.Bold;
            if (info == null) Ui.Size(t, 48, -1, -1, 1);
            else
            {
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(t, 48, t.preferredWidth + 4f).flexibleWidth = 0;
                Ui.SmallInfo(head, a => Ui.TextTip(Root, a, info), 42);
                Ui.Size(Ui.Rect(head, "Gap"), 48, 0).flexibleWidth = 1;
            }
            if (mark != null) Ui.Tag(head, mark, Palette.TextDim, 20, 44).GetComponent<LayoutElement>().flexibleWidth = 0;
            return head;
        }

        /// <summary>
        /// 쿠폰 (R-197, 2026-12-13 사용자): 코드 + [받기] → 서버가 보상을 우편으로 보낸다. 서버가 거절하면 (없는 코드 · 이미 씀 · 기한 · 횟수) 확인 팝업.
        /// </summary>
        private void CouponCard(RectTransform body)
        {
            var card = Ui.Card(body, "Coupon", 20, 10);
            Head(card, "ico.ticket", T("ui.coupon.title"), Palette.Text, info: T("ui.coupon.hint"));
            var row = Ui.Row(card, "Row", 84, 10);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var input = Ui.TextInput(row, T("ui.coupon.placeholder"), Game.Flow.Coupons.MaxLength, 84, 28);
            input.GetComponent<Image>().color = Palette.PictureBack;
            Ui.Size(input, 84, -1, -1, 1);
            var take = Ui.PrimaryButton(row, T("ui.coupon.take"), () =>
            {
                string code = input.text?.Trim();
                if (string.IsNullOrEmpty(code)) { Toast.Show(T("ui.coupon.empty"), bad: true); return; }
                var end = Loading.Begin();
                Ctx.RedeemCoupon(code, r =>
                {
                    end();
                    if (r == null) { Toast.Error(Ctx, T("ui.hire.failed")); return; }
                    if (r.Result != Game.Online.CouponResults.Ok) { Toast.Error(Ctx, T("ui.coupon." + r.Result)); return; }
                    var sum = new System.Collections.Generic.SortedDictionary<string, long>(System.StringComparer.Ordinal);
                    foreach (var rw in r.Rewards) sum[rw.Resource] = (sum.TryGetValue(rw.Resource, out var v) ? v : 0) + rw.Amount;
                    if (input != null) input.text = "";
                    Toast.Show(T("ui.coupon.ok", MailScreen.Amounts(Ctx, sum)));
                });
            }, 84, 26);
            Ui.Size(take, 84, 180).flexibleWidth = 0;
            Ui.SetPrimaryEnabled(take, Ctx.OnlineEnabled);
            if (!Ctx.OnlineEnabled) Ui.Label(card, T("ui.coupon.offline"), 20, TextAnchor.MiddleLeft, Palette.TextDim);
        }

        /// <summary>결제 (자리만, 2026-12-13 사용자 "일단 영역 확보"): 구매 내역은 준비 중. 구매 복원은 설정에 있다.</summary>
        private void PayCard(RectTransform body)
        {
            var card = Ui.Card(body, "Pay", 20, 8);
            Head(card, "ico.card", T("ui.profile.pay"), Palette.Text, info: T("ui.profile.payNote"));
            var row = Ui.Row(card, "History", 60, 10);
            var rh = row.GetComponent<HorizontalLayoutGroup>();
            rh.childForceExpandWidth = false; rh.childForceExpandHeight = false; rh.childAlignment = TextAnchor.MiddleLeft;
            Ui.Size(Ui.Label(row, T("ui.profile.payHistory"), 25, TextAnchor.MiddleLeft, Palette.TextDim), 60, -1, -1, 1);
            Ui.Tag(row, T("ui.settings.soon"), Palette.TextDim, 20, 44).GetComponent<LayoutElement>().flexibleWidth = 0;
        }

        /// <summary>마스터 카드 (검정): 관 아이콘 · "마스터 계정입니다" · [마스터 도구 열기] → 마스터 탭.</summary>
        private void MasterCard(RectTransform slot)
        {
            slot.gameObject.SetActive(true);
            var card = Ui.Card(slot, "Master", 22, 12);
            card.GetComponent<Image>().color = Palette.ButtonActive;
            Head(card, "ico.crown", T("ui.profile.master"), Ui.OnAccent, info: T("ui.profile.masterNote"));
            Ui.SecondaryButton(card, T("ui.profile.masterOpen"), () => App.ShowMain("master"), 84, 26);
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
                if (reason != Game.Online.LinkReasons.Taken)
                {
                    // 안 됐으면 오류 창 (2026-12-07), 화면은 알림 없이 다시 (result(null))
                    bool ok = reason == Game.Online.LinkReasons.Ok;
                    if (!ok) Toast.Error(ctx, ctx.T("ui.settings.link." + reason));
                    app.Show(result(ok ? reason : null));
                    return;
                }
                Ui.ConfirmDanger(root(), ctx.T("ui.settings.switch.title"), ctx.T("ui.settings.switch.body"), ctx.T("ui.settings.switch.yes"),
                    () => ctx.SwitchToGoogle(Loading.Wrap(() => app.Reboot())), (ctx.T("ui.common.cancel"), () => { }));
            }));
        }
    }
}
