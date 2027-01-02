using System.Linq;
using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Data.Defs;
using Game.Economy;
using Game.Flow;
using Game.Online;
using Game.Services;
using Game.Territory;
using Game.Unity.Boot;
using Game.Foundation.Geo;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 영토 탭 (08 시안, territory-v2.md, R-96 · R-97): 위치 띠 · 영토 지도(깃발 원 · 내 위치 · 꽂을 수 있는 범위, 줌 가까이 · 중간 칸 대표 · 멀리 세력도)
    /// · 하위 탭 주변 부대(지금 여기에 깃발 꽂기, 가까운 순 깃발, [공격 ›]) / 내 깃발(수입) / 연합.
    /// 지도는 지도 회사 없이 좌표와 칸으로 그린다 (Natural Earth 바탕은 다음 단계, 지금은 한지색 칸 줄).
    /// </summary>
    public sealed class TerritoryTabView : ITabView
    {
        internal static LocationResult Last;
        /// <summary>마지막으로 위치를 받은 때 (화면 시간). 실제 GPS(2026-12-03)라 오래되면 꽂을 때 다시 받는다 (움직였을 수 있음).</summary>
        private static float _lastAt = -1e9f;
        private const float LocationFreshSeconds = 600f;
        internal static Dictionary<string, TerritoryOwner> Owners;
        /// <summary>
        /// 영토 탭을 열기 전에 받아 둔 내 깃발 · 연합 깃발 (2026-12-06 검토 7-31): 예전에는 이번 실행에서 영토 탭을 안 열었으면 깃발 목록이 없어
        /// "깃발에 나간 장수"를 모르고 (용병 등록 버튼이 켜지고 편성 불가 표시가 빠짐) 지나갔다. 지도는 이것을 쓰지 않는다 (Owners만).
        /// </summary>
        private static Dictionary<string, TerritoryOwner> _early;
        private static bool _earlyAsked;
        /// <summary>지금 아는 깃발 목록 (영토 탭이 받은 것, 없으면 미리 받은 것, 그것도 없으면 null).</summary>
        internal static Dictionary<string, TerritoryOwner> Known => Owners ?? _early;
        /// <summary>내 깃발에 나가 있는 장수 (R-109 · R-110) — 판정은 여기 한 곳에서. 목록을 아직 못 받았으면 빈 집합.</summary>
        internal static HashSet<string> OnFlags(GameContext ctx) => TerritoryFlags.GeneralsOnFlags(Known, ctx.AccountId);
        /// <summary>내 깃발에 나가 있는 병사 (집 병종 묶음 id → 인원, R-195). 목록을 아직 못 받았으면 비어 있다.</summary>
        internal static Dictionary<string, long> TroopsOnFlags(GameContext ctx) => TerritoryFlags.TroopsOnFlags(Known, ctx.AccountId);

        /// <summary>
        /// 깃발 목록을 아직 안 받았으면 한 번 받아 둔다 (메인 화면이 열릴 때). 주변 받기는 늘 내 깃발 · 연합 깃발을 함께 준다 (서버 MapScope) —
        /// 전체를 받지 않으려고 반지름 1m로 묻는다. 못 받았으면 다음에 다시.
        /// </summary>
        internal static void LoadEarly(GameContext ctx)
        {
            if (Owners != null || _early != null || _earlyAsked || !ctx.OnlineEnabled) return;
            _earlyAsked = true;
            ctx.LoadTerritoryAround("0,0", 1, res =>
            {
                _earlyAsked = false;
                if (res?.Owners == null) return;
                var owners = new Dictionary<string, TerritoryOwner>();
                foreach (var o in res.Owners) owners[o.RegionId] = o;
                _early = owners;
            });
        }
        /// <summary>
        /// 열려 있는 내 깃발 판 (지도): 화면을 몇 번 다시 그려도 그 판을 다시 연다 — 복귀 · 추가 파견 · 징수 · 충원 뒤에도 그대로.
        /// 한 번만 다시 열면 뒤따르는 다시 그리기 (주변 깃발 · 이름 받기)가 판을 지웠다 (2026-12-07 사용자 "회수했는데 판이 닫히면 어떻게 하냐 · 추가해도 · 징수 눌러도").
        /// 잊는 때: 바깥을 눌러 닫음 · 다른 판이나 화면으로 넘어감 · 깃발이 없어짐 · 다른 탭.
        /// </summary>
        private static string _sheetFlag;
        /// <summary>다른 탭으로 갈 때: 열려 있던 판을 잊는다 (돌아왔을 때 다시 뜨지 않게).</summary>
        internal static void ForgetSheet() => _sheetFlag = null;
        /// <summary>
        /// 계정이 바뀜 (다시 시작: 로그아웃 · 구글로 바꾸기 · 가짜 계정 바꿔 타기): 앞 계정의 것을 잊는다 — 깃발 목록 · 내 연합 · 열린 판 · 고른 장수.
        /// 전에는 새 GameContext만 만들고 정적 칸은 그대로라, 바꾼 계정의 지도에 앞 계정의 연합이 내 연합으로 칠해졌다 (2026-12-06 검토 7-24). 위치 · 줌은 계정과 상관없어 둔다.
        /// </summary>
        internal static void ForgetAccount()
        {
            Owners = null; _early = null; _earlyAsked = false; _sheetFlag = null; Notice = null; NamesFetched = false;
            MyAllianceId = null; AllianceChecked = false;
            _plantPick.Clear(); _plantArmy = null; _plantMap = null;
        }
        internal static string Notice;
        internal static bool NamesFetched;
        /// <summary>줌 단계: 0 가까이 · 1 중간(칸 대표) · 2 멀리(세력도).</summary>
        internal static int Zoom = 1;
        /// <summary>지도를 끌어 옮긴 양 (미터, 동 · 북). 0이면 내 위치가 가운데. [내 위치]로 되돌린다.</summary>
        internal static Vector2 PanM;
        /// <summary>마지막으로 받은 지도 범위 (가운데 "위도,경도" · 반경 m). 꽂기 · 회수 뒤 다시 받을 때 같은 범위로.</summary>
        private static string _viewAt;
        private static long _viewRadiusM;
        private static float _pinch = 1f;
        /// <summary>지도 표시 (좌상단 체크, 2026-11-15 사용자: 아래 주변 부대 · 내 깃발 · 연합 칸 대신): 다른 유저 · 내 깃발 · 연합 깃발.</summary>
        internal static bool ShowOthers = true, ShowMine = true, ShowAlly = true;
        internal static string Tab = "near";
        /// <summary>대분류 세그먼트: map (지도) · flags (내 깃발 카드 목록).</summary>
        internal static string Seg = "map";
        // 줌 단계 (두 손가락 · 휠 · +/−): 보이는 너비와 칸 줄. 표시 방식 = Mode (0 가까이: 깃발 원 · 1 중간: 칸 대표 · 2 멀리: 세력도)
        private static readonly long[] ViewMeters = { 4000, 8000, 20000, 60000, 200000, 600000, 1500000, 4000000, 12000000, 36000000 }; // 끝 = 세계 (2026-11-29 사용자)
        private static readonly long[] GridMeters = { 500, 1000, 2500, 5000, 20000, 50000, 100000, 500000, 1000000, 3000000 };
        /// <summary>바탕 그림은 보이는 범위의 이만큼 배로 넓게 그린다: 손가락으로 줄이거나 끌어도 가장자리가 비지 않게 (2026-11-29 사용자).</summary>
        private const float Over = 2f;
        private static int Mode => Zoom <= 1 ? 0 : Zoom <= 3 ? 1 : 2;
        /// <summary>지도 높이: 탭 화면을 거의 다 쓴다 (2026-11-15 사용자: 지도를 늘리고 아래 칸 없앰). Build마다 화면 비율로 정한다.</summary>
        private static float MapHeight = 600f;
        /// <summary>내 연합 (없으면 null). 처음 한 번 서버에서 받아 둔다 — 없으면 좌상단에 [연합 가입].</summary>
        internal static string MyAllianceId;
        internal static bool AllianceChecked;

        private static readonly Color SealRed = new Color(0.79f, 0.34f, 0.25f);
        private static readonly Color AllyGreen = new Color(0.24f, 0.48f, 0.25f);
        private static readonly Color OtherRed = new Color(0.36f, 0.2f, 0.19f);
        private static readonly Color MeBlue = new Color(0.25f, 0.44f, 0.69f);

        public void Build(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            var flags = ctx.Territory?.Flags;
            if (flags == null || ctx.Location == null || !ctx.Location.IsAvailable)
            {
                Ui.Column(root, 12, 16);
                Ui.Label(root, ctx.T("ui.territory.off"), Ui.FontBody, TextAnchor.MiddleCenter, Palette.TextDim);
                return;
            }
            // 대분류 세그먼트 [지도 · 내 깃발] (2026-11-27 사용자): 내 깃발 = 흩어진 깃발을 카드 목록으로
            Ui.Column(root, 0, 0);
            Ui.MajorTabs(root, new[] { ("map", ctx.T("ui.terr.seg.map"), "fig.globe"), ("flags", ctx.T("ui.terr.seg.flags"), "fig.flags") }, Seg,
                id => { if (id == Seg) return; Seg = id; app.ShowMain("territory"); });
            var page = Ui.Rect(root, "Page");
            Ui.Size(page, flexibleHeight: 1);
            if (Seg == "flags")
            {
                _sheetFlag = null;
                BuildFlagList(app, root, page);
                return;
            }
            var (header, body, _) = Ui.PageLayout(page, 0);
            // 캔버스 높이 (너비 1080 맞춤) − 위 막대 · 대분류 세그먼트 · 아래 탭 두 줄 · 여백
            float canvasH = Screen.width > 0 ? 1080f * Screen.height / Screen.width : 1920f;
            if (canvasH < 1920f) canvasH = 1920f;
            MapHeight = Mathf.Max(600f, canvasH - 110f - (UiKit.Spec("tabs.art").Num("height", 96) + 20f) - 104f - 72f - 40f);
            if (!AllianceChecked && ctx.OnlineEnabled)
            {
                AllianceChecked = true;
                ctx.LoadAlliances(r =>
                {
                    // 못 받았으면 다음에 탭을 열 때 다시 묻는다 (전에는 첫 조회가 실패해도 앱을 끌 때까지 다시 묻지 않았다, 2026-12-06 검토 7-25). 지금 다시 그리지는 않는다 (끝없이 묻지 않게)
                    if (r == null) { AllianceChecked = false; return; }
                    bool changed = MyAllianceId != r.MineId;
                    MyAllianceId = r.MineId;
                    if (changed && root != null) app.ShowMain("territory");
                });
            }

            // 위치 확인 띠 없음 (2026-11-15 사용자): 위치는 깃발을 꽂거나 공격할 때만, 그때 동의를 받고 확인한다 (WithLocation)

            long myRadius = TerritoryFlags.RadiusOf(ctx.Defs, ctx.State);
            GeoPoint here = Last != null && Last.Ok ? Last.Point : FakeLocationService.Default;
            // 보는 가운데 = 내 위치 + 끌어 옮긴 양
            GeoPoint center = new GeoPoint(
                here.LatE6 + (long)(PanM.y * GeoPoint.Scale / (double)flags.MetersPerDegreeLat),
                here.LonE6 + (long)(PanM.x * GeoPoint.Scale / (double)flags.MetersPerDegreeLon));

            // ---- 지도 ----
            var map = Ui.Rect(header, "Map");
            Ui.Size(map, MapHeight);
            Ui.Round(Ui.Background(map, new Color(0.89f, 0.85f, 0.75f)));
            map.gameObject.AddComponent<RectMask2D>();
            var layer = Ui.Rect(map, "Layer");
            layer.anchorMin = layer.anchorMax = new Vector2(0.5f, 0.5f);
            layer.sizeDelta = Vector2.zero;
            float widthPx = 1030f;
            float ppm = widthPx / ViewMeters[Zoom];
            Vector2 Pos(GeoPoint p) => new Vector2(
                (p.LonE6 - center.LonE6) * flags.MetersPerDegreeLon / (float)GeoPoint.Scale * ppm,
                (p.LatE6 - center.LatE6) * flags.MetersPerDegreeLat / (float)GeoPoint.Scale * ppm);
            // 바탕 지도 (Natural Earth 1:10m: 바다 · 육지 · 호수 · 강, 수묵 색) — 칸 줄 아래
            var geo = GeoBackdrop.Get(ctx, center, (long)(ViewMeters[Zoom] * Over), MapHeight / widthPx, flags.MetersPerDegreeLat, flags.MetersPerDegreeLon, 1024);
            if (geo != null)
            {
                var raw = new GameObject("GeoBackdrop", typeof(RectTransform)).AddComponent<RawImage>();
                raw.transform.SetParent(layer, false);
                raw.rectTransform.anchorMin = raw.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                raw.rectTransform.sizeDelta = new Vector2(widthPx * Over, MapHeight * Over);
                raw.texture = geo;
                raw.raycastTarget = false;
                // 도시 이름: 멀리 볼수록 큰 도시만, 겹치면 큰 도시 먼저 (Natural Earth 로마자 이름)
                int maxRank = ViewMeters[Zoom] <= 20000 ? 10 : ViewMeters[Zoom] <= 60000 ? 8 : ViewMeters[Zoom] <= 200000 ? 6 : ViewMeters[Zoom] <= 600000 ? 4 : 2;
                var shownPlaces = new List<Vector2>();
                var places = new List<(float x, float y, int rank, string name)>(GeoBackdrop.Places);
                places.Sort((p, q) => p.rank.CompareTo(q.rank));
                foreach (var pl in places)
                {
                    if (pl.rank > maxRank || string.IsNullOrEmpty(pl.name)) continue;
                    var at = new Vector2((pl.x - 0.5f) * widthPx * Over, (pl.y - 0.5f) * MapHeight * Over);
                    bool crowded = false;
                    foreach (var o in shownPlaces) if (Mathf.Abs(o.x - at.x) < 150f && Mathf.Abs(o.y - at.y) < 34f) { crowded = true; break; }
                    if (crowded) continue;
                    shownPlaces.Add(at);
                    Disc(layer, at, 10, new Color(0.35f, 0.25f, 0.18f));
                    var name = Ui.Label(layer, pl.name, pl.rank <= 2 ? 22 : 18, TextAnchor.MiddleLeft, new Color(0.3f, 0.22f, 0.16f));
                    name.raycastTarget = false;
                    name.horizontalOverflow = HorizontalWrapMode.Overflow;
                    name.rectTransform.anchorMin = name.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    name.rectTransform.pivot = new Vector2(0f, 0.5f);
                    name.rectTransform.sizeDelta = new Vector2(200, 30);
                    name.rectTransform.anchoredPosition = at + new Vector2(10, 0);
                }
            }
            // 칸 줄
            float step = GridMeters[Zoom] * ppm;
            var lineC = new Color(0.44f, 0.38f, 0.27f, Mode == 0 ? 0.16f : 0.28f);
            float gw = widthPx * Over / 2, gh = MapHeight * Over / 2; // 바탕과 같이 넓게
            for (float x = -(gw - (gw % step)); x <= gw; x += step) Box(layer, new Vector2(x, 0), new Vector2(2, gh * 2), lineC);
            for (float y = -(gh - (gh % step)); y <= gh; y += step) Box(layer, new Vector2(0, y), new Vector2(gw * 2, 2), lineC);

            string myAlliance = MyAllianceId;
            if (myAlliance == null && Owners != null) foreach (var o in Owners.Values) if (o.OwnerAccountId == ctx.AccountId && o.OwnerAllianceId != null) myAlliance = o.OwnerAllianceId;
            Color Rel(TerritoryOwner o) => o.OwnerAccountId == ctx.AccountId ? SealRed : myAlliance != null && o.OwnerAllianceId == myAlliance ? AllyGreen : OtherRed;
            bool Shown(TerritoryOwner o) => o.OwnerAccountId == ctx.AccountId ? ShowMine : myAlliance != null && o.OwnerAllianceId == myAlliance ? ShowAlly : ShowOthers;

            if (Owners != null)
            {
                if (Mode == 0)
                {
                    foreach (var o in Owners.Values)
                    {
                        if (!Shown(o) || !FlagDefs.TryParseKey(o.RegionId, out var cell)) continue;
                        var c = Rel(o);
                        var p = Pos(cell);
                        Disc(layer, p, o.RadiusM * 2 * ppm, new Color(c.r, c.g, c.b, 0.22f));
                        Marker(ctx, layer, p, c, RankLetter(ctx, o.RadiusM), 44);
                        if (FlagViews.UnderAttack(ctx, o)) Chip(layer, p + new Vector2(0, -52), ctx.T("ui.siege.underAttack"), new Color(0.6f, 0.12f, 0.1f)); // 공성전 준비 중 (R-113)
                    }
                }
                else if (Mode == 1)
                {
                    // 칸(5km)마다 대표 깃발 하나 (병력 큰 순, 같으면 반지름 = 계급) + 나머지 수, 내 깃발은 늘
                    var groups = new Dictionary<string, List<TerritoryOwner>>();
                    foreach (var o in Owners.Values)
                    {
                        if (!Shown(o) || !FlagDefs.TryParseKey(o.RegionId, out var cell)) continue;
                        var p = Pos(cell);
                        string g = Mathf.FloorToInt(p.x / step) + "," + Mathf.FloorToInt(p.y / step);
                        if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<TerritoryOwner>();
                        l.Add(o);
                    }
                    foreach (var l in groups.Values)
                    {
                        l.Sort((a, b) => Troops(b).CompareTo(Troops(a)) != 0 ? Troops(b).CompareTo(Troops(a)) : b.RadiusM.CompareTo(a.RadiusM));
                        FlagDefs.TryParseKey(l[0].RegionId, out var rc);
                        var rp = Pos(rc);
                        Marker(ctx, layer, rp, Rel(l[0]), RankLetter(ctx, l[0].RadiusM), 48);
                        if (l.Count > 1) Chip(layer, rp + new Vector2(48, 40), "+" + (l.Count - 1), new Color(0.16f, 0.13f, 0.1f));
                        foreach (var o in l)
                            if (o != l[0] && o.OwnerAccountId == ctx.AccountId && FlagDefs.TryParseKey(o.RegionId, out var mc)) Marker(ctx, layer, Pos(mc), SealRed, RankLetter(ctx, o.RadiusM), 30);
                    }
                }
                else
                {
                    // 세력도: 칸(50km)마다 가장 센 연합(없으면 주인) 색
                    var power = new Dictionary<string, Dictionary<string, long>>();
                    var colorOf = new Dictionary<string, Color>();
                    foreach (var o in Owners.Values)
                    {
                        if (!Shown(o) || !FlagDefs.TryParseKey(o.RegionId, out var cell)) continue;
                        var p = Pos(cell);
                        string g = Mathf.FloorToInt(p.x / step) + "," + Mathf.FloorToInt(p.y / step);
                        string side = o.OwnerAllianceId ?? ("acct:" + o.OwnerAccountId);
                        if (!power.TryGetValue(g, out var d)) power[g] = d = new Dictionary<string, long>();
                        d[side] = (d.TryGetValue(side, out var v) ? v : 0) + Troops(o) + 1;
                        colorOf[side] = Rel(o);
                    }
                    foreach (var kv in power)
                    {
                        string best = null; long bv = -1;
                        foreach (var s in kv.Value) if (s.Value > bv || (s.Value == bv && string.CompareOrdinal(s.Key, best) < 0)) { best = s.Key; bv = s.Value; }
                        var parts = kv.Key.Split(',');
                        var cpos = new Vector2((int.Parse(parts[0]) + 0.5f) * step, (int.Parse(parts[1]) + 0.5f) * step);
                        var col = colorOf[best];
                        Box(layer, cpos, new Vector2(step - 4, step - 4), new Color(col.r, col.g, col.b, 0.45f));
                    }
                }
            }
            // 떠돌이 부대 (R-218, 2027-01-03 사용자): 깃발 대신 말, 원은 적 깃발과 같게. [적 깃발] 단추로 같이 켜고 끈다
            var bands = Mode < 2 && ShowOthers
                ? Bands.Around(ctx.Defs, ctx.Territory, ctx.State, center, (long)(Mathf.Sqrt(widthPx * widthPx + MapHeight * MapHeight) / 2f * 1.2f / ppm), ctx.Clock.UtcNow.ToUnixTimeSeconds())
                : new List<Band>();
            foreach (var b in bands)
            {
                var p = Pos(b.Cell);
                if (Mode == 0) Disc(layer, p, b.RadiusM * 2 * ppm, new Color(OtherRed.r, OtherRed.g, OtherRed.b, 0.22f));
                HorseMarker(layer, p, OtherRed, 60);
            }
            // 내 깃발 위 수입 (곡식 · 엽전, 누르면 그 깃발만 받기)
            if (Owners != null && ShowMine && Mode < 2)
                foreach (var o in Owners.Values)
                {
                    if (o.OwnerAccountId != ctx.AccountId || o.Pending == null || !FlagDefs.TryParseKey(o.RegionId, out var ic)) continue;
                    var parts = new List<string>();
                    foreach (var kv in o.Pending) if (kv.Value > 0) parts.Add(ctx.T("resource." + kv.Key) + " " + Ui.Compact(kv.Value));
                    if (parts.Count == 0) continue;
                    string key = o.RegionId;
                    var income = Ui.Button(layer, string.Join(" · ", parts), () => CollectOne(app, root, key), 44, new Color(0.98f, 0.93f, 0.7f), 20);
                    var irt = (RectTransform)income.transform;
                    irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
                    irt.sizeDelta = new Vector2(30 + 22 * string.Join(" · ", parts).Length * 0.6f, 44);
                    irt.anchoredPosition = Pos(ic) + new Vector2(0, 56);
                }
            // 내 위치 · 꽂을 수 있는 범위
            var mePos = Pos(here);
            // 위치를 모르면 내 점 · 꽂을 범위는 그리지 않는다 (기본 위치는 지도를 보여 주려는 것뿐)
            if (Last != null && Last.Ok)
            {
                if (Mode < 2) Disc(layer, mePos, myRadius * 2 * ppm, new Color(MeBlue.r, MeBlue.g, MeBlue.b, 0.10f));
                Disc(layer, mePos, 26, MeBlue);
            }
            // 손가락으로: 한 손가락 끌기 = 지도 옮기기, 두 손가락 (휠) = 확대 · 축소 (2026-11-15 사용자)
            var gestures = map.gameObject.AddComponent<GestureArea>();
            gestures.Tapped += screen =>
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out var lp)) return;
                // 내 깃발을 눌렀나 (가까이 볼 때 깃발 표식 둘레)
                var tapPoint = new GeoPoint(
                    center.LatE6 + (long)(lp.y / ppm * GeoPoint.Scale / (double)flags.MetersPerDegreeLat),
                    center.LonE6 + (long)(lp.x / ppm * GeoPoint.Scale / (double)flags.MetersPerDegreeLon));
                foreach (var b in bands)
                    if ((Pos(b.Cell) - lp).sqrMagnitude <= 44f * 44f) { OpenBandSheet(app, root, b); return; }
                if (Owners != null && Mode < 2)
                {
                    // 깃발 표식을 눌렀나 (남의 깃발 포함)
                    foreach (var o in Owners.Values)
                        if (Shown(o) && FlagDefs.TryParseKey(o.RegionId, out var fc) && (Pos(fc) - lp).sqrMagnitude <= 44f * 44f)
                        {
                            if (o.OwnerAccountId == ctx.AccountId) OpenFlagSheet(app, root, o);
                            else OpenOtherFlagSheet(app, root, o, here, myAlliance != null && o.OwnerAllianceId == myAlliance);
                            return;
                        }
                    // 내 깃발 원(땅) 안을 눌렀나 → 가장 가까운 내 깃발 판 (그 자리에 깃발 더 꽂기는 없앰 — 2026-12-07 사용자)
                    TerritoryOwner mine = null; float best = float.MaxValue;
                    foreach (var o in Owners.Values)
                    {
                        if (o.OwnerAccountId != ctx.AccountId || !ShowMine || !FlagDefs.TryParseKey(o.RegionId, out var mc)) continue;
                        float d2 = (Pos(mc) - lp).sqrMagnitude, r = o.RadiusM * ppm;
                        if (d2 <= r * r && d2 < best) { best = d2; mine = o; }
                    }
                    if (mine != null) { OpenFlagSheet(app, root, mine); return; }
                }
                if (Last == null || !Last.Ok)
                {
                    // 아직 위치를 모름: 동의 · 확인 → 내 위치로 지도를 옮기고 다시 누르게
                    WithLocation(app, root, ok => { Notice = ok ? ctx.T("ui.terr.located") : ctx.T("ui.territory.failed", Last?.Reason ?? "?"); if (root != null) app.ShowMain("territory"); });
                    return;
                }
                var target = tapPoint;
                // 받은 지 오래된 위치면 (움직였을 수 있음) 다시 받은 뒤 그 위치로 범위를 본다
                WithLocation(app, root, ok =>
                {
                    if (!ok || root == null) return;
                    var now = Last.Point;
                    if (!ctx.PlantAnywhere && !flags.Within(now, flags.CellOf(target), myRadius)) { Toast(map, ctx.T("ui.terr.plant.outOfRange")); return; } // 마스터는 범위 밖도 (R-180)
                    OpenPlantSheet(app, root, now, target, myRadius);
                });
            };
            gestures.Dragged += (a, b) =>
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(map, a, null, out var la) && RectTransformUtility.ScreenPointToLocalPointInRectangle(map, b, null, out var lb))
                    layer.anchoredPosition += lb - la;
            };
            gestures.DragEnded += () =>
            {
                if (layer == null || layer.anchoredPosition.sqrMagnitude < 4f) return;
                PanM -= layer.anchoredPosition / ppm / layer.localScale.x;
                app.ShowMain("territory");
            };
            gestures.Zoomed += f =>
            {
                if (layer == null) return;
                _pinch *= f;
                layer.localScale = Vector3.one * Mathf.Clamp(_pinch, 0.5f, 2f);
                int to = _pinch >= 1.6f ? Zoom - 1 : _pinch <= 0.62f ? Zoom + 1 : Zoom;
                to = Mathf.Clamp(to, 0, ViewMeters.Length - 1);
                if (to == Zoom) { if (_pinch >= 1.6f || _pinch <= 0.62f) { _pinch = 1f; layer.localScale = Vector3.one; } return; }
                Zoom = to;
                _pinch = 1f;
                app.ShowMain("territory");
            };
            _pinch = 1f;
            // 지도 위 버튼 (2026-11-29 사용자): 좌상단 = 보일 깃발 셋(주변 부대 · 내 깃발 · 내 연합, 같은 모양 · 같은 동작),
            // 우상단 같은 줄 = [+] [−] [내 위치]. 연합이 없으면 연합 버튼은 가입 유도 창 (가입 → 연합 탭, 취소 → 닫기)
            bool hasAlliance = myAlliance != null;
            var left = MapBar(map, new Vector2(0f, 1f), new Vector2(12, -12));
            MapToggle(left, "ico.battle", ShowOthers, () => { ShowOthers = !ShowOthers; app.ShowMain("territory"); });
            MapToggle(left, "ico.flag", ShowMine, () => { ShowMine = !ShowMine; app.ShowMain("territory"); });
            void JoinPrompt() => Ui.Confirm(root, ctx.T("ui.terr.joinTitle"), ctx.T("ui.terr.joinBody"), ctx.T("ui.terr.joinGo"), () => { AllianceChecked = false; app.ShowMain("alliance"); },
                (ctx.T("ui.common.cancel"), () => { }));
            MapToggle(left, "ico.alliance", hasAlliance && ShowAlly, () =>
            {
                if (hasAlliance) { ShowAlly = !ShowAlly; app.ShowMain("territory"); return; }
                JoinPrompt();
            });
            if (TourJoinPrompt) { TourJoinPrompt = false; if (!hasAlliance) JoinPrompt(); }
            var attend = MapButton(left, "ico.attend", null, () => AttendancePopup.Open(app)); // 출석 (2026-12-03 사용자: 우편함에서 떼어 냄)
            // 오늘 도장을 찍기 전이면 번쩍이는 금빛 고리 + 붉은 점, 찍었으면 작은 확인 표시 (2026-12-13 사용자). 서버에 닿지 않으면 그대로
            AttendMark(ctx, attend);
            ctx.RefreshAttendance(() => { if (attend != null) AttendMark(ctx, attend); });
            var right = MapBar(map, new Vector2(1f, 1f), new Vector2(-12, -12));
            var plus = MapButton(right, null, "+", () => { Zoom = Mathf.Max(0, Zoom - 1); app.ShowMain("territory"); });
            if (Zoom <= 0) Dim(plus);
            var minus = MapButton(right, null, "−", () => { Zoom = Mathf.Min(ViewMeters.Length - 1, Zoom + 1); app.ShowMain("territory"); });
            if (Zoom >= ViewMeters.Length - 1) Dim(minus);
            // 내 위치: 위치를 (동의 뒤) 다시 확인하고 그 자리를 가운데로
            MapButton(right, "locate", null, () => WithLocation(app, root, ok => { PanM = Vector2.zero; if (root != null) app.ShowMain("territory"); }, force: true)); // [내 위치] = 늘 새로 받음
            if ((ctx.Online is LocalOnlineService || ctx.IsMaster) && Last != null && Last.Ok)
            {
                // 적 깃발 놓기 (R-169): 가짜 서버 · 마스터 계정 — 맵 셋 (평원 · 숲길 + 매복 · 함정 · 고개)
                var seed = Ui.Button(map, ctx.T("ui.terr.seed"), () =>
                {
                    var end = Loading.Begin();
                    ctx.DevSeedFlags(new DevSeedRequest { Location = center.ToString() }, r =>
                    {
                        if (r == null) Fail(ctx, ctx.T("ui.hire.failed")); else Notice = ctx.T("ui.terr.seeded", r.Owners.Count);
                        NamesFetched = false;
                        Reload(app, root, end);
                    });
                }, 50, fontSize: 18);
                var st = (RectTransform)seed.transform;
                st.gameObject.GetComponent<LayoutElement>().ignoreLayout = true;
                st.anchorMin = st.anchorMax = st.pivot = new Vector2(0f, 1f);
                st.sizeDelta = new Vector2(196, 50);
                st.anchoredPosition = new Vector2(12, -12 - MapCtlSize - 14);
            }
            var chip = Chip(map, Vector2.zero, ctx.T("ui.terr.zoom." + Mode, ViewMeters[Zoom] / 1000) + " · " + ctx.T("ui.terr.rankRadius", ctx.T("rank." + ctx.Defs.Campaign.RankFor(ctx.State.LordLevel).Id), FormatKm(myRadius)), Palette.Card, Palette.Text);
            chip.anchorMin = chip.anchorMax = chip.pivot = new Vector2(0, 0);
            chip.anchoredPosition = new Vector2(14, 14);



            if (Notice != null) { Toast(map, Notice); Notice = null; }
            // 장수 한 명 복귀 뒤: 그 깃발 판을 다시 연다 (깃발을 거뒀으면 없음)
            if (_sheetFlag != null)
            {
                if (Owners != null && Owners.TryGetValue(_sheetFlag, out var again) && again.OwnerAccountId == ctx.AccountId)
                {
                    Ui.KeepSheet(); // 같은 판 — 올라오는 움직임 없이 그 자리에
                    OpenFlagSheet(app, root, again);
                }
                else _sheetFlag = null;
            }
            if (!ctx.OnlineEnabled) { Toast(map, ctx.T("ui.territory.needOnline")); return; }
            string loc = Last != null && Last.Ok ? Last.Point.ToString() : null;

            // 지도가 전부 (2026-11-15 사용자): 파란 원 안 = 깃발 꽂기, 내 깃발 · 그 땅 = 장수 회수 · 수입 (더 꽂기는 2026-12-07 없앰), 남의 깃발 = 정보 · 공격. 아래 칸 없음 (알림은 토스트)
            if (Owners == null) Toast(map, ctx.T(loc != null ? "ui.terr.tapHint" : "ui.terr.tapHintNoLoc"));
            // 보는 곳 주변만 받는다 (db.md 8.1): 화면 대각선 반 × 1.2. 옮기거나 확대하면 화면을 다시 그리며 새 범위로 받는다
            float halfW = ViewMeters[Zoom] / 2f, halfH = halfW * MapHeight / widthPx;
            _viewAt = center.ToString();
            _viewRadiusM = (long)(Mathf.Sqrt(halfW * halfW + halfH * halfH) * 1.2f);
            ctx.LoadTerritoryAround(_viewAt, _viewRadiusM, res =>
            {
                if (map == null) return;
                if (res == null) { Toast(map, ctx.T("ui.hire.failed")); return; }
                bool first = Owners == null;
                var owners = new Dictionary<string, TerritoryOwner>();
                foreach (var o in res.Owners) owners[o.RegionId] = o;
                // 주변만 받으므로 옮긴 곳의 깃발이 새로 올 수 있다: 보이는 깃발 목록이 바뀌었으면 다시 그린다 (같으면 그대로 — 끝없이 다시 그리지 않게)
                // 같은 자리의 깃발 주인 · 반지름 · 맵 · 보호가 바뀌어도 다시 (2026-12-06: 깃발을 뺏고 와도 지도는 옛 주인 색으로 남았음)
                bool changed = !first && (owners.Count != Owners.Count || !owners.Keys.All(Owners.ContainsKey) || owners.Values.Any(o => Look(o) != Look(Owners[o.RegionId])));
                Owners = owners;
                if (changed) NamesFetched = false; // 새로 보인 깃발 주인 이름도 받고 (아래에서) 다시 그린다
                if (!NamesFetched)
                {
                    var ids = new List<string>();
                    foreach (var o in res.Owners) ids.Add(o.OwnerAccountId);
                    NamesFetched = true;
                    ctx.LoadNames(ids, () => { if (root != null) app.ShowMain("territory"); });
                    return;
                }
                if (first || changed) { app.ShowMain("territory"); return; }
            });
        }

        /// <summary>
        /// 깃발을 꽂고 · 보내고 · 회수하고 · 수입을 받은 뒤: 장부를 다시 받아 놓고 그린다 (2026-11-16: 받은 뒤에도 옛 수입 표가 남던 것).
        /// 화면은 이미 받아 둔 Owners로 먼저 그리고 새 목록은 처음에만 다시 그리므로, 바뀐 뒤에는 먼저 받아 와야 한다.
        /// </summary>
        /// <param name="done">다시 받은 뒤 (그리기 전) — 로딩 끝내기 (H5).</param>
        private static void Reload(GameApp app, RectTransform root, System.Action done = null)
        {
            System.Action<TerritoryResponse> onLoaded = res =>
            {
                done?.Invoke();
                if (res != null)
                {
                    var owners = new Dictionary<string, TerritoryOwner>();
                    foreach (var o in res.Owners) owners[o.RegionId] = o;
                    Owners = owners;
                }
                if (root != null) app.ShowMain("territory");
            };
            if (_viewAt != null) app.Context.LoadTerritoryAround(_viewAt, _viewRadiusM, onLoaded); else app.Context.LoadTerritory(onLoaded);
        }

        /// <summary>지도에 보이는 깃발 모습 (주인 · 연합 · 반지름 · 맵 · 보호 · 공성전 · 장수 수): 바뀌면 지도를 다시 그린다. 수입은 늘 늘어나므로 넣지 않는다.</summary>
        private static string Look(TerritoryOwner o) =>
            o.OwnerAccountId + "|" + o.OwnerAllianceId + "|" + o.RadiusM + "|" + o.MapId + "|" + o.ProtectedUntilUnixSeconds + "|" + o.SiegeAttackerId + "|" + (o.GeneralIds?.Count ?? 0) + "|" + (o.Defense?.Version ?? 0);

        /// <summary>깃발 수비 스냅샷의 병력 합.</summary>
        private static long Troops(TerritoryOwner o)
        {
            if (o?.Defense?.Corps == null) return 0;
            // 받은 깃발 하나에 한 번만 센다 (부대마다 JSON을 읽는다 — 지도를 옮길 때마다 다시 세지 않게, 검토 7-38). 서버에서 다시 받으면 새 객체라 다시 센다
            if (TroopSums.TryGetValue(o, out var known)) return (long)known;
            long t = 0;
            foreach (var c in o.Defense.Corps) foreach (var u in c.Units) t += OnlineJson.Read<Game.Campaign.Roster.UnitState>(u.UnitJson)?.Troops ?? 0;
            TroopSums.Add(o, t);
            return t;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TerritoryOwner, object> TroopSums = new System.Runtime.CompilerServices.ConditionalWeakTable<TerritoryOwner, object>();

        /// <summary>반지름 → 계급 첫 글자 (깃 글자).</summary>
        private static string RankLetter(GameContext ctx, long radius)
        {
            string id = null;
            foreach (var r in ctx.Defs.Campaign.Ranks) if (r.FlagRadiusM <= radius) id = r.Id;
            string name = ctx.T("rank." + (id ?? "squad"));
            return string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);
        }

        private static string FormatKm(long m) => m >= 1000 ? (m / 1000f).ToString("0.#") + "km" : m + "m";

        // ---- 지도 그림 조각 ----
        private static RectTransform Box(RectTransform parent, Vector2 pos, Vector2 size, Color c)
        {
            var rt = Ui.Rect(parent, "Box");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Ui.Background(rt, c).raycastTarget = false;
            return rt;
        }

        private static void Disc(RectTransform parent, Vector2 pos, float diameter, Color c)
        {
            var rt = Box(parent, pos, new Vector2(diameter, diameter), c);
            rt.GetComponent<Image>().sprite = UiShapes.Circle;
        }

        /// <summary>꽂기 판에서 고른 장수들 (판을 다시 그려도 유지).</summary>
        private static readonly List<string> _plantPick = new List<string>();

        /// <summary>꽂기 판에서 고른 깃발전 맵 (R-168).</summary>
        private static string _plantMap;
        /// <summary>꽂기 판에서 마지막으로 고른 군단 (R-175, null = 1군단).</summary>
        private static string _plantArmy;

        /// <summary>꽂기 판 세그먼트: general = 장수 (모든 장수 격자), army = 군단 (군단 카드).</summary>
        private static string _plantSeg = "general";
        /// <summary>[장수] 거르기: 0 = 전체, 1 = 파견 가능, 2 = 파견 불가 (앱이 켜져 있는 동안 남음).</summary>
        private static int _plantFilter;
        /// <summary>깃발 꽂기 · 추가 파견 판의 고르는 자리 높이: [군단] 알약 줄 84 + 사이 10 + 군단 카드 196 ([장수] = 라디오 56 + 사이 10 + 장수 줄 176 — 더 낮음).</summary>
        private const float PickAreaH = 290f;
        private static string _plantGrade, _plantSort = Game.Flow.GeneralSorts.Grade;

        /// <summary>
        /// 지도에서 누른 자리에 깃발 꽂기 (R-96 · R-109 · R-178, 2026-12-02 사용자 새로 짬): [장수] [군단] 세그먼트 —
        /// 장수 = [전체 · 파견 가능 · 파견 불가] 라디오 + 모든 장수 가로 한 줄 (출진 편성과 같은 미니 카드, 누르면 ✓), 못 나가는 장수는 흐리게 + 까닭 띠 (파견 중 · 부상 · 부대 없음);
        /// 군단 = 군단 알약 줄 (가로 스크롤) + 고른 군단 카드 하나 (2026-12-07 사용자 시안 — 전에는 장수 격자 · 군단 카드 세로 목록);
        /// 군단 카드 = (이름 · 전용 지형 · 장수 얼굴 · 보낼 수 있음 n/m), 알약 · 카드를 누르면 그 군단의 보낼 수 있는 장수를 모두 고름 — 고른 것은 [장수]에서 하나씩 고침.
        /// 맨 아래 고정: 고른 수 · 병력 합 + [깃발 꽂기]. 군단이 20개가 되어도 탭이 넘치지 않게 (2026-12-02 사용자).
        /// </summary>
        /// <param name="reinforceKey">있으면 새 깃발이 아니라 이 내 깃발에 장수 추가 파견 (R-115, 위치 필요 없음).</param>
        private static void OpenPlantSheet(GameApp app, RectTransform root, GeoPoint here, GeoPoint target, long radius, string reinforceKey = null)
        {
            var ctx = app.Context;
            bool reinforce = reinforceKey != null;
            var busyIds = new List<string>();
            var hereIds = new List<string>(); // 추가 파견: 이 깃발에 이미 나간 장수 (회수는 깃발 판에서 — H6)
            if (Owners != null)
                foreach (var kv in Owners)
                    if (kv.Value.OwnerAccountId == ctx.AccountId)
                        (reinforce && (kv.Key == reinforceKey || kv.Value.RegionId == reinforceKey) ? hereIds : busyIds).AddRange(TerritoryFlags.GeneralsOf(kv.Value));
            int room = FlagViews.MaxUnits - hereIds.Count; // 깃발 하나에 아홉 부대까지 (3×3 칸)
            string Why(string gid) => FlagArmyCards.Why(ctx, gid, busyIds, hereIds);
            var keys = ctx.State.ArmyKeys();
            if (!keys.Contains(_plantArmy)) _plantArmy = null;
            _plantPick.RemoveAll(id => Why(id) != null);
            void FillArmy(string key)
            {
                _plantPick.Clear();
                foreach (var c in ctx.State.CompositionsFor(key))
                    if (Why(c.GeneralId) == null && !_plantPick.Contains(c.GeneralId)) _plantPick.Add(c.GeneralId);
            }
            if (_plantPick.Count == 0 && !reinforce) FillArmy(_plantArmy);

            var (content, close) = Ui.BottomSheet(root, null, reinforce ? 660 : 960); // 높이는 내용에 맞춤 (FitSheet)
            // 내용을 바꾸면 판을 다시 그림 — 닫고 바로 여는 판은 올라오는 움직임 없이 그 자리에 (Ui.BottomSheet 공통)
            void Redraw() { close(); OpenPlantSheet(app, root, here, target, radius, reinforceKey); }
            Ui.Column(content, 14, 0);
            Ui.InfoTitle(content, root, ctx.T(reinforce ? "ui.terr.reinforceTitle" : "ui.terr.plantHere"), reinforce ? ctx.T("ui.terr.reinforceNote") : ctx.T("ui.terr.plantHereNote", FormatKm(radius)));
            if (!reinforce)
            {
                // 깃발전 전장 (R-168, 2026-11-28 사용자): 꽂을 때 분류 [야전 · 성새전 · 수상전]에서 고름
                var fdm = ctx.Territory?.Flags;
                if (_plantMap == null || fdm == null || !fdm.IsMap(_plantMap)) _plantMap = fdm?.DefaultMap ?? "crowd_plain";
                FlagMaps.Picker(ctx, Ui.GroupBox(content, "MapGroup"), _plantMap, id => { _plantMap = id; Redraw(); });
            }
            var group = Ui.GroupBox(content, "UnitGroup"); // 전장 · 부대를 각각 한 상자로 (2027-01-02 사용자 시안)
            Ui.MidTabs(group, new[] { ("general", ctx.T("ui.terr.segGeneral")), ("army", ctx.T("ui.terr.segArmy")) }, _plantSeg, id => { _plantSeg = id; Redraw(); });
            // 고르는 자리 (2026-12-07 사용자 시안): [장수] = 라디오 + 가로 한 줄 장수 카드 (출진 편성과 같은 줄), [군단] = 군단 알약 (가로 스크롤) + 그 군단 카드 하나.
            // 두 탭의 높이가 같아 탭을 바꿔도 판이 움직이지 않고, 군단이 20개가 되어도 판 높이는 그대로
            var area = Ui.Rect(group, "Pick");
            Ui.Size(area, PickAreaH);
            Ui.Column(area, 10, 0);

            // 맨 아래: (함께 못 보내면) 붉은 까닭 + 한 줄 [깃발 꽂기 (n명 · 병력)]
            var bad = Ui.Label(content, "", 24, TextAnchor.MiddleLeft, Palette.Bad);
            bad.fontStyle = FontStyle.Bold;
            Ui.Size(bad, 34);
            Button go = null;
            void Refresh()
            {
                long troops = 0;
                foreach (var id in _plantPick) troops += FlagArmyCards.TroopsOf(ctx, id);
                // 고른 장수들을 함께 보낼 수 있나 (서버와 같은 검사 — 하나씩은 되어도 함께는 안 될 수 있다: 편성 자리 겹침 등) → 안 되면 단추를 흐리게 + 까닭
                bool over = _plantPick.Count > room, together = _plantPick.Count == 0 || TerritoryDefenses.CanSend(ctx.Defs, ctx.State, _plantPick);
                bad.text = over ? ctx.T("ui.terr.unitsFull", FlagViews.MaxUnits) : ctx.T("ui.terr.pickBad");
                bad.gameObject.SetActive(over || !together);
                go.GetComponentInChildren<Text>().text = ctx.T(reinforce ? "ui.terr.reinforceGo" : "ui.terr.plantGo", _plantPick.Count, Ui.Compact(troops, 1000));
                Ui.SetPrimaryEnabled(go, _plantPick.Count > 0 && together && !over);
                Ui.FitSheet(content);
            }
            go = Ui.SortieButton(content, "", () => // 병력을 내보내는 버튼 = 말 달리는 버튼 (2027-01-02 사용자)
            {
                var req = reinforce ? new PlantRequest { FlagKey = reinforceKey, GeneralIds = new List<string>(_plantPick) }
                    : new PlantRequest { Location = here.ToString(), Target = target.ToString(), GeneralIds = new List<string>(_plantPick), MapId = _plantMap, KeepRange = !ctx.MasterIgnoreRange,
                        MockLocation = Last != null && Last.Mock }; // 거절 · 기록은 서버가 (R-200)
                close();
                var end = Loading.Begin(); // 공통 로딩 (H5): 꽂기 → 장부 다시 받기까지
                ctx.PlantFlag(req, r =>
                {
                    if (r != null && r.Ok) _plantPick.Clear();
                    if (r == null || !r.Ok) Fail(ctx, r == null ? ctx.T("ui.hire.failed") : ctx.T("ui.terr.plant." + r.Reason)); // 안 됐으면 오류 창
                    else Notice = reinforce ? ctx.T("ui.terr.reinforced") : ctx.T("ui.terr.plant." + r.Reason);
                    if (reinforce && Seg == "map") _sheetFlag = reinforceKey; // 추가 파견 뒤 (되든 안 되든) 그 깃발 판으로 돌아간다 (2026-12-07 사용자: 창이 닫혀 결과를 알 수 없었음)
                    NamesFetched = false;
                    Reload(app, root, end); // 바뀐 깃발 · 수입을 다시 받아 그린다
                });
            }, 96, 31);

            if (_plantSeg == "army")
            {
                // 군단 알약 (군대 편성과 같은 알약 — 늘어나면 가로 스크롤): 누르면 같은 자리에 그 군단 카드 + 그 군단의 보낼 수 있는 장수를 모두 고름
                var shown = new List<string>();
                foreach (var k in keys) if (ctx.State.CompositionsFor(k).Count > 0) shown.Add(k);
                if (!shown.Contains(_plantArmy) && shown.Count > 0) _plantArmy = shown[0];
                void PickArmy(string key)
                {
                    var before = new List<string>(_plantPick);
                    FillArmy(key);
                    if (_plantPick.Count == 0) { _plantPick.AddRange(before); Game.Unity.UI.Toast.Show(ctx.T("ui.terr.armyNone"), bad: true); } // 보낼 장수가 없는 군단: 보기만 (고른 것은 그대로)
                    else Game.Unity.UI.Toast.Show(ctx.T("ui.terr.armyPicked", ctx.T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(key)), _plantPick.Count));
                    _plantArmy = key;
                    Redraw();
                }
                var pills = Ui.HScrollRow(area, "Armies", 84, 10, 4);
                foreach (var k in shown)
                {
                    string key = k;
                    string kt = ctx.State.TerrainOf(k); // 전용 지형 표기: "2군단 · 성새전"
                    FormationTabView.ArmyPill(pills, ctx.T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(k)) + (kt != null ? " · " + ctx.T("situation." + kt) : ""), key == _plantArmy, () => PickArmy(key));
                }
                ScrollMemory.Keep(pills, "plant.armies");
                Ui.MoreHint((RectTransform)pills.parent.parent, 84, Ui.GroupBack);
                if (shown.Count == 0) Ui.Hint(area, ctx.T("ui.terr.armyNone"), 60);
                else
                    FlagArmyCards.Draw(ctx, area, new[] { _plantArmy }, Why, key => _plantPick.Count > 0 && FlagArmyCards.IsWhole(ctx, key, Why, _plantPick), (key, recolor) => PickArmy(key));
            }
            else
            {
                // ○ 전체 ○ 파견 가능 ○ 파견 불가 (출진 편성과 같은 라디오). 고른 장수는 걸러 보여도 그대로 남는다
                GeneralFilter.GradeSort(ctx, root, GeneralFilter.Radios(ctx, area, new[] { "ui.filter.all", "ui.filter.sendOk", "ui.filter.sendNo" }, _plantFilter, k => { _plantFilter = k; Redraw(); }),
                    _plantGrade, _plantSort, g => { _plantGrade = g; Redraw(); }, s => { _plantSort = s; Redraw(); });
                // 모든 장수 가로 한 줄 (보낼 수 있는 장수 먼저, 그 안은 장수 목록 차례): 누르면 고름 (초록빛 바탕 + ✓), 못 보내면 흐리게 + 까닭 띠
                var gids = new List<string>();
                var listed = GeneralFilter.Listed(ctx, _plantGrade, _plantSort); // 나 먼저 (R-182) · 등급 · 정렬
                if (_plantFilter != 2) foreach (var g in listed) if (Why(g.GeneralId) == null) gids.Add(g.GeneralId);
                if (_plantFilter != 1) foreach (var g in listed) if (Why(g.GeneralId) != null) gids.Add(g.GeneralId);
                var row = Ui.HScrollRow(area, "Generals", 176, 10, 6);
                foreach (var gid0 in gids)
                {
                    string gid = gid0;
                    string why = Why(gid);
                    var gu = Game.Campaign.Roster.GeneralUnits.Of(ctx.State, gid);
                    var pool = gu?.UnitId != null ? ctx.State.FindUnit(gu.UnitId) : null;
                    string value = pool != null && gu.Troops > 0 ? FormationTabView.TroopName(ctx, pool.TroopType) + " " + gu.Troops.ToString("N0") : ctx.T("ui.formation.noTroop");
                    bool away = busyIds.Contains(gid) || hereIds.Contains(gid); // 파견 중 = 붉은 인장 띠, 그 밖의 까닭 = 회색 띠 (출진 편성과 같게)
                    System.Action paint = null;
                    var card = Ui.MiniCard(ctx, row, null, gid, ctx.GeneralName(gid), value, why != null ? Ui.MiniState.Dim : Ui.MiniState.Normal, () =>
                    {
                        if (why != null) { Game.Unity.UI.Toast.Show(ctx.GeneralName(gid) + ": " + why, bad: true); return; }
                        if (_plantPick.Contains(gid)) _plantPick.Remove(gid);
                        else if (_plantPick.Count >= room) { Game.Unity.UI.Toast.Show(ctx.T("ui.terr.unitsFull", FlagViews.MaxUnits), bad: true); return; }
                        else _plantPick.Add(gid);
                        paint();
                        Refresh();
                    }, null, why, away ? Palette.Seal : Palette.TextDim, 156, 170);
                    if (why != null && card.targetGraphic is Image cb) cb.color = Ui.GroupDim; // 못 가는 장수: 상자 바탕보다 어둡게
                    paint = FlagArmyCards.PickMark(card, () => _plantPick.Contains(gid), why == null);
                }
                if (gids.Count == 0) Ui.Size(Ui.Label(row, ctx.T("ui.filter.none"), 24, TextAnchor.MiddleLeft, Palette.TextDim), 170, 600);
                ScrollMemory.Keep(row, "plant.generals" + _plantFilter);
                Ui.MoreHint((RectTransform)row.parent.parent, 176, Ui.GroupBack);
            }
            Refresh();
        }

        /// <summary>내 깃발 판 (R-109, 2026-12-06 깃발 카드 공용): 깃발 카드 · 파견 부대 카드 가로 줄 (− 복귀 · + 파견) · 맨 아래 [전군 충원]. [깃발 꽂기]는 없다 (2026-12-07 사용자 "아예 없애기").</summary>
        private static void OpenFlagSheet(GameApp app, RectTransform root, TerritoryOwner flag)
        {
            // 이 판은 화면을 다시 그려도 열려 있다 (_sheetFlag): 사용자가 닫거나 (바깥 누름) 다른 판 · 화면으로 넘어갈 때만 잊는다
            _sheetFlag = flag.RegionId;
            var (content, shut) = Ui.BottomSheet(root, null, 1100);
            System.Action close = () => { _sheetFlag = null; shut(); };
            content.parent.parent.GetComponent<Button>().onClick.AddListener(() => _sheetFlag = null); // 바깥(어두운 곳)을 눌러 닫음
            Ui.Column(content, 12, 0);
            FlagBody(app, root, content, flag, close, false);
            Ui.FitSheet(content);
        }

        /// <summary>
        /// 깃발 카드 내용 (판 · 내 깃발 목록 같은 모양, 2026-12-06 공용 깃발 카드): 깃발 카드 (제목 · 미니맵 · [수비진형] · 매복 · 함정 · 생산 /시간 · 창고 [거두기])
        /// · 파견 부대 = 우리 부대 카드 가로 줄, 카드마다 − (복귀), 끝에 + (장수 추가 파견). 마지막 장수 복귀 = 깃발 거두기 (확인). head = 목록 (제목 줄에 지도 아이콘).
        /// </summary>
        private static void FlagBody(GameApp app, RectTransform root, Transform parent, TerritoryOwner flag, System.Action close, bool head)
        {
            var ctx = app.Context;
            var ids = TerritoryFlags.GeneralsOf(flag);
            long radius = TerritoryFlags.RadiusOf(ctx.Defs, ctx.State);
            string flagKey = flag.RegionId;
            bool attacked = FlagViews.UnderAttack(ctx, flag);
            FlagViews.FlagCard(app, root, parent, flag, FlagViews.Kind.Mine, close, () => CollectOne(app, root, flagKey), // 판은 닫지 않는다 (징수 뒤에도 그대로 — 2026-12-07 사용자)
                head ? (System.Action)(() => ShowOnMap(app, flag)) : null);
            // 파견 부대: 머리 줄 + 부대 카드(공통 TroopCard) 가로 줄, 카드마다 − (복귀), 끝에 + (파견, 아홉 부대면 없음)
            Ui.InfoTitle(parent, root, ctx.T("ui.terr.unitsOut", ids.Count, FlagViews.MaxUnits), ctx.T("ui.terr.unitsOutHint"), 26, 44);
            var row = Ui.HScrollRow(parent, "Generals", TroopCard.H + 12f, 14, 4);
            foreach (var gid in ids)
            {
                string id = gid;
                var s = TroopCardSpec.OnFlag(ctx, flag, id); // 깃발 병력 (R-193 · R-194: 지금 / 통솔 한도)
                s.OnRemove = () =>
                {
                    if (ids.Count <= 1)
                        Ui.ConfirmDanger(root, ctx.T("ui.terr.recallLastTitle"), ctx.T("ui.terr.recallConfirm"), ctx.T("ui.terr.recallLastGo"), () => Recall(app, root, flagKey, null), (ctx.T("ui.common.cancel"), () => { }));
                    else Recall(app, root, flagKey, new List<string> { id }); // 판은 닫지 않는다: 지도의 판은 다시 그려도 열려 있고 (_sheetFlag, 안 됐을 때도) 마지막 장수면 깃발이 없어져 닫힌다 · 내 깃발 목록은 그 자리에 다시 그려짐
                };
                TroopCard.Add(ctx, root, row, s);
            }
            // + 카드 (장수 추가 파견, R-115 — 보낸 뒤 원래 장수를 복귀하면 바꾸기)
            if (ids.Count < FlagViews.MaxUnits)
            {
                var here0 = Last != null && Last.Ok ? Last.Point : default;
                AddCard(row, ctx.T("ui.terr.dispatch"), !attacked ? (System.Action)(() => { close?.Invoke(); OpenPlantSheet(app, root, here0, here0, radius, flagKey); }) : null, TroopCard.H, 200);
            }
            // 맨 아래 줄: [전군 철수] (모두 복귀 = 깃발을 거둠, 창고는 바로 받음) · [전군 충원] (2026-12-07 → 창에서 인원을 끌어 정함).
            // 철수는 공격받는 중에, 충원은 채울 것이 없을 때(한도까지 참 · 집 예비 없음 · 예전 사본 깃발 · 공격받는 중)도 흐리게
            {
                var foot = Ui.Row(parent, "Foot", 84, 14);
                var fh = foot.GetComponent<HorizontalLayoutGroup>();
                fh.childControlWidth = true; fh.childForceExpandWidth = true;
                var back = Ui.DangerOutlineButton(foot, ctx.T("ui.terr.withdrawAll"), () =>
                    Ui.ConfirmDanger(root, ctx.T("ui.terr.withdrawAll"), ctx.T("ui.terr.recallConfirm"), ctx.T("ui.terr.withdrawAll"), () => Recall(app, root, flagKey, null), (ctx.T("ui.common.cancel"), () => { })), 84, 27);
                Ui.Size(back, 84, 0).flexibleWidth = 1;
                if (attacked) { back.interactable = false; Ui.Fade(back, false); }
                long room = 0;
                foreach (long a in TerritoryFlags.RefillFull(TerritoryFlags.RefillRows(ctx.Defs, ctx.State, flag))) room += a;
                var fill = Ui.SecondaryButton(foot, ctx.T("ui.flagCard.refillAll"), () => OpenRefill(app, root, flag), 84, 27);
                Ui.Size(fill, 84, 0).flexibleWidth = 1;
                if (room <= 0 || attacked) { fill.interactable = false; Ui.Fade(fill, false); }
            }
        }

        /// <summary>군단 미니 카드 크기의 + 카드 (점선 느낌 테두리 · 가운데 + · 아래 글자).</summary>
        private static RectTransform AddCard(Transform row, string label, System.Action onTap, float h = 178, float w = 150)
        {
            var card = Ui.Rect(row, "AddCard");
            Ui.Size(card, h, w).flexibleWidth = 0;
            var bg = Ui.Background(card, new Color(Palette.Card.r, Palette.Card.g, Palette.Card.b, 0.55f));
            Ui.Round(bg);
            var ring = Ui.Fill(Ui.Rect(card, "Ring"));
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(14, 3); ri.type = Image.Type.Sliced; ri.color = Palette.Good; ri.raycastTarget = false; ri.fillCenter = false;
            var plus = Ui.Label(card, "+", 72, TextAnchor.MiddleCenter, Palette.Good);
            plus.rectTransform.anchorMin = new Vector2(0, 0.3f); plus.rectTransform.anchorMax = Vector2.one;
            plus.rectTransform.offsetMin = plus.rectTransform.offsetMax = Vector2.zero;
            plus.raycastTarget = false;
            var t = Ui.Label(card, label, 22, TextAnchor.MiddleCenter, Palette.Good);
            t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = new Vector2(1, 0.32f);
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
            var b = card.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            if (onTap != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onTap(); });
            else { b.interactable = false; card.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f; }
            return card;
        }

        /// <summary>장수 복귀 (which = null이면 모두 → 깃발 거둠). 거두며 나온 수입은 바로 받는다.</summary>
        private static void Recall(GameApp app, RectTransform root, string flagKey, List<string> which)
        {
            var ctx = app.Context;
            var end = Loading.Begin(); // 공통 로딩 (H5): 회수 → 수입 받기 → 장부 다시 받기까지
            ctx.RecallFlag(new RecallRequest { FlagKey = flagKey, GeneralIds = which }, r =>
            {
                NamesFetched = false;
                if (r == null || !r.Ok)
                {
                    Fail(ctx, r == null ? ctx.T("ui.hire.failed") : ctx.T("ui.terr.recall." + r.Reason));
                    Reload(app, root, end); // 바뀐 깃발 · 수입을 다시 받아 그린다
                    return;
                }
                // 거두며 나온 수입 우편은 바로 받는다 (2026-11-16 사용자: 수입은 우편함을 거치지 않고)
                ctx.ClaimMailWhere(m => m.Kind == MailKinds.TerritoryIncome && m.RegionId == flagKey, sum =>
                {
                    string got = sum == null ? null : MailScreen.Amounts(ctx, sum);
                    Notice = r.Flag == null ? (got != null ? ctx.T("ui.terr.recall.removedGot", got) : ctx.T("ui.terr.recall.removed")) : ctx.T("ui.terr.recall.ok");
                    Reload(app, root, end); // 바뀐 깃발 · 수입을 다시 받아 그린다
                });
            });
        }

        /// <summary>캡처 투어: 남의 깃발 판 (정찰 대강 · 전장).</summary>
        internal static void OtherFlagSheetForTour(GameApp app, RectTransform root, TerritoryOwner o)
        {
            GeoPoint here = Last != null && Last.Ok ? Last.Point : FakeLocationService.Default;
            OpenOtherFlagSheet(app, root, o, here, false);
        }

        /// <summary>캡처 투어: 깃발 꽂기 판 (지금 위치 자리).</summary>
        internal static void PlantSheetForTour(GameApp app, RectTransform root)
        {
            GeoPoint here = Last != null && Last.Ok ? Last.Point : FakeLocationService.Default;
            OpenPlantSheet(app, root, here, here, TerritoryFlags.RadiusOf(app.Context.Defs, app.Context.State));
        }

        /// <summary>캡처 투어: 내 깃발 판 — 내 깃발이 있으면 첫 깃발, 없으면 기본 편성 장수 둘로 만든 보기용 깃발 (누르면 서버가 거절, 그림 확인용).</summary>
        internal static void FlagSheetForTour(GameApp app, RectTransform root)
        {
            var ctx = app.Context;
            TerritoryOwner flag = null;
            if (Owners != null) foreach (var o in Owners.Values) if (o.OwnerAccountId == ctx.AccountId) { flag = o; break; }
            if (flag == null)
            {
                var comps = ctx.State.CompositionsFor(null);
                var ids = new List<string>();
                foreach (var c in comps) if (c.GeneralId != null && ids.Count < 2) ids.Add(c.GeneralId);
                GeoPoint here = Last != null && Last.Ok ? Last.Point : FakeLocationService.Default;
                flag = new TerritoryOwner
                {
                    RegionId = FlagDefs.KeyOf(ctx.Territory.Flags.CellOf(here)), OwnerAccountId = ctx.AccountId, GeneralIds = ids, GeneralId = ids.Count > 0 ? ids[0] : null,
                    RadiusM = TerritoryFlags.RadiusOf(ctx.Defs, ctx.State), Pending = new Dictionary<string, long> { { "supply", 36000 }, { "gold", 192 } },
                };
            }
            OpenFlagSheet(app, root, flag);
        }

        /// <summary>[지도] 세그먼트로 바꾸고 그 깃발이 가운데 오게 (내 위치에서 옮긴 양 = 깃발 − 내 위치).</summary>
        private static void ShowOnMap(GameApp app, TerritoryOwner flag)
        {
            var fd = app.Context.Territory?.Flags;
            Seg = "map";
            if (fd != null && FlagDefs.TryParseKey(flag.RegionId, out var cell))
            {
                GeoPoint here = Last != null && Last.Ok ? Last.Point : FakeLocationService.Default;
                PanM = new Vector2(
                    (cell.LonE6 - here.LonE6) * fd.MetersPerDegreeLon / (float)GeoPoint.Scale,
                    (cell.LatE6 - here.LatE6) * fd.MetersPerDegreeLat / (float)GeoPoint.Scale);
                Zoom = 1;
            }
            app.ShowMain("territory");
        }

        /// <summary>[내 깃발] 세그먼트: 내가 꽂은 깃발 카드 목록 (여러 곳에 흩어져 지도로 보기 불편해서, 2026-11-27 사용자).</summary>
        private static void BuildFlagList(GameApp app, RectTransform root, RectTransform page)
        {
            var ctx = app.Context;
            var list = Ui.ScrollList(page, "Flags", 18, 25);
            ScrollMemory.Keep(list, "territory.flags");
            Ui.Fill((RectTransform)list.parent.parent);
            if (!ctx.OnlineEnabled) { Ui.EmptyNote(list, ctx.T("ui.territory.needOnline")); return; }
            if (Owners == null)
            {
                var loading = Ui.EmptyNote(list, ctx.T("ui.hire.loading"));
                ctx.LoadTerritory(res =>
                {
                    if (loading == null) return;
                    // 못 받았으면 "깃발 없음"이 아니라 못 받았다고 (목록은 비워 두지 않아 다음에 열 때 다시 받는다, 2026-12-06 검토 7-29)
                    if (res == null) { loading.text = ctx.T("ui.hire.failed"); loading.color = Palette.Bad; return; }
                    var owners = new Dictionary<string, TerritoryOwner>();
                    foreach (var o in res.Owners) owners[o.RegionId] = o;
                    Owners = owners;
                    app.ShowMain("territory");
                });
                return;
            }
            var mine = new List<TerritoryOwner>();
            foreach (var o in Owners.Values) if (o.OwnerAccountId == ctx.AccountId) mine.Add(o);
            mine.Sort((a, b) => a.SinceUnixSeconds.CompareTo(b.SinceUnixSeconds));
            if (mine.Count == 0) { Ui.EmptyNote(list, ctx.T("ui.terr.flagsEmpty")); return; }
            foreach (var o in mine)
            {
                var card = Ui.Card(list, "Flag_" + o.RegionId, 22, 10);
                FlagBody(app, root, card, o, null, true);
            }
            if (Notice != null) { Game.Unity.UI.Toast.Show(Notice); Notice = null; }
        }

        // ---------------- 지도 위 버튼 (2026-11-29 사용자: 시안 A 둥근 아이콘) ----------------

        private const float MapCtlSize = 72f;
        /// <summary>캡처 투어: 지도를 열자마자 연합 가입 유도 창 (연합이 없을 때).</summary>
        internal static bool TourJoinPrompt;
        internal static GameScreen JoinPromptForTour() { TourJoinPrompt = true; return new MainScreen("territory"); }

        /// <summary>지도 모서리에 붙는 가로 버튼 줄.</summary>
        private static RectTransform MapBar(RectTransform map, Vector2 corner, Vector2 offset)
        {
            var bar = Ui.Rect(map, "MapBar");
            bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            bar.anchorMin = bar.anchorMax = bar.pivot = corner;
            bar.anchoredPosition = offset;
            var h = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleCenter;
            var fit = bar.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return bar;
        }

        /// <summary>켜기 · 끄기 버튼 (보일 깃발): 켜짐 = 초록 원 · 흰 아이콘, 꺼짐 = 한지 원 · 흐린 아이콘.</summary>
        private static void MapToggle(RectTransform bar, string icon, bool on, System.Action tap) => MapButton(bar, icon, null, tap, on);

        private static readonly Color AttendGilt = new Color(0.86f, 0.66f, 0.2f);

        /// <summary>
        /// 출석 버튼 표시: 오늘 받을 차례 = 달력을 인주색으로 + 금빛 고리 (두 겹이 번갈아 퍼짐) + 오른쪽 위 붉은 점, 오늘 받음 = 오른쪽 아래 초록 확인 표시, 모름 = 없음.
        /// </summary>
        private static void AttendMark(GameContext ctx, RectTransform button)
        {
            foreach (string name in new[] { "AttendFx", "AttendMark" })
            {
                var old = button.Find(name);
                if (old != null) { old.name = "Old"; Object.Destroy(old.gameObject); }
            }
            var icon = button.Find("Icon");
            bool? due = ctx.AttendanceDue;
            if (icon != null) icon.GetComponent<Image>().color = due == true ? Palette.Seal : Palette.TextDim;
            if (due == null) return;
            var mark = Ui.Fill(Ui.Rect(button, "AttendMark")); // 버튼 위: 붉은 점 · 확인 표시
            if (due == true)
            {
                var fx = Ui.Fill(Ui.Rect(button, "AttendFx")); // 버튼 둘레: 금빛 고리 + 퍼지는 두 겹
                for (int k = 0; k < 2; k++)
                {
                    var wave = Ui.Fill(Ui.Rect(fx, "Wave" + k));
                    var wi = wave.gameObject.AddComponent<Image>();
                    wi.sprite = UiKit.Ring(64, 6); wi.type = Image.Type.Sliced; wi.fillCenter = false; wi.raycastTarget = false;
                    wi.color = AttendGilt;
                    var p = wave.gameObject.AddComponent<PulseFx>();
                    p.Target = wi; p.Phase = k * 0.5f;
                }
                var top = Ui.Fill(Ui.Rect(fx, "Ring"));
                top.offsetMin = new Vector2(-3, -3); top.offsetMax = new Vector2(3, 3);
                var ti = top.gameObject.AddComponent<Image>();
                ti.sprite = UiKit.Ring(64, 5); ti.type = Image.Type.Sliced; ti.fillCenter = false; ti.raycastTarget = false;
                ti.color = AttendGilt;
                var dot = Ui.Rect(mark, "Dot");
                dot.anchorMin = dot.anchorMax = dot.pivot = new Vector2(1f, 1f);
                dot.sizeDelta = new Vector2(22, 22);
                dot.anchoredPosition = new Vector2(2, 2);
                var di = Ui.Background(dot, Palette.Seal);
                di.sprite = UiShapes.Circle;
                di.raycastTarget = false;
                mark.SetAsLastSibling();
                return;
            }
            var badge = Ui.Rect(mark, "Done");
            badge.anchorMin = badge.anchorMax = badge.pivot = new Vector2(1f, 0f);
            badge.sizeDelta = new Vector2(28, 28);
            badge.anchoredPosition = new Vector2(4, -4);
            var bi = Ui.Background(badge, Palette.Good);
            bi.sprite = UiShapes.Circle;
            bi.raycastTarget = false;
            var chk = Ui.Rect(badge, "Check");
            chk.anchorMin = chk.anchorMax = chk.pivot = new Vector2(0.5f, 0.5f);
            chk.sizeDelta = new Vector2(18, 18);
            var ci = Ui.Background(chk, Ui.OnAccent);
            ci.sprite = SegmentArt.Icon("ico.check");
            ci.preserveAspect = true;
            ci.raycastTarget = false;
        }

        /// <summary>지도 둥근 버튼 하나: icon(코드 아이콘 "ico.*", "locate" = 내 위치 과녁) 또는 글자(+ · −). on이면 초록.</summary>
        private static RectTransform MapButton(RectTransform bar, string icon, string glyph, System.Action tap, bool on = false)
        {
            var b = Ui.Rect(bar, "Map_" + (icon ?? glyph));
            var le = b.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = MapCtlSize;
            var bg = Ui.Background(b, on ? Palette.ButtonActive : Palette.Card);
            bg.sprite = UiShapes.Circle;
            var ring = Ui.Rect(b, "Ring");
            Ui.Fill(ring);
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(64, 3);
            ri.type = Image.Type.Sliced;
            ri.fillCenter = false;
            ri.color = on ? Color.Lerp(Palette.ButtonActive, Color.black, 0.35f) : Palette.Line;
            ri.raycastTarget = false;
            Color ink = on ? Ui.OnAccent : Palette.Text;
            float s = MapCtlSize * 0.5f;
            if (icon == "locate") Locate(b, s, ink);
            else if (icon != null)
            {
                var pic = Ui.Rect(b, "Icon");
                pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 0.5f);
                pic.sizeDelta = new Vector2(s, s);
                var img = Ui.Background(pic, on ? ink : Palette.TextDim);
                img.sprite = SegmentArt.Icon(icon);
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            else
            {
                var t = Ui.Label(b, glyph, 40, TextAnchor.MiddleCenter, ink);
                t.fontStyle = FontStyle.Bold;
                t.raycastTarget = false;
                Ui.Fill(t.rectTransform);
            }
            var btn = b.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() => { Sfx.Play("click", 0.5f); tap(); });
            return b;
        }

        /// <summary>내 위치 과녁: 고리 + 가운데 점 + 네 방향 짧은 금 (흔한 지도 앱의 내 위치 아이콘).</summary>
        private static void Locate(RectTransform b, float s, Color ink)
        {
            var ring = Ui.Rect(b, "LocRing");
            ring.anchorMin = ring.anchorMax = new Vector2(0.5f, 0.5f);
            ring.sizeDelta = new Vector2(s * 0.8f, s * 0.8f);
            var ri = ring.gameObject.AddComponent<Image>();
            ri.sprite = UiKit.Ring(32, 4);
            ri.type = Image.Type.Sliced;
            ri.fillCenter = false;
            ri.color = ink;
            ri.raycastTarget = false;
            var dot = Ui.Rect(b, "LocDot");
            dot.anchorMin = dot.anchorMax = new Vector2(0.5f, 0.5f);
            dot.sizeDelta = new Vector2(s * 0.3f, s * 0.3f);
            var di = Ui.Background(dot, ink);
            di.sprite = UiShapes.Circle;
            di.raycastTarget = false;
            foreach (var d in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
            {
                var tick = Ui.Rect(b, "LocTick");
                tick.anchorMin = tick.anchorMax = new Vector2(0.5f, 0.5f);
                tick.sizeDelta = d.x != 0 ? new Vector2(s * 0.18f, 4f) : new Vector2(4f, s * 0.18f);
                tick.anchoredPosition = d * (s * 0.49f);
                Ui.Background(tick, ink).raycastTarget = false;
            }
        }

        /// <summary>못 누르는 지도 버튼 (줌 끝): 흐리게 · 안 눌림.</summary>
        private static void Dim(RectTransform b)
        {
            var btn = b.GetComponent<Button>();
            if (btn != null) btn.interactable = false;
            var g = b.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0.4f;
        }

        /// <summary>
        /// 위치가 필요할 때만 (깃발 꽂기 · 공격): 이미 알면 바로, 아니면 처음 한 번 동의를 묻고 위치를 확인한다. 확인하면 지도를 내 위치로.
        /// then(ok) — ok면 Last에 위치가 있다.
        /// </summary>
        /// <param name="force">받아 둔 위치가 있어도 새로 받음 ([내 위치] 단추).</param>
        private static void WithLocation(GameApp app, RectTransform root, System.Action<bool> then, bool force = false)
        {
            var ctx = app.Context;
            if (!force && Last != null && Last.Ok && !Last.Mock && Time.realtimeSinceStartup - _lastAt < LocationFreshSeconds) { then(true); return; } // 10분 안에 받은 위치면 그대로 (가짜 위치 앱이 만든 것이면 껐는지 다시 본다, R-200)
            void Ask()
            {
                // 확인하는 동안 공통 로딩 (화면 누름 막음): GPS는 길면 20초, 권한 창은 60초 — 그사이 지도를 한 번 더 누르면 두 번째 요청이 바로 실패해
                // 실패 알림과 다시 그리기가 났고, 그 뒤 첫 요청이 성공해도 꽂기 판이 열리지 않았다 (2026-12-06 검토 7-26)
                ctx.Location.Request(Loading.Wrap<LocationResult>(r =>
                {
                    // 다시 받다가 실패하면 전에 받은 위치를 그대로 (GPS가 잠깐 안 잡혀도 꽂기가 막히지 않게)
                    if (r != null && r.Ok) { Last = r; _lastAt = Time.realtimeSinceStartup; }
                    else if (Last == null || !Last.Ok) Last = r;
                    NamesFetched = false;
                    PanM = Vector2.zero;
                    then(Last != null && Last.Ok);
                }));
            }
            if (ctx.LocationConsented) { Ask(); return; }
            Ui.Confirm(root, ctx.T("ui.terr.consent.title"), ctx.T("ui.terr.consent.body"), ctx.T("ui.terr.consent.agree"), () => { ctx.SetLocationConsent(true); Ask(); },
                (ctx.T("ui.common.cancel"), () => { }));
        }

        /// <summary>지도 아래쪽에 잠깐 뜨는 알림 (3초 뒤 사라짐). 아래 칸 대신.</summary>
        /// <summary>결과 알림 = 공통 토스트 (2026-11-20, 화면을 다시 그려도 남음). map이 없으면(화면이 닫힘) 띄우지 않는다.</summary>
        private static void Toast(RectTransform map, string text, bool bad = false)
        {
            if (map == null) return;
            Game.Unity.UI.Toast.Show(text, bad);
        }

        /// <summary>
        /// [전군 충원] 창 (R-194 · R-195, 2026-12-07 사용자 "팝업 띄워서 드래그 스타일로"): 집에 남는 예비 병력을 깃발 장수들의 통솔 한도까지 옮긴다 (곡식 없음 — 내 병력이 옮겨 갈 뿐).
        /// 맨 위 [전체] 막대 = 모든 장수를 같은 비율로 (처음 = 채울 수 있는 만큼 전부), 그 아래 집 예비 (병종마다 남는 수), 장수마다 막대 (지금 ~ 채울 수 있는 끝).
        /// 같은 병종을 여러 장수가 쓰는데 예비가 모자라면 모자란 만큼에 비례해 나눈다 (TerritoryFlags.RefillFull). [충원] = 장수마다 행동 flag.troops(+), 서버가 같은 규칙으로 검사.
        /// </summary>
        private static void OpenRefill(GameApp app, RectTransform root, TerritoryOwner flag)
        {
            var ctx = app.Context;
            var rows = TerritoryFlags.RefillRows(ctx.Defs, ctx.State, flag);
            var full = TerritoryFlags.RefillFull(rows);
            long most = 0;
            foreach (long f in full) most += f;
            if (most <= 0) { Toast(root, ctx.T("ui.flagCard.refillNone"), true); return; }
            var add = (long[])full.Clone();
            string key = flag.RegionId;

            var dim = Ui.Rect(root, "RefillDim");
            dim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Fill(dim);
            var cdim = Ui.Background(dim, new Color(0.08f, 0.06f, 0.05f, 0.55f));
            var db = dim.gameObject.AddComponent<Button>();
            db.targetGraphic = cdim; db.transition = Selectable.Transition.None;
            void Close() { if (dim != null) Object.Destroy(dim.gameObject); }
            db.onClick.AddListener(Close);
            dim.SetAsLastSibling();
            var box = Ui.Rect(dim, "Refill");
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            var bi = Ui.Background(box, Palette.Background);
            bi.sprite = UiArt.Frame(20f);
            bi.type = Image.Type.Sliced;
            box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // 창 누름이 바깥(닫기)으로 새지 않게
            UiKit.DressPanel(box, bi, cdim, "pop.confirm");
            Ui.Column(box, 10, 34);

            long Sum() { long s = 0; foreach (long a in add) s += a; return s; }
            // 집 예비: 병종마다 (보유 − 다른 장수 부대 − 이번에 보낼 인원)
            string HomeLine()
            {
                var parts = new List<string>();
                var seen = new List<string>();
                foreach (var r in rows)
                {
                    if (seen.Contains(r.UnitId)) continue;
                    seen.Add(r.UnitId);
                    long used = 0;
                    for (int i = 0; i < rows.Count; i++) if (rows[i].UnitId == r.UnitId) used += add[i];
                    parts.Add(FormationTabView.TroopName(ctx, r.TroopType) + " <b>" + System.Math.Max(0, r.Pool - used).ToString("N0") + "</b>");
                }
                return ctx.T("ui.refill.home") + "   " + string.Join("  ·  ", parts);
            }
            Text homeText = null, goText = null;
            var addTexts = new List<Text>();
            void Live()
            {
                if (homeText != null) homeText.text = HomeLine();
                for (int i = 0; i < addTexts.Count && i < add.Length; i++) addTexts[i].text = add[i] > 0 ? "+" + add[i].ToString("N0") : "";
                if (goText != null) goText.text = ctx.T("ui.refill.go", Sum().ToString("N0"));
            }
            void Build()
            {
                for (int i = box.childCount - 1; i >= 0; i--) { var old = box.GetChild(i).gameObject; old.SetActive(false); Object.Destroy(old); }
                addTexts.Clear();
                var t = Ui.Label(box, ctx.T("ui.flagCard.refillAll"), 40, TextAnchor.MiddleCenter);
                t.font = Ui.TitleFont;
                Ui.Size(t, 68);
                // 전체: 끄는 동안 모든 줄의 숫자가 같이 바뀌고, 손을 떼면 줄 막대도 그 자리로
                Ui.AmountSlider(box, ctx.T("ui.refill.all"), Sum(), 0, most, FormationTabView.Step, v => { add = TerritoryFlags.RefillSplit(full, v); Live(); }, _ => Build(), 64);
                homeText = Ui.Label(box, "", 24, TextAnchor.MiddleLeft, Palette.TextDim);
                homeText.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(homeText, 40);
                float h = 68f + 74f + 50f;
                // 장수마다 (4명까지는 그대로, 넘으면 스크롤)
                const float RowH = 118f;
                Transform list = box;
                if (rows.Count > 4)
                {
                    var content = Ui.ScrollList(box, "Rows", 6, 0);
                    Ui.Size((RectTransform)content.parent.parent, RowH * 4f);
                    list = content;
                    h += RowH * 4f + 10f;
                }
                else h += rows.Count * (RowH + 10f);
                for (int i = 0; i < rows.Count; i++)
                {
                    int k = i;
                    var r = rows[i];
                    var cell = Ui.Rect(list, "Row_" + r.GeneralId);
                    Ui.Size(cell, RowH);
                    Ui.Column(cell, 0, 0);
                    var top = Ui.Row(cell, "Head", 44, 10);
                    var th = top.GetComponent<HorizontalLayoutGroup>();
                    th.childForceExpandWidth = false; th.childAlignment = TextAnchor.MiddleLeft;
                    var nm = Ui.Label(top, "<b>" + ctx.GeneralName(r.GeneralId) + "</b>  " + Ui.Colored(FormationTabView.TroopName(ctx, r.TroopType) + " · " + ctx.T("ui.refill.cap", r.Cap.ToString("N0")), Palette.TextDim), 26, TextAnchor.MiddleLeft);
                    nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                    Ui.Size(nm, 44, -1, -1, 1);
                    var at = Ui.Label(top, "", 28, TextAnchor.MiddleRight, FlagViews.MineGreen);
                    at.fontStyle = FontStyle.Bold; at.horizontalOverflow = HorizontalWrapMode.Overflow;
                    Ui.Size(at, 44, 200).flexibleWidth = 0;
                    addTexts.Add(at);
                    long reach = System.Math.Min(r.Short, System.Math.Max(0, r.Pool)); // 이 줄 혼자 다 써도 닿는 끝
                    if (reach <= 0)
                    {
                        Ui.Size(Ui.Label(cell, ctx.T("ui.refill.noHome"), 22, TextAnchor.MiddleLeft, Palette.Bad), 64);
                        continue;
                    }
                    // 막대 = 지금 인원 ~ 채울 수 있는 끝. 다른 줄이 같은 예비를 쓰고 있으면 손을 뗄 때 남은 만큼으로 맞춘다
                    Ui.AmountSlider(cell, null, r.Now + add[k], r.Now, r.Now + reach, FormationTabView.Step,
                        v => { add[k] = System.Math.Min(System.Math.Max(0, v - r.Now), TerritoryFlags.RefillRoom(rows, add, k)); Live(); },
                        _ => Build(), 64);
                }
                var foot = Ui.Row(box, "Buttons", 92, 16);
                var fh = foot.GetComponent<HorizontalLayoutGroup>();
                fh.childControlWidth = true; fh.childForceExpandWidth = true;
                Ui.Size(Ui.SecondaryButton(foot, ctx.T("ui.common.cancel"), Close, 92, 28), 92, 0).flexibleWidth = 1;
                var go = Ui.PrimaryButton(foot, "", () =>
                {
                    if (Sum() <= 0) { Game.Unity.UI.Toast.Show(ctx.T("ui.refill.nothing"), bad: true); return; }
                    Close();
                    bool done = true;
                    for (int i = 0; i < rows.Count; i++)
                        if (add[i] > 0) done &= ctx.Do(PlayerActionRunner.FlagTroops(key, rows[i].GeneralId, rows[i].UnitId, add[i]));
                    var end = Loading.Begin();
                    ctx.Flush(r =>
                    {
                        // 서버가 받지 않았으면 앱이 "서버가 받지 않았습니다" 창을 띄운다 (GameContext.Reverted) — 여기서는 기기 규칙에서 막힌 것만
                        if (!done) Fail(ctx, ctx.T("ui.refill.failed"));
                        // 서버에 닿지 않았으면 (대기) 깃발은 아직 안 채워졌다: "충원 완료"가 아니라 닿지 않았다고 알린다 (2026-12-06 검토 7-28)
                        else if (r != null && r.Outcome == SyncOutcomes.Queued) Fail(ctx, ctx.T("ui.online.queued"));
                        else if (r == null || r.Outcome != SyncOutcomes.Rejected) Notice = ctx.T("ui.flagCard.refillDone");
                        Reload(app, root, end); // 서버가 채운 깃발을 다시 받아 그림
                    });
                }, 92, 32);
                Ui.Size(go, 92, 0).flexibleWidth = 1;
                goText = go.GetComponentInChildren<Text>();
                h += 104f;
                box.sizeDelta = new Vector2(900, h + 68f + 10f * 4f);
                Live();
            }
            Build();
        }

        /// <summary>
        /// 서버가 받지 않았거나 닿지 않았을 때 (2026-12-07 사용자 "서버 통신 뒤 오류나면 오류 팝업"): 지나가는 알림이 아니라 [확인]을 눌러야 닫히는 창.
        /// 화면을 다시 그려도 남는다 (알림 층).
        /// </summary>
        private static void Fail(GameContext ctx, string text) => Game.Unity.UI.Toast.Error(ctx.T("ui.fail.title"), text, ctx.T("ui.common.ok"));

        /// <summary>
        /// 깃발 하나 수입 받기 → 바로 자원에 (2026-11-16 사용자: 깃발 위 수입 · [수입 받기]를 누르면 받아지게).
        /// 서버가 수입을 우편으로 만들고(R-47), 기기가 그 우편을 곧바로 받는다 (mail.claim, 서버가 같은 규칙으로 확인). 영토 화면에 남는다.
        /// </summary>
        private static void CollectOne(GameApp app, RectTransform root, string regionId)
        {
            var ctx = app.Context;
            var end = Loading.Begin(); // 공통 로딩 (H5, 사용자 예: 깃발 수입 → 토스트까지): 걷기 → 받기 → 장부 다시 받기까지
            ctx.CollectFlag(regionId, r =>
            {
                if (r == null) { end(); Fail(ctx, ctx.T("ui.hire.failed")); if (root != null) app.ShowMain("territory"); return; }
                // 이 깃발의 수입 우편 (방금 것 + 전에 남은 것)을 우편함에서 찾아 바로 받는다
                ctx.ClaimMailWhere(m => m.Kind == MailKinds.TerritoryIncome && m.RegionId == regionId, sum =>
                {
                    string got = sum == null ? null : MailScreen.Amounts(ctx, sum);
                    if (sum == null) Fail(ctx, ctx.T("ui.hire.failed"));
                    else Notice = got == null ? ctx.T("ui.territory.nothing") : ctx.T("ui.territory.got", got);
                    Reload(app, root, end); // 바뀐 깃발 · 수입을 다시 받아 그린다
                });
            });
        }

        /// <summary>
        /// 남의 깃발 판 (2026-12-06 깃발 카드 공용): 적 = 깃발 카드 (수비 쪽 미니맵 · 매복 · 함정 · 장수 "?", 적 정보 없음) + 승패 조건 줄 + [공격].
        /// 연합 = 깃발 카드 (다 보임, [거두기] 없음).
        /// </summary>
        private static void OpenOtherFlagSheet(GameApp app, RectTransform root, TerritoryOwner o, GeoPoint here, bool ally)
        {
            var ctx = app.Context;
            long now = ctx.Clock.UtcNow.ToUnixTimeSeconds();
            var (content, close) = Ui.BottomSheet(root, null, ally ? 520 : 640);
            Ui.Column(content, 14, 0);
            // 2026-12-03 사용자 "상대방 정보 알 필요 없어 — 모르고 공격했다가 실패하는 게 이 게임의 핵심": 수비 배치 · 매복 · 함정 · 장수 수는 "?"
            FlagViews.FlagCard(app, root, content, o, ally ? FlagViews.Kind.Ally : FlagViews.Kind.Enemy, close);
            if (ally) { Ui.FitSheet(content); return; }
            string loc = Last != null && Last.Ok ? Last.Point.ToString() : null;
            // 위치를 모르면 [공격]을 누를 때 동의 · 확인한 뒤 검사 (위치는 공격 · 꽂기 때만)
            string err = loc == null ? null : TerritoryFlags.CheckSiege(ctx.Territory, ctx.Defs, ctx.State, ctx.AccountId, Owners, o.RegionId, now);
            if (err == null)
            {
                string key = o.RegionId; var def = o.Defense;
                Ui.PrimaryButton(content, ctx.T("ui.terr.attack"), () =>
                {
                    close();
                    WithLocation(app, root, ok =>
                    {
                        if (root == null) return; // 기다리는 동안 다른 탭 · 화면으로 갔다: 공성전 준비를 보내지 않는다 (전에는 보내고 화면까지 바꿨다, 2026-12-06 검토 7-27)
                        string at = ok ? Last.Point.ToString() : null;
                        string why = !ok ? ctx.T("ui.territory.failed", Last?.Reason ?? "?")
                            : WhyText.Of(ctx, TerritoryFlags.CheckSiege(ctx.Territory, ctx.Defs, ctx.State, ctx.AccountId, Owners, key, ctx.Clock.UtcNow.ToUnixTimeSeconds()));
                        if (why != null) { Notice = why; if (root != null) app.ShowMain("territory"); return; }
                        // 공성전 준비 (R-113): 서버에 준비 시작 → 준비 시간이 있으면 카운트다운 화면, 없으면 바로 출진
                        ctx.StartSiege(new SiegeRequest { FlagKey = key, Location = at }, Loading.Wrap<SiegeResponse>(sr =>
                        {
                            if (sr == null) { Fail(ctx, ctx.T("ui.hire.failed")); if (root != null) app.ShowMain("territory"); return; }
                            if (!sr.Ok) { Fail(ctx, sr.Reason == SiegeReasons.Busy ? ctx.T("ui.siege.busy") : sr.Message != null ? WhyText.Of(ctx, sr.Message) : ctx.T("ui.siege.cannot")); if (root != null) app.ShowMain("territory"); return; }
                            if (sr.StartsAtUnixSeconds > ctx.Clock.UtcNow.ToUnixTimeSeconds()) app.Show(new SiegePrepScreen(key, at, def, sr.StartsAtUnixSeconds));
                            else app.Show(new TerritorySortieScreen(key, at, def));
                        }));
                    });
                }, 100, 32);
            }
            else Ui.Label(content, o.ProtectedUntilUnixSeconds > now ? ctx.T("ui.terr.protected", (o.ProtectedUntilUnixSeconds - now + 59) / 60) : WhyText.Of(ctx, err), 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.FitSheet(content);
        }

        /// <summary>
        /// 떠돌이 부대 판 (R-218, 2027-01-03 사용자 "동일한 UI"): 적 깃발 판 그대로 — 생산 · 창고 값은 "-". 내 위치는 보지 않으므로 [공격]은 바로 공격 준비로.
        /// </summary>
        private static void OpenBandSheet(GameApp app, RectTransform root, Band band)
        {
            var ctx = app.Context;
            var (content, close) = Ui.BottomSheet(root, null, 640);
            Ui.Column(content, 14, 0);
            FlagViews.FlagCard(app, root, content, Bands.AsFlag(band), FlagViews.Kind.Enemy, close, name: ctx.T("ui.band.name"));
            string Error()
            {
                long now = ctx.Clock.UtcNow.ToUnixTimeSeconds(), until = Bands.WaitUntil(ctx.State, band.Key, now);
                string why = Bands.Check(ctx.Defs, ctx.Territory, ctx.State, band.Key, now);
                if (why != null) return until > 0 && now < band.EndsAt ? ctx.T("ui.band.wait", (until - now + 59) / 60) : WhyText.Of(ctx, why);
                return Owners == null ? null : WhyText.Of(ctx, Bands.CheckReach(ctx.Territory, ctx.AccountId, Owners, band.Key));
            }
            string err = Error();
            if (err == null)
                Ui.PrimaryButton(content, ctx.T("ui.terr.attack"), () =>
                {
                    string why = Owners == null ? ctx.T("ui.territory.needOnline") : Error();
                    if (why != null) { Game.Unity.UI.Toast.Show(why, bad: true); return; }
                    close();
                    app.Show(new TerritorySortieScreen(band.Key, Last != null && Last.Ok ? Last.Point.ToString() : null));
                }, 100, 32);
            else Ui.Label(content, err, 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.FitSheet(content);
        }

        /// <summary>떠돌이 부대 표식: 둥근 판 위 흰 말.</summary>
        private static void HorseMarker(RectTransform parent, Vector2 pos, Color c, float size)
        {
            Disc(parent, pos, size + 6, Color.white);
            Disc(parent, pos, size, c);
            Icons.Centered(parent, "ico.horse", size * 0.74f, Color.white).rectTransform.anchoredPosition = pos;
        }

        private static void Marker(GameContext ctx, RectTransform parent, Vector2 pos, Color c, string letter, float size)
        {
            Box(parent, pos + new Vector2(0, size * 0.5f), new Vector2(4, size * 1.1f), new Color(0.16f, 0.13f, 0.1f));
            var flag = Box(parent, pos + new Vector2(size * 0.45f, size * 0.85f), new Vector2(size * 0.9f, size * 0.6f), c);
            var t = Ui.Label(flag, letter, (int)(size * 0.42f), TextAnchor.MiddleCenter, Color.white);
            Ui.Fill(t.rectTransform);
        }

        private static RectTransform Chip(RectTransform parent, Vector2 pos, string text, Color back, Color? fore = null)
        {
            var rt = Ui.Rect(parent, "Chip");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(Mathf.Max(70, text.Length * 18 + 30), 40);
            Ui.Round(Ui.Background(rt, back));
            var t = Ui.Label(rt, text, 20, TextAnchor.MiddleCenter, fore ?? Color.white);
            Ui.Fill(t.rectTransform);
            return rt;
        }
    }

    /// <summary>
    /// 연합 (territory.md 6장, R-49 · R-50 · R-214). 2027-01-01 사용자가 고른 시안: 들어가 있으면 내 연합만 (문장 · 인원 막대 · 공지 · 가입 신청 · 바로 가입 스위치 ·
    /// 연합원 한 줄씩), 아니면 연합 찾기만 (이름 찾기 · 만들기 · 자리 있는 곳만 · 정렬 · 목록). 연합장은 연합원을 눌러 넘기기 · 내보내기.
    /// </summary>
    public sealed class AllianceScreen : GameScreen
    {
        private int _max = 30;
        /// <summary>
        /// 마지막으로 받은 연합 목록 (앱이 켜져 있는 동안, 2026-12-02 사용자 "연합탭 누르면 2번 빤짝임"): 탭을 열면 이것부터 바로 그리고,
        /// 뒤에서 새로 받아(닉네임까지) 그린 것과 다를 때만 그 자리에서 다시 그린다. 처음 한 번만 "불러오는 중".
        /// </summary>
        private static AllianceListResponse _cache;
        /// <summary>계정이 바뀜: 앞 계정이 받은 연합 목록을 잊는다 (2026-12-06 검토 7-24).</summary>
        internal static void ForgetAccount() { _cache = null; _search = ""; }
        /// <summary>지금 그려 둔 목록의 지문 (목록 JSON + 보이는 닉네임).</summary>
        private string _drawn;

        // 고른 정렬 · 거르기 (앱을 켜 둔 동안 기억)
        private static string _memberSort = "flags", _listSort = "members", _search = "";
        private static bool _roomOnly = true;
        /// <summary>신청을 하나 처리한 뒤 남은 신청이 있으면 신청 창을 다시 연다.</summary>
        private static bool _moreRequests;

        private static readonly Color Ink = new Color(0.11f, 0.12f, 0.17f);
        private static readonly Color GoldC = new Color(0.86f, 0.66f, 0.18f);
        private static readonly Color GoldDark = new Color(0.56f, 0.42f, 0.10f);
        private static readonly Color Green = new Color(0.20f, 0.42f, 0.25f);
        private static readonly Color[] CrestColors =
        {
            new Color(0.62f, 0.20f, 0.17f), new Color(0.20f, 0.42f, 0.25f), new Color(0.22f, 0.34f, 0.58f),
            new Color(0.47f, 0.31f, 0.63f), new Color(0.72f, 0.55f, 0.18f), new Color(0.30f, 0.30f, 0.33f),
        };

        public override void Build()
        {
            // [연합] 탭 (공통 타이틀, 탭이라 뒤로 없음)
            var (_, list, _, _) = Ui.TitledPage(Root, T("ui.alliance.title"), null, infoGap: false);
            ScrollMemory.Keep(list, "alliance");
            if (_cache != null) Draw(list, _cache);
            else Ui.Label(list, T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            Ctx.LoadAlliances(res =>
            {
                // 지도의 연합 색 · [연합 가입] 단추도 지금 받은 것으로: 전에는 앱을 켜고 한 번만 받아, 가입 · 탈퇴 · 창설 뒤에도 옛 상태였다 (2026-12-06 검토 7-25)
                if (res != null) { TerritoryTabView.MyAllianceId = res.MineId; TerritoryTabView.AllianceChecked = true; }
                if (list == null) return;
                if (res == null)
                {
                    if (_cache != null) return; // 그려 둔 목록 그대로
                    Clear(list);
                    Ui.Label(list, T("ui.hire.failed"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.Bad);
                    return;
                }
                // 연합원 · 신청자 닉네임까지 받은 뒤 한 번만 그린다 (전에는 목록 → 닉네임 받고 화면 통째 다시 = 두 번 깜빡)
                Ctx.LoadNames(NameIds(res), () =>
                {
                    if (list == null) return;
                    _cache = res;
                    if (Sig(res) == _drawn) return;
                    Clear(list);
                    Draw(list, res);
                });
            });
        }

        private static List<string> NameIds(AllianceListResponse res)
        {
            var ids = new List<string>();
            Alliance mine = res.MineId == null ? null : res.Alliances.Find(a => a.Id == res.MineId);
            if (mine != null) { ids.AddRange(mine.Members); ids.AddRange(mine.Requests); }
            return ids;
        }

        private string Sig(AllianceListResponse res)
        {
            var sb = new System.Text.StringBuilder(Game.Online.OnlineJson.Write(res));
            foreach (var id in NameIds(res)) sb.Append('|').Append(Ctx.DisplayName(id));
            return sb.ToString();
        }

        private void Draw(RectTransform list, AllianceListResponse res)
        {
            _drawn = Sig(res);
            _max = res.MemberMax;
            Alliance mine = res.MineId == null ? null : res.Alliances.Find(a => a.Id == res.MineId);
            if (mine != null) MineView(list, mine, res.Members);
            else FindView(list, res.Alliances);
        }

        /// <summary>목록을 비움 (바로 숨겨서 지우는 프레임에 옛 줄 · 새 줄이 겹쳐 보이지 않게).</summary>
        private static void Clear(RectTransform list)
        {
            for (int i = list.childCount - 1; i >= 0; i--)
            {
                var c = list.GetChild(i).gameObject;
                c.SetActive(false);
                Object.Destroy(c);
            }
        }

        // ---------------- 공통 조각 ----------------

        /// <summary>연합 문장: 이름에 따라 정해지는 색 동그라미 + 금테 + 이름 첫 글자 (이름이 없으면 연합 그림).</summary>
        private RectTransform Crest(Transform parent, string name, float size)
        {
            var c = Ui.Rect(parent, "Crest");
            Ui.Size(c, size, size).flexibleWidth = 0;
            var ring = Ui.Background(c, GoldC); ring.sprite = UiShapes.Circle; ring.raycastTarget = false;
            var inner = Ui.Fill(Ui.Rect(c, "Inner"));
            inner.offsetMin = new Vector2(size * 0.07f, size * 0.07f); inner.offsetMax = new Vector2(-size * 0.07f, -size * 0.07f);
            var ii = Ui.Background(inner, name == null ? Palette.Seal : NameColor(name)); ii.sprite = UiShapes.Circle; ii.raycastTarget = false;
            if (string.IsNullOrEmpty(name)) { Icons.Centered(inner, "ico.alliance", size * 0.52f, Ui.OnAccent); return c; }
            var g = Ui.Label(inner, name.Substring(0, 1), Mathf.RoundToInt(size * 0.48f), TextAnchor.MiddleCenter, Ui.OnAccent);
            g.font = Ui.TitleFont;
            g.raycastTarget = false;
            Ui.Fill(g.rectTransform);
            return c;
        }

        private static Color NameColor(string name)
        {
            int h = 0;
            foreach (char ch in name ?? "") h = h * 31 + ch;
            return CrestColors[(h & 0x7fffffff) % CrestColors.Length];
        }

        /// <summary>위 띠: 먹색 바탕 · 금빛 빛살이 돌고 빛 가루가 날림 · 왼쪽 문장(떠오름) · 오른쪽 제목 · 그 아래 인원 막대 또는 한 줄.</summary>
        private void Hero(RectTransform list, string crestName, string title, string sub, string gaugeText, float gauge)
        {
            const float H = 240f, C = 168f, CX = 140f, TX = 264f;
            var art = Ui.Rect(list, "Hero");
            Ui.Size(art, H);
            var ab = Ui.Background(art, Ink); ab.sprite = UiShapes.Rounded(18); ab.type = Image.Type.Sliced;
            art.gameObject.AddComponent<RectMask2D>();
            var fx = art.gameObject.AddComponent<BannerFx>();
            fx.Height = H;
            var rays = Ui.Rect(art, "Rays");
            rays.anchorMin = rays.anchorMax = new Vector2(0f, 0.5f);
            rays.anchoredPosition = new Vector2(CX, 0);
            rays.sizeDelta = new Vector2(10, 10);
            for (int i = 0; i < 12; i++)
            {
                var r = Ui.Rect(rays, "Ray");
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
                r.pivot = new Vector2(0.5f, 0f);
                r.sizeDelta = new Vector2(i % 2 == 0 ? 80 : 40, 700);
                r.localRotation = Quaternion.Euler(0, 0, i * 30f);
                Ui.Background(r, new Color(1f, 0.82f, 0.40f, 0.09f)).raycastTarget = false;
            }
            fx.Rays = rays;
            var holder = Ui.Rect(art, "CrestHolder");
            holder.anchorMin = holder.anchorMax = new Vector2(0f, 0.5f);
            holder.anchoredPosition = new Vector2(CX, 0);
            holder.sizeDelta = new Vector2(C, C);
            var glow = Ui.Rect(holder, "Glow");
            glow.anchorMin = glow.anchorMax = new Vector2(0.5f, 0.5f);
            glow.sizeDelta = new Vector2(C * 1.27f, C * 1.27f);
            var gi = Ui.Background(glow, new Color(1f, 0.8f, 0.35f, 0.4f)); gi.sprite = UiShapes.Circle; gi.raycastTarget = false;
            fx.Glow = gi;
            var crest = Crest(holder, crestName, C);
            crest.anchorMin = crest.anchorMax = new Vector2(0.5f, 0.5f);
            crest.sizeDelta = new Vector2(C, C);
            fx.Hero = holder;
            var rnd = new System.Random((int)Game.Unity.Battle3D.GeneralLooks.Hash(crestName ?? "alliance", "crestDust")); // 고정 해시 (검토 4-10)
            for (int i = 0; i < 16; i++)
            {
                var sp = Ui.Rect(art, "Spark");
                sp.anchorMin = sp.anchorMax = new Vector2((float)rnd.NextDouble(), 1f);
                float sz = 5 + (float)rnd.NextDouble() * 8;
                sp.sizeDelta = new Vector2(sz, sz);
                var si = Ui.Background(sp, new Color(1f, 0.86f, 0.45f, 0f)); si.sprite = UiShapes.Circle; si.raycastTarget = false;
                fx.Sparks.Add((sp, si, 0.08f + (float)rnd.NextDouble() * 0.12f, (float)rnd.NextDouble()));
            }
            var tl = Ui.Label(Ui.Place(Ui.Rect(art, "Title"), TX, 52, 740, 76), title, 52, TextAnchor.MiddleLeft, Ui.OnAccent);
            tl.font = Ui.TitleFont; tl.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(tl.rectTransform);
            if (gaugeText == null)
            {
                var sl = Ui.Label(Ui.Place(Ui.Rect(art, "Sub"), TX + 2, 136, 740, 50), sub, 26, TextAnchor.MiddleLeft, new Color(0.92f, 0.88f, 0.78f));
                Ui.Fill(sl.rectTransform);
                return;
            }
            Gauge(Ui.Place(Ui.Rect(art, "Track"), TX + 2, 156, 480, 18), new Color(1, 1, 1, 0.18f), gauge);
            var gt = Ui.Label(Ui.Place(Ui.Rect(art, "GaugeText"), TX + 502, 142, 230, 46), gaugeText, 28, TextAnchor.MiddleLeft, Ui.OnAccent);
            gt.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(gt.rectTransform);
        }

        private static void Gauge(RectTransform track, Color back, float value)
        {
            var tk = Ui.Background(track, back); tk.sprite = UiShapes.Rounded(9); tk.type = Image.Type.Sliced; tk.raycastTarget = false;
            var fill = Ui.Rect(track, "Fill");
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(Mathf.Clamp01(value), 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fi = Ui.Background(fill, GoldC); fi.sprite = UiShapes.Rounded(9); fi.type = Image.Type.Sliced; fi.raycastTarget = false;
        }

        /// <summary>한 줄 카드 (높이 h, 안은 가로로 차례).</summary>
        private static RectTransform Line(RectTransform list, string name, float h)
        {
            var row = Ui.Rect(list, name);
            Ui.Size(row, h);
            var bg = Ui.Background(row, Palette.Card); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(24, 24, 0, 0); hl.spacing = 16; hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = hl.childControlHeight = true; hl.childForceExpandWidth = hl.childForceExpandHeight = false;
            return row;
        }

        private static RectTransform Pic(Transform parent, string ico, float size, Color color)
        {
            var rt = Ui.Rect(parent, "Ico");
            Ui.Size(rt, size, size).flexibleWidth = 0;
            Icons.Centered(rt, ico, size, color);
            return rt;
        }

        private static Text Part(Transform parent, string text, int size, Color color, bool bold = false, bool grow = false)
        {
            var t = Ui.Label(parent, text, size, TextAnchor.MiddleLeft, color);
            t.raycastTarget = false;
            if (bold) t.fontStyle = FontStyle.Bold;
            if (!grow) t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(t, grow ? 80 : 60, grow ? -1 : t.preferredWidth + 2, -1, grow ? 1 : -1);
            return t;
        }

        // ---------------- 1. 내 연합 ----------------

        private void MineView(RectTransform list, Alliance mine, List<AllianceMemberInfo> infos)
        {
            bool leader = mine.LeaderAccountId == Ctx.AccountId;
            Hero(list, mine.Name, mine.Name, null, T("ui.alliance.count", mine.Members.Count, _max), _max > 0 ? (float)mine.Members.Count / _max : 0f);

            // 공지: 연합장은 눌러서 고침. 공지가 없으면 연합장에게만 빈 줄
            if (leader || !string.IsNullOrEmpty(mine.Notice))
            {
                var row = Line(list, "Notice", 92);
                Pic(row, "ico.sound", 40, Palette.Seal);
                bool none = string.IsNullOrEmpty(mine.Notice);
                Part(row, none ? T("ui.alliance.noticeNone") : mine.Notice, 26, none ? Palette.TextDim : Palette.Text, grow: true);
                if (leader)
                {
                    Pic(row, "ico.edit", 36, Palette.TextDim);
                    Tap(row, () => NoticePopup(mine.Notice));
                }
            }
            if (leader && mine.Requests.Count > 0)
            {
                var row = Line(list, "Requests", 92);
                Part(row, T("ui.alliance.requests", Ui.Colored("<b>" + T("ui.alliance.requestCount", mine.Requests.Count) + "</b>", Palette.Seal)), 28, Palette.Text, true);
                var names = new List<string>();
                foreach (var who in mine.Requests) { names.Add(Ctx.DisplayName(who)); if (names.Count == 3) break; }
                Part(row, string.Join(", ", names), 24, Palette.TextDim, grow: true);
                Part(row, "›", 40, Palette.TextDim);
                Tap(row, () => RequestsPopup(mine.Requests));
                if (_moreRequests) { _moreRequests = false; RequestsPopup(mine.Requests); }
            }
            _moreRequests = false;
            if (leader)
            {
                var row = Line(list, "Open", 92);
                Part(row, T("ui.alliance.openSwitch"), 28, Palette.Text, true);
                Part(row, T(mine.Open ? "ui.alliance.openOn" : "ui.alliance.openOff"), 23, Palette.TextDim, grow: true);
                Ui.Switch(row, mine.Open, () => Manage(mine.Open ? AllianceActions.Close : AllianceActions.Open, null));
            }

            // 연합원
            var info = new Dictionary<string, AllianceMemberInfo>();
            foreach (var i in infos) info[i.AccountId] = i;
            AllianceMemberInfo Of(string id) => info.TryGetValue(id, out var x) ? x : new AllianceMemberInfo { AccountId = id };
            var head = Ui.HeaderRow(list, T("ui.alliance.members"), T("ui.generals.count", mine.Members.Count), 84);
            Ui.PickButton(head, Root, T("ui.alliance.sort." + _memberSort), new[] { ("flags", T("ui.alliance.sort.flags")), ("level", T("ui.alliance.sort.level")), ("seen", T("ui.alliance.sort.seen")) },
                _memberSort, id => { _memberSort = id; Replace(new AllianceScreen()); }, 290);
            long Key(string id) => _memberSort == "flags" ? Of(id).Flags : _memberSort == "level" ? Of(id).Level : id == Ctx.AccountId ? long.MaxValue : Of(id).LastSeenUnixSeconds;
            var members = new List<string>(mine.Members);
            members.Sort((a, b) => Key(a) != Key(b) ? Key(b).CompareTo(Key(a)) : mine.Members.IndexOf(a).CompareTo(mine.Members.IndexOf(b)));
            foreach (var who in members)
            {
                string id = who;
                var row = MemberRow(list, Of(id), id == mine.LeaderAccountId);
                if (leader && id != Ctx.AccountId) Tap(row, () => MemberPopup(Of(id)));
            }

            var leave = Ui.Label(list, T("ui.alliance.leave"), 25, TextAnchor.MiddleCenter, Palette.TextDim);
            Ui.Size(leave, 84);
            leave.raycastTarget = true;
            var lb = leave.gameObject.AddComponent<Button>();
            lb.targetGraphic = leave;
            lb.onClick.AddListener(() => Ui.ConfirmDanger(Root, T("ui.alliance.leaveTitle"), T("ui.alliance.leaveBody", mine.Name), T("ui.alliance.leaveDo"),
                () => Ctx.LeaveAlliance(Loading.Wrap<AllianceResponse>(Reopen)), (T("ui.common.cancel"), () => { })));
        }

        private static void Tap(RectTransform row, System.Action act)
        {
            var b = row.gameObject.AddComponent<Button>();
            b.targetGraphic = row.GetComponent<Image>();
            b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); act(); });
        }

        /// <summary>연합원 한 줄: 초상 · 닉네임 (연합장) · Lv · 깃발 수 · 마지막 접속. 나 = 금테.</summary>
        private RectTransform MemberRow(RectTransform list, AllianceMemberInfo m, bool isLeader)
        {
            bool me = m.AccountId == Ctx.AccountId;
            var row = Line(list, "M_" + m.AccountId, 116);
            if (me)
            {
                row.GetComponent<Image>().color = GoldC;
                var inner = Ui.Rect(row, "Inner");
                inner.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                Ui.Fill(inner);
                inner.offsetMin = new Vector2(4, 4); inner.offsetMax = new Vector2(-4, -4);
                var ii = Ui.Background(inner, Palette.Card); ii.sprite = UiShapes.Rounded(13); ii.type = Image.Type.Sliced; ii.raycastTarget = false;
            }
            string name = Ctx.DisplayName(m.AccountId);
            var pic = Ui.Rect(row, "Pic");
            Ui.Size(pic, 84, 84).flexibleWidth = 0;
            new Portrait(pic, 84, true).Show(me ? Game.Flow.AvatarGeneral.GeneralId : Game.Flow.AvatarGeneral.HiredId, name, Palette.Ally, NameColor(name));
            var col = Ui.Rect(row, "Info");
            Ui.Size(col, 92, 0, -1, 1);
            Ui.Column(col, 0, 0).childAlignment = TextAnchor.MiddleLeft;
            var top = Ui.Rect(col, "Name");
            Ui.Size(top, 46);
            var th = top.gameObject.AddComponent<HorizontalLayoutGroup>();
            th.spacing = 12; th.childAlignment = TextAnchor.MiddleLeft; th.childControlWidth = th.childControlHeight = true; th.childForceExpandWidth = th.childForceExpandHeight = false;
            Part(top, name, 29, Palette.Text, true);
            if (isLeader) Tag(top, T("ui.alliance.leader"), GoldDark);
            Ui.Size(Ui.Label(col, m.Level > 0 ? "Lv." + m.Level : "", 24, TextAnchor.MiddleLeft, Palette.TextDim), 36);
            Pic(row, "ico.flag", 34, Palette.Seal);
            Ui.Size(Part(row, m.Flags.ToString("N0"), 28, Palette.Text, true), 60, 64);
            var seen = Part(row, Seen(me ? Now : m.LastSeenUnixSeconds), 24, me ? Green : Palette.TextDim);
            seen.alignment = TextAnchor.MiddleRight;
            Ui.Size(seen, 60, 150);
            return row;
        }

        private static void Tag(Transform parent, string text, Color color)
        {
            var tag = Ui.Rect(parent, "Tag");
            var bg = Ui.Background(tag, color); bg.sprite = UiShapes.Rounded(10); bg.type = Image.Type.Sliced; bg.raycastTarget = false;
            var t = Ui.Label(tag, text, 20, TextAnchor.MiddleCenter, Ui.OnAccent);
            t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
            Ui.Size(tag, 36, t.preferredWidth + 24).flexibleWidth = 0;
            Ui.Fill(t.rectTransform);
        }

        private long Now => Ctx.Clock.UtcNow.ToUnixTimeSeconds();

        /// <summary>마지막 접속을 대강: 접속 중 (10분 안) · n분 전 · n시간 전 · 어제 · n일 전.</summary>
        private string Seen(long at)
        {
            if (at <= 0) return "";
            long s = System.Math.Max(0, Now - at);
            if (s < 600) return T("ui.alliance.seen.now");
            if (s < 3600) return T("ui.alliance.seen.minutes", s / 600 * 10);
            if (s < 86400) return T("ui.alliance.seen.hours", s / 3600);
            return s < 2 * 86400 ? T("ui.alliance.seen.yesterday") : T("ui.alliance.seen.days", s / 86400);
        }

        // ---------------- 2. 팝업: 연합원 · 신청 · 공지 · 만들기 ----------------

        private void MemberPopup(AllianceMemberInfo m)
        {
            var (page, close) = PopupBox.Open(App, 940, 320);
            string id = m.AccountId, name = Ctx.DisplayName(id);
            Ui.Column(page, 24, 40);
            MemberRow(page, m, false);
            var row = Ui.Row(page, "Buttons", 92, 16);
            void Ask(string key, string action) => Ui.ConfirmDanger(App.CurrentRoot, T("ui.alliance." + key), T("ui.alliance." + key + "Ask", name), T("ui.alliance." + key + "Do"), () => { close(); Manage(action, id); }, (T("ui.common.cancel"), () => { }));
            Ui.Size(Ui.SecondaryButton(row, T("ui.alliance.transfer"), () => Ask("transfer", AllianceActions.Transfer), 92, 28), 92, 0).flexibleWidth = 1;
            Ui.Size(Ui.SecondaryButton(row, T("ui.alliance.kick"), () => Ask("kick", AllianceActions.Kick), 92, 28), 92, 0).flexibleWidth = 1;
        }

        private void RequestsPopup(List<string> requests)
        {
            float h = Mathf.Min(1300, 190 + requests.Count * 116);
            var (page, close) = PopupBox.Open(App, 940, h);
            var t = Ui.Label(Ui.Place(Ui.Rect(page, "Title"), 40, 30, 860, 70), T("ui.alliance.requestTitle"), 40, TextAnchor.MiddleCenter);
            t.font = Ui.TitleFont; Ui.Fill(t.rectTransform);
            var area = Ui.Fill(Ui.Rect(page, "Area"));
            area.offsetMin = new Vector2(20, 36); area.offsetMax = new Vector2(-20, -116);
            var list = Ui.ScrollList(area, "Requests", 12, 12);
            Ui.Fill((RectTransform)list.parent.parent);
            foreach (var who in requests)
            {
                string id = who, name = Ctx.DisplayName(who);
                var row = Line(list, "Req_" + id, 104);
                Part(row, name, 28, Palette.Text, true, true);
                void Act(string action) { close(); _moreRequests = requests.Count > 1; Manage(action, id); }
                Ui.Size(Ui.SecondaryButton(row, T("ui.alliance.reject"), () => Act(AllianceActions.Reject), 72, 25), 72, 140).flexibleWidth = 0;
                Ui.Size(Ui.PrimaryButton(row, T("ui.alliance.accept"), () => Act(AllianceActions.Accept), 72, 25), 72, 160).flexibleWidth = 0;
            }
        }

        private void NoticePopup(string now) => InputPopup(T("ui.alliance.noticeTitle"), T("ui.alliance.noticeHint", Game.Flow.AllianceBook.NoticeMax), now, Game.Flow.AllianceBook.NoticeMax, T("ui.alliance.noticeSave"),
            (text, close) => Manage(AllianceActions.Notice, null, text, close));

        /// <summary>글 한 줄을 받는 창: 제목 · 입력 · [취소] [확인]. 안 되면 창은 그대로.</summary>
        private void InputPopup(string title, string hint, string text, int max, string ok, System.Action<string, System.Action> submit)
        {
            var (page, close) = PopupBox.Open(App, 940, 420);
            Ui.Column(page, 24, 40);
            var t = Ui.Label(page, title, 40, TextAnchor.MiddleCenter);
            t.font = Ui.TitleFont; Ui.Size(t, 66);
            var input = Ui.TextInput(page, hint, max, 96, 28);
            input.text = text ?? "";
            var row = Ui.Row(page, "Buttons", 92, 16);
            Ui.Size(Ui.SecondaryButton(row, T("ui.common.cancel"), close, 92, 28), 92, 0).flexibleWidth = 1;
            Ui.Size(Ui.PrimaryButton(row, ok, () => submit(input.text, close), 92, 30), 92, 0).flexibleWidth = 1;
        }

        // ---------------- 3. 연합 찾기 ----------------

        private void FindView(RectTransform list, List<Alliance> all)
        {
            Hero(list, null, T("ui.alliance.heroTitle"), T("ui.alliance.heroSub"), null, 0f);

            var find = Ui.Row(list, "Find", 88, 16);
            var fh = find.GetComponent<HorizontalLayoutGroup>();
            fh.childForceExpandWidth = false; fh.childAlignment = TextAnchor.MiddleLeft;
            var input = Ui.TextInput(find, T("ui.alliance.searchHint"), 12, 88, 28);
            Ui.Size(input, 88, 0, -1, 1);
            input.textComponent.rectTransform.offsetMin = ((Graphic)input.placeholder).rectTransform.offsetMin = new Vector2(76, 0);
            var glass = Icons.Centered(input.transform, "ico.search", 36, Palette.TextDim).rectTransform;
            glass.anchorMin = glass.anchorMax = glass.pivot = new Vector2(0f, 0.5f); glass.anchoredPosition = new Vector2(24, 0);
            input.text = _search;
            Ui.Size(Ui.PrimaryButton(find, T("ui.alliance.create"), () => InputPopup(T("ui.alliance.createTitle"), T("ui.alliance.namePlaceholder"), null, 12, T("ui.alliance.create"),
                (name, close) => Ctx.CreateAlliance(name, Loading.Wrap<AllianceResponse>(r => Done(r, close)))), 88, 28), 88, 210).flexibleWidth = 0;

            var opts = Ui.Row(list, "Options", 70, 14);
            var oh = opts.GetComponent<HorizontalLayoutGroup>();
            oh.childForceExpandWidth = false; oh.childAlignment = TextAnchor.MiddleLeft;
            Ui.Size(Ui.Button(opts, T("ui.alliance.roomOnly"), () => { _roomOnly = !_roomOnly; Replace(new AllianceScreen()); }, 70, _roomOnly ? Palette.ButtonActive : Palette.Button, 26), 70, 260).flexibleWidth = 0;
            Ui.Size(Ui.Rect(opts, "Gap"), 70, -1, -1, 1);
            Ui.PickButton(opts, Root, T("ui.alliance.sort." + _listSort), new[] { ("members", T("ui.alliance.sort.members")), ("new", T("ui.alliance.sort.new")), ("name", T("ui.alliance.sort.name")) },
                _listSort, id => { _listSort = id; Replace(new AllianceScreen()); }, 290);

            var rows = Ui.Rect(list, "Rows");
            Ui.Column(rows, 0, 0);
            void Fill()
            {
                Clear(rows);
                var shown = new List<Alliance>();
                string q = _search.Trim();
                foreach (var a in all)
                    if ((!_roomOnly || a.Members.Count < _max) && (q.Length == 0 || a.Name.IndexOf(q, System.StringComparison.OrdinalIgnoreCase) >= 0)) shown.Add(a);
                shown.Sort((a, b) =>
                {
                    int c = _listSort == "members" ? b.Members.Count.CompareTo(a.Members.Count) : _listSort == "new" ? b.CreatedAtUnixSeconds.CompareTo(a.CreatedAtUnixSeconds) : 0;
                    return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
                });
                if (shown.Count == 0) Ui.EmptyNote(rows, T("ui.alliance.none"));
                else LazyCards.Add(rows, shown.Count, 14f, _ => 144f, (i, host) => AllianceRow(host, shown[i]));
            }
            Fill();
            input.onValueChanged.AddListener(v => { _search = v; Fill(); });
        }

        /// <summary>연합 목록 한 줄: 문장 · 이름 · 가입 방식 · 인원 막대 · [가입] / [신청] / 신청함 / 가득 참.</summary>
        private void AllianceRow(RectTransform host, Alliance a)
        {
            var card = Ui.Fill(Ui.Rect(host, "A_" + a.Id));
            var bg = Ui.Background(card, Palette.Card); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            var crest = Crest(card, a.Name, 104);
            crest.anchorMin = crest.anchorMax = crest.pivot = new Vector2(0f, 0.5f);
            crest.sizeDelta = new Vector2(104, 104);
            crest.anchoredPosition = new Vector2(22, 0);
            var nm = Ui.Label(Ui.Place(Ui.Rect(card, "Name"), 148, 20, 600, 54), a.Name + "  <size=23>" + Ui.Colored(T(a.Open ? "ui.alliance.modeOpen" : "ui.alliance.modeAsk"), Palette.TextDim) + "</size>", 33);
            nm.fontStyle = FontStyle.Bold; nm.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(nm.rectTransform);
            Gauge(Ui.Place(Ui.Rect(card, "Track"), 150, 94, 380, 16), Palette.Track, _max > 0 ? (float)a.Members.Count / _max : 0f);
            var mc = Ui.Label(Ui.Place(Ui.Rect(card, "Count"), 548, 82, 160, 40), a.Members.Count + " / " + _max, 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Fill(mc.rectTransform);
            string id = a.Id;
            bool requested = a.Requests != null && a.Requests.Contains(Ctx.AccountId), full = a.Members.Count >= _max;
            var join = full || requested ? Ui.SecondaryButton(card, T(full ? "ui.alliance.fullShort" : "ui.alliance.requested"), () => { }, 80, 26)
                : Ui.PrimaryButton(card, T(a.Open ? "ui.alliance.join" : "ui.alliance.apply"), () => Ctx.JoinAlliance(id, Loading.Wrap<AllianceResponse>(Reopen)), 80, 28);
            var jr = (RectTransform)join.transform;
            jr.anchorMin = jr.anchorMax = jr.pivot = new Vector2(1f, 0.5f);
            jr.anchoredPosition = new Vector2(-22, 0);
            jr.sizeDelta = new Vector2(200, 80);
            if (full || requested) Ui.SetEnabled(join, false);
        }

        // ---------------- 보내기 · 결과 ----------------

        private void Manage(string action, string who, string text = null, System.Action close = null) =>
            Ctx.ManageAlliance(action, who, Loading.Wrap<AllianceResponse>(r => Done(r, close)), text);

        /// <summary>입력 창에서 보낸 것: 됐을 때만 창을 닫고 다시 그린다.</summary>
        private void Done(AllianceResponse r, System.Action close)
        {
            if (close != null && (r == null || !r.Ok)) { Toast.Error(Ctx, r == null ? T("ui.hire.failed") : T("ui.alliance.result." + r.Reason)); return; }
            close?.Invoke();
            Reopen(r);
        }

        private void Reopen(AllianceResponse r)
        {
            if (Root == null) return;
            // 결과는 토스트 (2026-11-20), 안 됐으면 오류 창 (2026-12-07)
            if (r == null || !r.Ok) { _moreRequests = false; Toast.Error(Ctx, r == null ? T("ui.hire.failed") : T("ui.alliance.result." + r.Reason)); }
            else
            {
                Toast.Show(T("ui.alliance.result." + r.Reason));
                // 바뀐 연합을 들고 있던 목록에 바로 적는다 (다시 받는 동안 옛 모습이 보이지 않게)
                if (_cache != null)
                {
                    if (r.Alliance != null)
                    {
                        int at = _cache.Alliances.FindIndex(a => a.Id == r.Alliance.Id);
                        if (at >= 0) _cache.Alliances[at] = r.Alliance; else _cache.Alliances.Add(r.Alliance);
                    }
                    _cache.MineId = _cache.Alliances.Find(a => a.Members.Contains(Ctx.AccountId))?.Id;
                    if (r.Alliance == null && r.Reason != AllianceReasons.Requested) _cache = null; // 탈퇴: 새로 받는다
                }
            }
            Replace(new AllianceScreen());
        }
    }

    /// <summary>
    /// 깃발에 보낼 장수 · 군단 고르기 부품 (2026-12-02 사용자: 군단이 20개가 되어도 되게 — 탭 대신 세로 카드).
    /// 꽂기 판 [장수] 격자 칸 · [군단] 카드, 깃발 공격 출진 화면의 군단 카드가 같이 쓴다.
    /// </summary>
    internal static class FlagArmyCards
    {
        /// <summary>그 장수를 지금 못 보내는 까닭 (null = 보낼 수 있음): 이 깃발에 · 파견 중 · 부상 · 포로 · 부대 없음.</summary>
        public static string Why(GameContext ctx, string gid, ICollection<string> busyIds, ICollection<string> hereIds)
        {
            if (hereIds != null && hereIds.Contains(gid)) return ctx.T("ui.terr.onThisShort");
            if (busyIds != null && busyIds.Contains(gid)) return ctx.T("ui.terr.busyShort");
            var g = ctx.State.FindGeneral(gid);
            if (g == null) return ctx.T("ui.terr.cantDeploy");
            if (!Game.Campaign.Roster.GeneralStatus.CanDeploy(g.Status))
                return ctx.T(g.Status == Game.Campaign.Roster.GeneralStatus.Captured ? "ui.terr.captured" : "ui.terr.injured");
            var corps = TerritoryFlags.CorpsOf(ctx.State, gid);
            if (corps == null) return ctx.T("ui.terr.noUnit");
            // 서버와 같은 검사 (2026-12-07 사용자 "조건이 안 되면 회색 처리"): 군단은 있어도 집에 남은 병력이 없으면 (칸이 비었거나 0명) 못 보낸다
            if (!TerritoryDefenses.CanSend(ctx.Defs, ctx.State, new[] { gid }))
            {
                long home = 0;
                foreach (var p in corps.Picks) { var u = ctx.State.FindUnit(p.UnitId); if (u != null) home += System.Math.Min(p.Troops, u.Troops); }
                return ctx.T(home <= 0 ? "ui.terr.noUnit" : "ui.terr.cantDeploy");
            }
            return null;
        }

        /// <summary>그 장수가 깃발에 데려갈 병력 (군단이면 그 군단 칸, 미편성이면 자기 부대 — R-178).</summary>
        public static long TroopsOf(GameContext ctx, string gid)
        {
            var c = TerritoryFlags.CorpsOf(ctx.State, gid);
            long n = 0;
            if (c != null) foreach (var p in c.Picks) n += p.Troops;
            return n;
        }

        /// <summary>고른 장수가 그 군단의 보낼 수 있는 장수 전부와 같은가 (군단 카드 고름 표시).</summary>
        public static bool IsWhole(GameContext ctx, string key, System.Func<string, string> why, List<string> pick)
        {
            var valid = new HashSet<string>();
            foreach (var c in ctx.State.CompositionsFor(key)) if (why(c.GeneralId) == null) valid.Add(c.GeneralId);
            return valid.Count > 0 && valid.SetEquals(pick);
        }

        /// <summary>미니 카드에 고름 표시: 고르면 초록빛 바탕 + 오른쪽 위 ✓ 동그라미 (고를 수 있는 카드만). 돌려주는 것 = 표시 다시 그리기.</summary>
        public static System.Action PickMark(Button card, System.Func<bool> isOn, bool canPick)
        {
            var bg = card.targetGraphic as Image;
            Color off = bg != null ? bg.color : Palette.Card;
            var ring = canPick ? PickRing((RectTransform)card.transform) : null; // 고름 = 초록 테두리 + ✓ (2027-01-02 사용자 시안)
            Image dot = null; Text mark = null;
            if (canPick)
            {
                var d = Ui.Rect(card.transform, "Check");
                d.anchorMin = d.anchorMax = d.pivot = new Vector2(1f, 1f);
                d.sizeDelta = new Vector2(38f, 38f); d.anchoredPosition = new Vector2(-6f, -6f);
                dot = Ui.Background(d, Palette.TextDim);
                dot.sprite = UiShapes.Circle; dot.raycastTarget = false;
                mark = Ui.Label(d, "", 26, TextAnchor.MiddleCenter, Color.white);
                mark.fontStyle = FontStyle.Bold; mark.raycastTarget = false;
                Ui.Fill(mark.rectTransform);
            }
            void Paint()
            {
                bool on = canPick && isOn();
                if (bg != null) bg.color = on ? PickBack : off;
                if (ring != null) ring.enabled = on;
                if (dot != null) { dot.color = on ? Palette.Good : new Color(Palette.TextDim.r, Palette.TextDim.g, Palette.TextDim.b, 0.35f); mark.text = on ? "✓" : ""; }
            }
            Paint();
            return Paint;
        }

        /// <summary>고른 카드 바탕 (옅은 초록).</summary>
        private static Color PickBack => Color.Lerp(Palette.Card, Palette.Good, 0.14f);

        private static Image PickRing(RectTransform card, int radius = 0) => Ui.SetRing(card, radius > 0 ? radius : Mathf.RoundToInt(UiStyle.CornerRadius), 4, Palette.Good);

        /// <summary>
        /// 군단 카드 세로 목록: [n군단 · 전용 지형 · 보낼 수 있음 n/m] / 장수 얼굴 줄 (못 가는 장수 흐리게 + 까닭). 빈 군단은 빼고.
        /// isSelected = 고른 카드 (초록 바탕), onPick(key, recolor) = 카드를 누름 (recolor = 모든 카드 고름 표시 다시).
        /// </summary>
        public static void Draw(GameContext ctx, RectTransform parent, IList<string> keys, System.Func<string, string> why, System.Func<string, bool> isSelected, System.Action<string, System.Action> onPick)
        {
            var cards = new List<(string key, Image bg, Image ring)>();
            void Recolor() { foreach (var (k, b, r) in cards) { bool on = isSelected(k); b.color = on ? PickBack : Palette.Card; r.enabled = on; } }
            foreach (var key0 in keys)
            {
                string key = key0;
                var comps = ctx.State.CompositionsFor(key);
                if (comps.Count == 0) continue;
                int ok = 0;
                foreach (var c in comps) if (why(c.GeneralId) == null) ok++;
                var card = Ui.Rect(parent, "Army_" + (key ?? "1"));
                Ui.Size(card, 196);
                var bg = Ui.Background(card, Palette.Card);
                bg.sprite = UiShapes.Rounded(14); bg.type = Image.Type.Sliced;
                var v = Ui.Column(card, 6, 14);
                cards.Add((key, bg, PickRing(card, 14)));
                v.childAlignment = TextAnchor.UpperLeft;
                var head = Ui.Row(card, "Head", 40, 10);
                head.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                head.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                string terrain = ctx.State.TerrainOf(key);
                var name = Ui.Label(head, ctx.T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(key)) + (terrain != null ? "  " + Ui.Colored(ctx.T("ui.army.only", ctx.T("situation." + terrain)), Palette.TextDim) : ""), 26, TextAnchor.MiddleLeft);
                name.fontStyle = FontStyle.Bold; name.raycastTarget = false;
                name.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(name, 40, -1, -1, 1);
                var cnt = Ui.Label(head, ctx.T("ui.terr.armyCanSend", ok, comps.Count), 22, TextAnchor.MiddleRight, ok > 0 ? Palette.Good : Palette.Bad);
                cnt.raycastTarget = false; cnt.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(cnt, 40, 240).flexibleWidth = 0;
                var faces = Ui.Row(card, "Faces", 118, 10);
                faces.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                faces.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                foreach (var c in comps)
                {
                    string w = why(c.GeneralId);
                    var f = Ui.Rect(faces, "F_" + c.GeneralId);
                    Ui.Size(f, 118, 92).flexibleWidth = 0;
                    var fi = Ui.Fill(Ui.Rect(f, "In"));
                    if (w != null) fi.gameObject.AddComponent<CanvasGroup>().alpha = 0.4f;
                    var pr = Ui.Rect(fi, "P");
                    pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 1f);
                    pr.sizeDelta = new Vector2(80, 80); pr.anchoredPosition = Vector2.zero;
                    new Portrait(pr, 80, true).Show(c.GeneralId, ctx.GeneralName(c.GeneralId), Palette.Ally);
                    var lab = Ui.Label(f, w ?? ctx.GeneralName(c.GeneralId), 18, TextAnchor.MiddleCenter, w != null ? Palette.Bad : Palette.TextDim);
                    lab.raycastTarget = false; lab.horizontalOverflow = HorizontalWrapMode.Overflow;
                    if (w != null) lab.fontStyle = FontStyle.Bold;
                    lab.rectTransform.anchorMin = new Vector2(0f, 0f); lab.rectTransform.anchorMax = new Vector2(1f, 0f); lab.rectTransform.pivot = new Vector2(0.5f, 0f);
                    lab.rectTransform.sizeDelta = new Vector2(0f, 30f); lab.rectTransform.anchoredPosition = Vector2.zero;
                }
                var b = card.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onPick(key, Recolor); });
            }
            if (cards.Count == 0) Ui.Label(parent, ctx.T("ui.terr.armyNoneYet"), 24, TextAnchor.MiddleCenter, Palette.TextDim);
            Recolor();
        }
    }

    /// <summary>
    /// 영토 출진 (R-46): 지역의 수비군을 보여주고 [직접 지휘] / [위임]. 스토리 출진과 같은 준비·확정·전투·결과 (결과는 서버가 재현해 맞으면 차지).
    /// </summary>
    /// <summary>
    /// 공성전 준비 카운트다운 (R-113, territory-v2.md 2.3): "전투 준비 중 — n초 뒤 시작", [공격 취소] (CancelSiege).
    /// 0이 되면 출진 화면으로. 그동안 수비자에게는 공성전 알림 우편이 간다.
    /// </summary>
    public sealed class SiegePrepScreen : GameScreen
    {
        private readonly string _flagKey, _location;
        private readonly TerritoryDefense _defense;
        private readonly long _startsAt;
        private Text _count;
        private bool _done;

        public SiegePrepScreen(string flagKey, string location, TerritoryDefense defense, long startsAtUnixSeconds)
        {
            _flagKey = flagKey; _location = location; _defense = defense; _startsAt = startsAtUnixSeconds;
        }

        public override void Build()
        {
            var (_, body, _, right) = Ui.TitledPage(Root, T("ui.siege.title"), null, infoGap: false);
            Ui.SmallInfo(right, a => Ui.TextTip(Root, a, T("ui.siege.prepNote")), 46);
            Ui.Column(body, 24, 40);
            Ui.Label(body, T("ui.siege.prep"), 34, TextAnchor.MiddleCenter);
            _count = Ui.Label(body, "", 120, TextAnchor.MiddleCenter, Palette.Seal);
            Ui.Size(_count, 200);
            Ui.Button(body, T("ui.siege.cancel"), Cancel, 96, fontSize: 30);
            Tick(0f);
        }

        public override bool OnBack() { Cancel(); return true; }

        private void Cancel()
        {
            if (_done) return;
            _done = true;
            Ctx.CancelSiege(_flagKey, Loading.Wrap<bool?>(ok =>
            {
                // 취소가 안 됐으면 그렇게 알린다 (검토 7-30): 서버에 못 닿음 = 확인 창, 거절 (준비가 이미 끝남 등) = 안내. 예전에는 늘 "취소했습니다"
                if (ok != null) TerritoryTabView.Notice = T(ok.Value ? "ui.siege.cancelled" : "ui.siege.cancelFailed");
                App.ShowMain("territory");
                if (ok == null) Game.Unity.UI.Toast.Error(Ctx, T("ui.hire.failed"));
            }));
        }

        public override void Tick(float deltaTime)
        {
            if (_done || _count == null) return;
            long left = _startsAt - Ctx.Clock.UtcNow.ToUnixTimeSeconds();
            if (left <= 0)
            {
                _done = true;
                App.Show(new TerritorySortieScreen(_flagKey, _location, _defense));
                return;
            }
            _count.text = left.ToString();
        }
    }

    /// <summary>
    /// 공격 준비 (R-186, 2027-01-02 사용자 시안): 제목 "n의 깃발" · 맵 · 반경 / 상자 셋 (생산 /시간 · 창고 ⓘ · 승리 조건 ⓘ) / 장수 상자 / 용병 상자 / 출진 편성 상자 (빠른 편성 [n군단] [자동] · 3×3 판) / [관찰] [위임] [공격 개시 (n부대 · 병력)].
    /// 출진 편성 = 군대 › 군단 판 그대로 (라디오 · 등급 · 정렬 · 장수 줄 · 3×3 판 ▲ 진군 방향) — 고른 군단 편성의 사본만 고친다 (저장 · 되돌리기 · 전용 지형 없음).
    /// 군단 알약을 누르면 그 군단 편성을 다시 불러옴 (군단 편성은 안 바뀜). 파견 중 · 부상 · 포로 · 병력 없음은 흐리게 + 띠, 출진 때 빠진다. 판은 전투 시작 · 군단 다시 누름까지 남는다.
    /// </summary>
    public sealed class TerritorySortieScreen : GameScreen
    {
        private readonly string _regionId;
        private readonly string _location;
        private readonly TerritoryDefense _defense;

        /// <param name="defense">주인의 수비 편성 (없으면 AI 수비군).</param>
        public TerritorySortieScreen(string regionId, string location, TerritoryDefense defense = null) { _regionId = regionId; _location = location; _defense = defense; }

        private string StepId => TerritoryBattles.StepIdOf(_regionId);
        /// <summary>공격할 깃발 (모르면 null). 떠돌이 부대는 주인 없는 깃발 모양으로 (R-218).</summary>
        private TerritoryOwner Target =>
            Bands.IsKey(_regionId) ? Bands.AsFlag(Bands.Find(Ctx.Defs, Ctx.Territory, _regionId))
            : TerritoryTabView.Owners != null && TerritoryTabView.Owners.TryGetValue(_regionId, out var o) ? o : null;

        // ---- 출진판 (앱이 켜져 있는 동안, 전투를 시작하거나 군단을 다시 누를 때까지) ----
        private static string _boardFor, _boardArmy;
        /// <summary>출진 편성 사본 (군단 판 편집기, 저장하지 않음) · 만든 때의 세이브 (서버 세이브로 바뀌면 사본을 옮겨 다시 만듦).</summary>
        private static Game.Campaign.Roster.FormationEditor _ed;
        private static Game.Campaign.CampaignState _edState;
        private static List<Game.Campaign.Roster.CorpsComposition> _board => _ed?.Draft;
        /// <summary>계정이 바뀜: 앞 계정의 출진판 사본을 잊는다 (2026-12-06 검토 7-24).</summary>
        internal static void ForgetAccount() { _boardFor = null; _boardArmy = null; _ed = null; _edState = null; }

        public override void Build()
        {
            var step = Ctx.Flow.LoadStep(StepId);
            var (header, body, footer) = Ui.PageLayout(Root, 130);
            TerritoryOwner fo = Target;
            var titleRight = Ui.TitleBar(header, fo?.OwnerAccountId != null ? T("ui.sortie.siegeOf", Ctx.DisplayName(fo.OwnerAccountId)) : T(step.NameKey), () => App.ShowMain("territory"));
            if (fo != null)
            {
                var place = Ui.Label(titleRight, FlagViews.Place(Ctx, fo), 24, TextAnchor.MiddleRight, Palette.TextDim); // 평원 · 반경 3km
                place.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(place, 60, place.preferredWidth + 6f).flexibleWidth = 0;
            }
            bool flagBattle = CrowdSorties.IsFlagStep(StepId); // 깃발 · 떠돌이 부대
            if (_ed == null || _boardFor != _regionId) { _boardFor = _regionId; LoadArmy(Ctx.State.ArmyFor(step.BattleType)); }
            else if (_edState != Ctx.State) Rebind();
            FormationTabView.SeatAll(_ed); // 용병이 설 칸을 판과 같게 (R-211)

            var plan = Ctx.Flow.Prepare(Ctx.State, Request(false));
            // 1) 상자 셋: 생산 /시간 · 창고 ⓘ · 승리 조건 ⓘ (깃발 판과 같은 상자). 깃발이 아니면 승패 조건 줄
            if (flagBattle && fo != null) FlagViews.PrizeBoxes(Ctx, Root, body, fo);
            else FlagViews.RulesRow(Ctx, Root, body, true);

            // 2) 장수 상자 (라디오 · 등급 · 정렬 · 장수 줄) — 깃발 꽂기 판과 같은 묶음 (2027-01-02 사용자 시안)
            var hires = Ctx.HiresFor(StepId);
            int max = Game.Campaign.Roster.Army.Rank(Ctx.Defs, Ctx.State).Corps;
            bool seated = _hireError == null && hires.SeatOn(_board, max) != null;
            var units = Ui.GroupBox(body, "UnitGroup", 12, 12);

            // 3) 용병 상자: 고용 전 = [용병 고용 ›], 고용 뒤 = 그 용병 + [해고]
            if (!hires.IsEmpty || Ctx.HiringAvailable) MercBox(body, hires, seated);

            // 4) 출진 편성 상자: n / max ⓘ · 빠른 편성 [n군단 …] [자동] · 3×3 판
            int ready = seated ? 1 : 0;
            foreach (var c in _board) if (Why(c) == null) ready++;
            var box = Ui.GroupBox(body, "SortieGroup", 12, 12);
            Ui.InfoTitle(box, Root, T("ui.sortie.boardCount", System.Math.Min(ready, max), max), T("ui.army.help"), 30, 52);
            QuickRow(box, hires, max);
            FormationTabView.SortieBoard(App, Root, units, box, _ed, Redraw, _hireError == null ? hires : null);

            // 5) 아래: 관찰 · 위임 (그림 + 글, 작게) · [공격 개시 (n부대 · 병력)]. 관찰 = 위임처럼 맡기고 전장 전체 보기로 시작 (2026-12-03 사용자)
            var observe = FootButton(footer, "ico.search", T("ui.sortie.observe"), () => Sortie(step, true, true));
            var delegated = FootButton(footer, "ico.group", T("ui.sortie.delegate"), () => Sortie(step, true));
            string attack = plan.Setup == null ? T("ui.sortie.attack") : T("ui.sortie.attackSum", plan.Compositions?.Count ?? 0, Ui.Compact(SortiePrep.PlayerTroops(plan), 1000));
            var direct = Ui.SortieButton(footer, attack, () => Sortie(step, false), 100, 31);
            Ui.Size(direct, flexibleWidth: 1);
            // 못 누르면 흐리게 (까닭은 누를 때 토스트, 2026-12-06: 큰 빨간 오류 판은 뺌)
            bool ok = plan.Ok && Ctx.OnlineEnabled;
            Ui.SetPrimaryEnabled(direct, ok);
            Ui.SetEnabled(delegated, ok);
            Ui.SetEnabled(observe, ok);
            if (!Ctx.OnlineEnabled) Ui.Label(body, Ui.Colored(T("ui.sortie.needOnline"), Palette.Bad), Ui.FontSmall, TextAnchor.MiddleCenter);
            else if (!plan.Ok) Ui.Label(body, Ui.Colored(plan.Errors.Count > 0 ? WhyText.Of(Ctx, plan.Errors[0]) : T("ui.sortie.cannotStart"), Palette.Bad), Ui.FontSmall, TextAnchor.MiddleCenter);
        }

        private const string Auto = "auto";
        /// <summary>마지막으로 누른 빠른 편성 (군단 키 · Auto)과 그때의 판. 판을 손으로 고치면 초록이 꺼진다.</summary>
        private static string _quick, _quickBoard;

        /// <summary>판에 선 장수와 칸 (빠른 편성 그대로인지 견줌).</summary>
        private static string BoardKey()
        {
            var at = new List<string>();
            foreach (var c in _board) at.Add(c.BoardRow + "," + c.BoardCol + ":" + c.GeneralId);
            at.Sort(System.StringComparer.Ordinal);
            return string.Join("|", at);
        }

        /// <summary>빠른 편성 (2027-01-02 사용자): 누르면 아래 판이 그 군단 편성 · 자동 편성으로 채워진다. 군단이 늘면 가로 스크롤.</summary>
        private void QuickRow(RectTransform box, HireDraft hires, int max)
        {
            if (_quickBoard == null) _quickBoard = BoardKey();
            bool same = _quickBoard == BoardKey();
            var row = Ui.Row(box, "Quick", 84, 14);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;
            var name = Ui.Label(row, T("ui.sortie.quick"), 26, TextAnchor.MiddleLeft);
            name.fontStyle = FontStyle.Bold; name.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(name, 84, name.preferredWidth + 6f).flexibleWidth = 0;
            var pills = Ui.HScrollRow(row, "Armies", 84, 10, 4);
            Ui.Size((RectTransform)pills.parent.parent, 84, 0, -1, 1);
            void Fill(string id, System.Action fill)
            {
                bool had = hires.SeatOn(_board, max) != null;
                fill();
                FormationTabView.SeatAll(_ed);
                _quick = id; _quickBoard = null;
                if (had && hires.SeatOn(_board, max) == null) { hires.Lift(); Toast.Show(T("ui.merc.offBoard"), bad: true); } // 새 편성이 판을 다 채움
                Redraw();
            }
            foreach (var k in Ctx.State.ArmyKeys())
            {
                if (Ctx.State.CompositionsFor(k).Count == 0) continue;
                string key = k;
                FormationTabView.ArmyPill(pills, T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(k)), same && _quick == (k ?? ""), () => Fill(key ?? "", () => LoadArmy(key)));
            }
            FormationTabView.ArmyPill(pills, T("ui.sortie.quickAuto"), same && _quick == Auto, () => Fill(Auto, () => FormationTabView.AutoSortie(_ed)));
            ScrollMemory.Keep(pills, "sortie.armies");
            Ui.MoreHint((RectTransform)pills.parent.parent, 84, Ui.GroupBack);
        }

        /// <summary>
        /// 용병 상자 (R-211, 2027-01-02 사용자): 고용 전 = 용병 ⓘ · [용병 고용 ›]. 고용 뒤 = 초상 · 이름 · 부대 · 판에 섰는지 · 값 · [해고] (해고하고 다시 고용).
        /// 저절로 판에 서지 않는다 — 판의 + 를 누르면 고르기 판 맨 위에. 데려갈 수 없으면 까닭.
        /// </summary>
        private void MercBox(RectTransform body, HireDraft hires, bool seated)
        {
            var box = Ui.GroupBox(body, "Mercenary", 12, 6);
            if (hires.IsEmpty)
            {
                var head = Ui.InfoTitle(box, Root, T("ui.merc.tag"), T("ui.merc.sheetTip"), 30, 64);
                var icon = Ui.Rect(head, "Icon");
                Ui.Size(icon, 44, 44).flexibleWidth = 0;
                Icons.Centered(icon, "ico.recruit", 44f, Palette.Text);
                icon.SetAsFirstSibling();
                Ui.Size(Ui.SecondaryButton(head, T("ui.sortie.mercenary"), OpenMercenaries, 60, 26), 60, 220).flexibleWidth = 0;
                return;
            }
            var l = hires.Pick.Listing;
            var row = Ui.Row(box, "Row", 84, 14);
            var h = row.GetComponent<HorizontalLayoutGroup>();
            h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;
            new Portrait(row, 76).Show(HireText.Face(l), HireText.Name(Ctx, l), Palette.Ally);
            var col = Ui.Rect(row, "Info");
            Ui.Size(col, 84, -1, -1, 1);
            Ui.Column(col, 0, 0).childAlignment = TextAnchor.MiddleLeft;
            var n = Ui.Label(col, Ui.Colored(T("ui.merc.tag"), FormationTabView.MercGold) + "  " + HireText.Name(Ctx, l) + "  Lv." + l.Level, 27, TextAnchor.MiddleLeft);
            n.fontStyle = FontStyle.Bold;
            Ui.Size(n, 42);
            Ui.Size(Ui.Label(col, FormationTabView.TroopName(Ctx, l.TroopType) + " " + l.Troops.ToString("N0") + " · " + (seated ? Ui.Colored(T("ui.army.placed"), Palette.Good) : Ui.Colored(T("ui.merc.notPlaced"), Palette.Bad)), 23, TextAnchor.MiddleLeft, Palette.TextDim), 36);
            var price = Icons.Value(Ctx, row, l.PayWith, l.Price.ToString("N0"), 40, 27, Ctx.Resource(l.PayWith) < l.Price ? Palette.Bad : Palette.Text);
            Ui.Size(price, 84, -1).flexibleWidth = 0;
            Ui.Size(Ui.DangerOutlineButton(row, T("ui.merc.drop"), () => { Ctx.ClearNextHires(); Redraw(); }, 64, 25), 64, 130).flexibleWidth = 0;
            if (_hireError != null) Ui.Label(box, Ui.Colored(T("ui.merc.cantCome", WhyText.Of(Ctx, _hireError)), Palette.Bad), 23);
        }

        private void Redraw() => App.Show(new TerritorySortieScreen(_regionId, _location, _defense));

        /// <summary>용병 고르기 판을 이 화면 위에 (2027-01-02 사용자: 용병 탭으로 넘어가지 않게).</summary>
        private void OpenMercenaries() => HiringTabView.OpenSheet(App, Root, Redraw);

        /// <summary>아래 작은 단추 (그림 위 · 글 아래).</summary>
        private static Button FootButton(RectTransform footer, string icon, string text, System.Action act)
        {
            var b = Ui.Button(footer, text, act, 100, fontSize: 22);
            Ui.Size(b, 100, 130).flexibleWidth = 0;
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.LowerCenter;
            t.rectTransform.offsetMin = new Vector2(0f, 12f);
            Icons.Centered(b.transform, icon, 40, t.color).rectTransform.anchoredPosition = new Vector2(0f, 16f);
            return b;
        }

        /// <summary>그 군단 편성을 출진 편성 사본으로 (군단 판 편집기, 저장하지 않음 — R-186). 칸 없는 부대는 군단 판이 기본 자리부터 채운다.</summary>
        private void LoadArmy(string key)
        {
            _boardArmy = _quick = key ?? "";
            _quickBoard = null;
            _ed = new Game.Campaign.Roster.FormationEditor(Ctx.Defs, Ctx.State, key);
            _edState = Ctx.State;
            if (_ed.Draft.Count > 0 && !_ed.Draft.Exists(x => x.Commander)) _ed.Draft[0].Commander = true;
        }

        /// <summary>세이브가 서버 것으로 바뀌었으면 (Adopt) 고친 사본을 새 세이브의 편집기로 옮긴다.</summary>
        private void Rebind()
        {
            var keep = _ed.Draft.ConvertAll(Copy);
            _ed = new Game.Campaign.Roster.FormationEditor(Ctx.Defs, Ctx.State, _boardArmy == "" ? null : _boardArmy);
            _ed.Draft.Clear();
            _ed.Draft.AddRange(keep);
            _edState = Ctx.State;
        }

        private static Game.Campaign.Roster.CorpsComposition Copy(Game.Campaign.Roster.CorpsComposition c)
        {
            var n = new Game.Campaign.Roster.CorpsComposition { GeneralId = c.GeneralId, Formation = c.Formation, Role = c.Role, BoardRow = c.BoardRow, BoardCol = c.BoardCol, Commander = c.Commander };
            foreach (var p in c.Picks) n.Picks.Add(new Game.Campaign.Roster.TroopPick { UnitId = p.UnitId, Troops = p.Troops, Hired = p.Hired });
            return n;
        }

        /// <summary>출진 못 하는 까닭 (null = 나감): 파견 중 · 부상 · 포로 · 병력 없음.</summary>
        private string Why(Game.Campaign.Roster.CorpsComposition c)
        {
            var on = TerritoryTabView.OnFlags(Ctx);
            if (on.Contains(c.GeneralId)) return T("ui.terr.busyShort");
            var g = Ctx.State.FindGeneral(c.GeneralId);
            if (g == null) return T("ui.terr.cantDeploy");
            if (!Game.Campaign.Roster.GeneralStatus.CanDeploy(g.Status)) return T(g.Status == Game.Campaign.Roster.GeneralStatus.Captured ? "ui.terr.captured" : "ui.terr.injured");
            long troops = 0;
            foreach (var p in c.Picks) troops += p.Troops;
            if (troops <= 0) return T("ui.sortie.noTroops");
            return null;
        }

        private HiredForces _hired;
        /// <summary>용병을 데려갈 수 없는 까닭 (용병 줄에 보인다).</summary>
        private string _hireError;
        private List<Game.Campaign.Roster.CorpsComposition> _comps;

        /// <summary>
        /// 보낼 편성: 출진판에서 못 나가는 부대(파견 중 R-175 · 부상 · 포로 · 병력 없음)를 뺀 것, 앞줄부터 (계급 군단 수까지 — ForSortie).
        /// 예전엔 부상 장수 · 병력 0 장수가 있으면 오류로 [위임] · [공격 개시]가 막혔음 (2026-12-06 사용자 "그 장수 빼고 하면 되지").
        /// </summary>
        private List<Game.Campaign.Roster.CorpsComposition> BoardComps()
        {
            var list = new List<Game.Campaign.Roster.CorpsComposition>();
            var sorted = new List<Game.Campaign.Roster.CorpsComposition>(_board ?? new List<Game.Campaign.Roster.CorpsComposition>());
            sorted.Sort((a, b) => ((a.BoardRow ?? 0) * 3 + (a.BoardCol ?? 1)).CompareTo((b.BoardRow ?? 0) * 3 + (b.BoardCol ?? 1)));
            foreach (var c in sorted) if (Why(c) == null) list.Add(Copy(c));
            // 총대장 하나 (빠진 부대가 총대장이었으면 첫 부대) — 총대장을 앞에 (계급 군단 수로 잘려도 남게)
            int cmd = list.FindIndex(x => x.Commander);
            if (cmd < 0 && list.Count > 0) { list[0].Commander = true; cmd = 0; }
            for (int i = 0; i < list.Count; i++) list[i].Commander = i == cmd;
            if (cmd > 0) { var x = list[cmd]; list.RemoveAt(cmd); list.Insert(0, x); }
            return list;
        }

        private SortieRequest Request(bool delegate_)
        {
            // 용병 탭에서 담은 고용도 이 공성전에 (09) · 출진판 사본 (R-186)
            var step = Ctx.Flow.LoadStep(StepId);
            var (comps, hired) = Ctx.HiresFor(StepId).Build(Ctx.State, step.BattleType, Ctx.AccountId, out _hireError, BoardComps(), _board);
            _hired = hired; _comps = comps;
            return new SortieRequest { StepId = StepId, Seed = Ctx.NewSeed(), Delegate = delegate_, Location = _location, Defense = _defense, Hired = _hired, Compositions = _comps };
        }

        /// <param name="observe">관찰자 시점: 위임 + 전체 보기로 시작.</param>
        private void Sortie(StepDef step, bool delegate_, bool observe = false)
        {
            _observe = observe;
            var plan = Ctx.Flow.TickAndPrepare(Ctx.State, Request(delegate_)); // 출진 시각 하나로 시간 경과 + 출진 준비 (서버도 그 시각 하나로 맞춘다, R-61 · R-42)
            if (!Ctx.Flow.Confirm(Ctx.State, plan))
            {
                // 예전엔 아무 말 없이 같은 화면을 다시 그려 "눌러도 안 된다"로 보였음 → 까닭을 토스트로
                string why = plan.Errors.Count > 0 ? WhyText.Of(Ctx, plan.Errors[0]) : T("ui.sortie.notEnough");
                Toast.Show(why, true);
                Redraw();
                return;
            }
            // 출진 확정 (곡식 · 고용비 차감)을 바로 기기 세이브에: 전에는 전투가 끝나야 저장해서, 전투 중 앱이 꺼지면 디스크 세이브는 차감 전이고
            // 이어하기의 결과 반영이 남은 곡식을 지갑에 더해 곡식 · 고용비가 공짜였다 (온라인 꺼짐 · 대기 동안, 2026-12-06 검토 5-3)
            if (_hired != null) Ctx.ClearHires(); // 담은 용병은 이 출진에 썼다 (다음 공격에 다시 들어가지 않게, 2026-12-06 검토 7-23)
            Ctx.Save();
            _ed = null; // 출진 편성은 전투를 시작하면 끝 (다음 공격은 군단 편성부터)
            FlagBattle(plan); // 공성전 = 병사 단위 전투 (R-163)
        }

        /// <summary>
        /// 깃발전 (R-163 · R-166): 전장 = 깃발의 맵, 수비 = 주인의 수비판. 끝나면 결과 반영 (병력 손실 · 경험) + 명령 기록을 올려 서버가 확인.
        /// </summary>
        private bool _observe;

        private void FlagBattle(SortiePlan plan)
        {
            var screen = CrowdSortie.Start(App, plan, CrowdSorties.MapOf(Ctx.Territory?.Flags, Target));
            screen.StartOverview = _observe;
            App.Show(screen);
        }
    }

    /// <summary>
    /// 영토 지도 바탕 그림 (Natural Earth 타일, Game.Territory.GeoTiles): 보이는 범위를 텍스처로 그린다 — 바다 · 육지(짝홀 채우기) · 도시 지역 · 호수 · 강 · 도로 · 시도 경계 선 (세부 층은 한국 근처만).
    /// 가운데 · 축척 · 색이 같으면 다시 그리지 않는다. 지도 좌표는 영토 탭과 같은 평면 근사(위도 · 경도마다 미터).
    /// 색 = data/Ui/mapStyles.json (설정의 [지도 색], 2026-11-29 사용자). 세계를 볼 때는 경도 ±180을 넘는 칸을 이어 붙인다 (360도 옮겨 그림).
    /// </summary>
    internal static class GeoBackdrop
    {
        public const string StylesFile = "Ui/mapStyles.json";
        private static string _key;
        private static readonly Dictionary<long, GeoTile> Tiles = new Dictionary<long, GeoTile>();

        /// <summary>지도 색 한 벌 (mapStyles.json).</summary>
        internal sealed class Style
        {
            public string Id, NameKey;
            public Color32 Sea, Land, Lake, River, Urban, Admin1, Road, Road2;
        }

        private static List<Style> _styles;

        /// <summary>지도 색 목록 (파일 순서, 첫째가 기본). 파일이 없으면 한지 한 벌.</summary>
        internal static List<Style> Styles(GameContext ctx)
        {
            if (_styles != null) return _styles;
            var list = new List<Style>();
            try
            {
                if (ctx.Data.Exists(StylesFile))
                {
                    var o = Game.Data.Json.JsonUtil.ParseObject(ctx.Data.ReadText(StylesFile));
                    if (o["styles"] is Newtonsoft.Json.Linq.JArray arr)
                        foreach (var t in arr)
                        {
                            if (!(t is Newtonsoft.Json.Linq.JObject s)) continue;
                            Color32 C(string k, Color32 fb) => ColorUtility.TryParseHtmlString((string)s[k] ?? "", out var c) ? (Color32)c : fb;
                            list.Add(new Style
                            {
                                Id = (string)s["id"], NameKey = (string)s["nameKey"],
                                Sea = C("sea", new Color32(178, 199, 203, 255)), Land = C("land", new Color32(222, 210, 176, 255)),
                                Lake = C("lake", new Color32(150, 180, 190, 255)), River = C("river", new Color32(120, 156, 170, 255)),
                                Urban = C("urban", new Color32(207, 190, 154, 255)), Admin1 = C("admin1", new Color32(158, 120, 98, 255)),
                                Road = C("road", new Color32(181, 102, 74, 255)), Road2 = C("road2", new Color32(176, 150, 118, 255)),
                            });
                        }
                }
            }
            catch (System.Exception e) { Debug.LogWarning("지도 색: " + e.Message); }
            if (list.Count == 0)
                list.Add(new Style
                {
                    Id = "hanji", NameKey = "ui.map.style.hanji",
                    Sea = new Color32(178, 199, 203, 255), Land = new Color32(222, 210, 176, 255), Lake = new Color32(150, 180, 190, 255), River = new Color32(120, 156, 170, 255),
                    Urban = new Color32(207, 190, 154, 255), Admin1 = new Color32(158, 120, 98, 255), Road = new Color32(181, 102, 74, 255), Road2 = new Color32(176, 150, 118, 255),
                });
            return _styles = list;
        }

        /// <summary>지금 고른 지도 색 (설정, 없거나 모르면 첫째).</summary>
        internal static Style Current(GameContext ctx)
        {
            var list = Styles(ctx);
            string id = ctx.MapStyle;
            foreach (var s in list) if (s.Id == id) return s;
            return list[0];
        }

        /// <summary>마지막으로 그린 범위의 도시 이름: 그림 안 위치(0~1, 왼쪽 아래 기준) · 등급 · 이름.</summary>
        public static readonly List<(float x, float y, int rank, string name)> Places = new List<(float, float, int, string)>();
        private static Texture2D _tex;

        private static GeoTile TileAt(GameContext ctx, int a, int b)
        {
            long k = a * 100L + b;
            if (!Tiles.TryGetValue(k, out var t)) Tiles[k] = t = GeoTiles.Load(ctx.Data, a, b);
            return t;
        }

        /// <param name="texWidth">그림 가로 칸 수 (보이는 범위가 넓을수록 크게).</param>
        public static Texture2D Get(GameContext ctx, GeoPoint center, long viewMeters, float aspect, long mPerDegLat, long mPerDegLon, int texWidth)
        {
            var style = Current(ctx);
            string key = center.LatE6 + "," + center.LonE6 + "," + viewMeters + "," + texWidth + "," + style.Id;
            if (_key == key && _tex != null) return _tex;
            try
            {
                int w = texWidth, h = Mathf.Max(8, Mathf.RoundToInt(texWidth * aspect));
                double halfLonDeg = viewMeters / 2.0 / mPerDegLon, halfLatDeg = viewMeters * aspect / 2.0 / mPerDegLat;
                double cLon = center.LonE6 / 1e6, cLat = center.LatE6 / 1e6;
                double minLon = cLon - halfLonDeg, maxLon = cLon + halfLonDeg, minLat = System.Math.Max(-90.0, cLat - halfLatDeg), maxLat = System.Math.Min(90.0, cLat + halfLatDeg);
                double fullMinLat = cLat - halfLatDeg, fullMaxLat = cLat + halfLatDeg;
                var px = new Color32[w * h];
                for (int k = 0; k < px.Length; k++) px[k] = style.Sea;
                // 1e-4도 → 그림 칸 (x 오른쪽, y 위)
                double sx = w / (maxLon - minLon) / GeoTiles.Scale, sy = h / (fullMaxLat - fullMinLat) / GeoTiles.Scale;
                double ox = minLon * GeoTiles.Scale, oy = fullMinLat * GeoTiles.Scale;
                // 층마다 (고리, 경도 옮김) 모으기: 경도 칸 번호가 0 ~ 35를 넘으면 360도 옮긴 같은 칸
                var land = new List<(int[], double)>(); var lakes = new List<(int[], double)>(); var rivers = new List<(int[], double)>();
                var urban = new List<(int[], double)>(); var admin1 = new List<(int[], double)>(); var roads = new List<(int[], double)>(); var roads2 = new List<(int[], double)>();
                Places.Clear();
                int a0 = Mathf.Max(0, (int)System.Math.Floor((minLat + 90) / GeoTiles.TileDegrees)), a1 = Mathf.Min(17, (int)System.Math.Floor((maxLat + 90) / GeoTiles.TileDegrees));
                int b0 = (int)System.Math.Floor((minLon + 180) / GeoTiles.TileDegrees), b1 = (int)System.Math.Floor((maxLon + 180) / GeoTiles.TileDegrees);
                if (b1 - b0 > 71) b1 = b0 + 71; // 두 바퀴까지
                for (int a = a0; a <= a1; a++)
                    for (int b = b0; b <= b1; b++)
                    {
                        int real = ((b % 36) + 36) % 36;
                        double shift = (b - real) / 36 * 360.0 * GeoTiles.Scale; // 옮길 경도 (1e-4도)
                        var t = TileAt(ctx, a, real);
                        foreach (var r in t.Land) land.Add((r, shift));
                        foreach (var r in t.Lake) lakes.Add((r, shift));
                        foreach (var r in t.River) rivers.Add((r, shift));
                        foreach (var r in t.Urban) urban.Add((r, shift));
                        foreach (var r in t.Admin1) admin1.Add((r, shift));
                        foreach (var r in t.Road) roads.Add((r, shift));
                        foreach (var r in t.Road2) roads2.Add((r, shift));
                        foreach (var p in t.Places)
                        {
                            float fx = (float)((p.Lon + shift - ox) * sx / w), fy = (float)((p.Lat - oy) * sy / h);
                            if (fx >= 0f && fx <= 1f && fy >= 0f && fy <= 1f) Places.Add((fx, fy, p.Rank, p.Name));
                        }
                    }
                Fill(px, w, h, land, style.Land, sx, sy, ox, oy);
                Fill(px, w, h, urban, style.Urban, sx, sy, ox, oy);
                Fill(px, w, h, lakes, style.Lake, sx, sy, ox, oy);
                // 가까이 볼수록 강을 굵게 (2026-11-29 사용자: 호수 · 강이 보이게)
                int riverR = viewMeters <= 20000 ? 2 : viewMeters <= 200000 ? 1 : 0;
                foreach (var (r, s) in rivers) Line(px, w, h, r, style.River, sx, sy, ox - s, oy, riverR);
                // 멀리 볼수록 덜 그린다: 작은 도로는 200km 이하, 큰 도로는 600km 이하, 시도 경계는 1,500km 이하
                if (viewMeters <= 200000) foreach (var (r, s) in roads2) Line(px, w, h, r, style.Road2, sx, sy, ox - s, oy, 0);
                if (viewMeters <= 1500000) foreach (var (r, s) in admin1) Line(px, w, h, r, style.Admin1, sx, sy, ox - s, oy, 0);
                if (viewMeters <= 600000) foreach (var (r, s) in roads) Line(px, w, h, r, style.Road, sx, sy, ox - s, oy, viewMeters <= 60000 ? 1 : 0);
                if (_tex == null) _tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                else if (_tex.width != w || _tex.height != h) _tex.Reinitialize(w, h);
                _tex.SetPixels32(px);
                _tex.Apply(false);
                _key = key;
                return _tex;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("지도 바탕: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// 고리들을 짝홀 규칙으로 칠한다 (줄마다 교차점). 같은 그림 칸에 떨어지는 점은 건너뛰고(멀리 볼 때 빠르게), 줄마다 걸치는 변만 본다.
        /// </summary>
        private static void Fill(Color32[] px, int w, int h, List<(int[] ring, double shift)> rings, Color32 c, double sx, double sy, double ox, double oy)
        {
            var edges = new List<(double x0, double y0, double x1, double y1)>();
            foreach (var (r, shift) in rings)
            {
                int n = r.Length / 2;
                if (n < 3) continue;
                double ox2 = ox - shift;
                // 점을 그림 칸으로 옮기며 한 칸도 안 움직인 점은 뺀다 (고리 모양은 그대로 닫힘)
                double fx = (r[0] - ox2) * sx, fy = (r[1] - oy) * sy, lx = fx, ly = fy;
                for (int i = 1; i <= n; i++)
                {
                    bool last = i == n;
                    double x = last ? fx : (r[2 * i] - ox2) * sx, y = last ? fy : (r[2 * i + 1] - oy) * sy;
                    if (!last && System.Math.Abs(x - lx) < 1 && System.Math.Abs(y - ly) < 1) continue;
                    if (!((ly < 0 && y < 0) || (ly >= h && y >= h) || ly == y)) edges.Add((lx, ly, x, y));
                    lx = x; ly = y;
                }
            }
            if (edges.Count == 0) return;
            // 변을 위쪽 끝(작은 y) 순으로: 줄마다 지금 걸친 변만 본다
            edges.Sort((p, q) => System.Math.Min(p.y0, p.y1).CompareTo(System.Math.Min(q.y0, q.y1)));
            var active = new List<(double x0, double y0, double x1, double y1)>();
            var xs = new List<double>();
            int next = 0;
            for (int row = 0; row < h; row++)
            {
                double y = row + 0.5;
                while (next < edges.Count && System.Math.Min(edges[next].y0, edges[next].y1) <= y) active.Add(edges[next++]);
                active.RemoveAll(e => System.Math.Max(e.y0, e.y1) < y);
                xs.Clear();
                foreach (var e in active)
                    if ((e.y0 > y) != (e.y1 > y)) xs.Add(e.x0 + (y - e.y0) * (e.x1 - e.x0) / (e.y1 - e.y0));
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int a = Mathf.Max(0, (int)System.Math.Ceiling(xs[k] - 0.5)), b = Mathf.Min(w - 1, (int)System.Math.Floor(xs[k + 1] - 0.5));
                    for (int x = a; x <= b; x++) px[row * w + x] = c;
                }
            }
        }

        /// <param name="radius">선 굵기 반지름 (0 = 한 칸, 1 = 3칸, 2 = 5칸).</param>
        private static void Line(Color32[] px, int w, int h, int[] pts, Color32 c, double sx, double sy, double ox, double oy, int radius)
        {
            for (int i = 2; i + 1 < pts.Length; i += 2)
            {
                double x0 = (pts[i - 2] - ox) * sx, y0 = (pts[i - 1] - oy) * sy, x1 = (pts[i] - ox) * sx, y1 = (pts[i + 1] - oy) * sy;
                if ((x0 < -radius && x1 < -radius) || (x0 > w + radius && x1 > w + radius) || (y0 < -radius && y1 < -radius) || (y0 > h + radius && y1 > h + radius)) continue; // 화면 밖
                int steps = Mathf.Max(1, (int)System.Math.Ceiling(System.Math.Max(System.Math.Abs(x1 - x0), System.Math.Abs(y1 - y0))));
                if (steps > 4 * (w + h)) continue; // 화면 밖 먼 선분
                for (int k = 0; k <= steps; k++)
                {
                    int x = (int)(x0 + (x1 - x0) * k / steps), y = (int)(y0 + (y1 - y0) * k / steps);
                    for (int dy = -radius; dy <= radius; dy++)
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx >= 0 && yy >= 0 && xx < w && yy < h) px[yy * w + xx] = c;
                        }
                }
            }
        }
    }
}
