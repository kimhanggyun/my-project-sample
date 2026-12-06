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
        /// <summary>다시 그린 뒤 열어 둘 내 깃발 판 (장수 한 명 복귀 뒤 — 2026-12-06 사용자: [−] 누를 때마다 판이 닫혀 연속으로 빼기 불편).</summary>
        private static string _reopenFlag;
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
                ctx.LoadAlliances(r => { MyAllianceId = r?.MineId; if (root != null) app.ShowMain("territory"); });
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
                if (Owners != null && Mode < 2)
                {
                    // 깃발 표식을 눌렀나 (남의 깃발 포함)
                    foreach (var o in Owners.Values)
                        if (Shown(o) && FlagDefs.TryParseKey(o.RegionId, out var fc) && (Pos(fc) - lp).sqrMagnitude <= 44f * 44f)
                        {
                            if (o.OwnerAccountId == ctx.AccountId) OpenFlagSheet(app, root, o, Last != null && Last.Ok ? (GeoPoint?)tapPoint : null);
                            else OpenOtherFlagSheet(app, root, o, here, myAlliance != null && o.OwnerAllianceId == myAlliance);
                            return;
                        }
                    // 내 깃발 원(땅) 안을 눌렀나 → 가장 가까운 내 깃발 판 (그 자리에 깃발 더 꽂기도, 2026-11-15 사용자)
                    TerritoryOwner mine = null; float best = float.MaxValue;
                    foreach (var o in Owners.Values)
                    {
                        if (o.OwnerAccountId != ctx.AccountId || !ShowMine || !FlagDefs.TryParseKey(o.RegionId, out var mc)) continue;
                        float d2 = (Pos(mc) - lp).sqrMagnitude, r = o.RadiusM * ppm;
                        if (d2 <= r * r && d2 < best) { best = d2; mine = o; }
                    }
                    if (mine != null) { OpenFlagSheet(app, root, mine, Last != null && Last.Ok ? (GeoPoint?)tapPoint : null); return; }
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
                    if (!ctx.IsMaster && !flags.Within(now, flags.CellOf(target), myRadius)) { Toast(map, ctx.T("ui.terr.plant.outOfRange")); return; } // 마스터는 범위 밖도 (R-180)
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
            MapButton(left, "ico.attend", null, () => app.Show(new AttendanceScreen())); // 출석 (2026-12-03 사용자: 우편함에서 떼어 냄)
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
                        Notice = r == null ? ctx.T("ui.hire.failed") : ctx.T("ui.terr.seeded", r.Owners.Count);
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
            if (_reopenFlag != null)
            {
                string key = _reopenFlag; _reopenFlag = null;
                if (Owners != null && Owners.TryGetValue(key, out var again) && again.OwnerAccountId == ctx.AccountId) OpenFlagSheet(app, root, again);
            }
            if (!ctx.OnlineEnabled) { Toast(map, ctx.T("ui.territory.needOnline")); return; }
            string loc = Last != null && Last.Ok ? Last.Point.ToString() : null;

            // 지도가 전부 (2026-11-15 사용자): 파란 원 안 = 깃발 꽂기, 내 깃발 · 그 땅 = 장수 회수 · 수입 · 더 꽂기, 남의 깃발 = 정보 · 공격. 아래 칸 없음 (알림은 토스트)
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
            long t = 0;
            if (o?.Defense?.Corps == null) return 0;
            foreach (var c in o.Defense.Corps) foreach (var u in c.Units) t += OnlineJson.Read<Game.Campaign.Roster.UnitState>(u.UnitJson)?.Troops ?? 0;
            return t;
        }

        /// <summary>반지름 → 계급 첫 글자 (깃 글자).</summary>
        private static string RankLetter(GameContext ctx, long radius)
        {
            string id = null;
            foreach (var r in ctx.Defs.Campaign.Ranks) if (r.FlagRadiusM <= radius) id = r.Id;
            string name = ctx.T("rank." + (id ?? "squad"));
            return string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);
        }

        /// <summary>병력 어림 (정찰): 천 단위로 내려 "약 n천".</summary>
        private static string Rough(long troops) => troops < 1000 ? "1천 미만" : "약 " + (troops / 1000).ToString("N0") + "천";

        private static string FormatKm(long m) => m >= 1000 ? (m / 1000f).ToString("0.#") + "km" : m + "m";

        private static string Pending(GameContext ctx, TerritoryOwner o)
        {
            if (o.Pending == null || o.Pending.Count == 0) return ctx.T("ui.territory.pendingNone");
            var parts = new List<string>();
            foreach (var kv in o.Pending) parts.Add(ctx.T("resource." + kv.Key) + " " + kv.Value.ToString("N0"));
            return ctx.T("ui.territory.pending", string.Join(" · ", parts));
        }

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

        /// <summary>깃발에 나간 장수 이름들 (R-109, 여럿이면 " · "로).</summary>
        private static string GeneralNames(GameContext ctx, TerritoryOwner o) => string.Join(" · ", TerritoryFlags.GeneralsOf(o).ConvertAll(id => ctx.GeneralName(id)));

        /// <summary>꽂기 판에서 고른 장수들 (판을 다시 그려도 유지).</summary>
        private static readonly List<string> _plantPick = new List<string>();

        /// <summary>꽂기 판에서 고른 깃발전 맵 (R-168).</summary>
        private static string _plantMap;
        /// <summary>꽂기 판에서 마지막으로 고른 군단 (R-175, null = 1군단).</summary>
        private static string _plantArmy;

        /// <summary>꽂기 판 세그먼트: general = 장수 (모든 장수 격자), army = 군단 (군단 카드).</summary>
        private static string _plantSeg = "general";

        /// <summary>
        /// 지도에서 누른 자리에 깃발 꽂기 (R-96 · R-109 · R-178, 2026-12-02 사용자 새로 짬): [장수] [군단] 세그먼트 —
        /// 장수 = 모든 장수 격자 (한 줄 셋, 체크), 못 나가는 장수는 흐리게 + 까닭 띠 (파견 중 · 부상 · 부대 없음);
        /// 군단 = 군단 카드 세로 목록 (이름 · 전용 지형 · 장수 얼굴 · 보낼 수 있음 n/m), 누르면 그 군단의 보낼 수 있는 장수를 모두 고름 — 고른 것은 [장수]에서 하나씩 고침.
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

            var (content, close) = Ui.BottomSheet(root, ctx.T(reinforce ? "ui.terr.reinforceTitle" : "ui.terr.plantHere"), reinforce ? 1180 : 1400);
            // 내용을 바꾸면 판을 다시 그림 — 닫고 바로 여는 판은 올라오는 움직임 없이 그 자리에 (Ui.BottomSheet 공통)
            void Redraw() { close(); OpenPlantSheet(app, root, here, target, radius, reinforceKey); }
            Ui.Column(content, 12, 0);
            Ui.Label(content, reinforce ? ctx.T("ui.terr.reinforceNote") : ctx.T("ui.terr.plantHereNote", FormatKm(radius)), 22, TextAnchor.MiddleLeft, Palette.TextDim);
            if (!reinforce)
            {
                // 깃발전 전장 (R-168, 2026-11-28 사용자): 꽂을 때 분류 [야전 · 성새전 · 수상전]에서 고름
                var fdm = ctx.Territory?.Flags;
                if (_plantMap == null || fdm == null || !fdm.IsMap(_plantMap)) _plantMap = fdm?.DefaultMap ?? "crowd_plain";
                Ui.Label(content, ctx.T("ui.terr.plantMap", FlagMaps.Name(ctx, _plantMap)), 22, TextAnchor.MiddleLeft, Palette.Text);
                FlagMaps.Picker(ctx, content, _plantMap, id => { _plantMap = id; Redraw(); });
            }
            Ui.MidTabs(content, new[] { ("general", ctx.T("ui.terr.segGeneral")), ("army", ctx.T("ui.terr.segArmy")) }, _plantSeg, id => { _plantSeg = id; Redraw(); });
            var list = Ui.ScrollList(content, "Pick", 12, 4);
            Ui.Size(list.parent.parent, -1, -1, 1);
            ScrollMemory.Keep(list, "plant." + _plantSeg);

            // 맨 아래 고정 줄: n명 · 병력 합 + [깃발 꽂기]
            var foot = Ui.Row(content, "Go", 88, 12);
            foot.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            foot.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var sumBox = Ui.Rect(foot, "Sum");
            Ui.Size(sumBox, 88, -1, -1, 1);
            var sum = Ui.Label(sumBox, "", 26, TextAnchor.MiddleLeft);
            Ui.Fill(sum.rectTransform);
            Button go = null;
            void Refresh()
            {
                long troops = 0;
                foreach (var id in _plantPick) troops += FlagArmyCards.TroopsOf(ctx, id);
                sum.text = ctx.T("ui.terr.pickSum", _plantPick.Count, Ui.Compact(troops, 1000));
                go.GetComponentInChildren<Text>().text = ctx.T(reinforce ? "ui.terr.reinforceGo" : "ui.terr.plantGo", _plantPick.Count);
                Ui.SetPrimaryEnabled(go, _plantPick.Count > 0);
            }
            go = Ui.PrimaryButton(foot, "", () =>
            {
                var req = reinforce ? new PlantRequest { FlagKey = reinforceKey, GeneralIds = new List<string>(_plantPick) }
                    : new PlantRequest { Location = here.ToString(), Target = target.ToString(), GeneralIds = new List<string>(_plantPick), MapId = _plantMap };
                close();
                var end = Loading.Begin(); // 공통 로딩 (H5): 꽂기 → 장부 다시 받기까지
                ctx.PlantFlag(req, r =>
                {
                    if (r != null && r.Ok) _plantPick.Clear();
                    Notice = r == null ? ctx.T("ui.hire.failed") : reinforce && r.Ok ? ctx.T("ui.terr.reinforced") : ctx.T("ui.terr.plant." + r.Reason);
                    NamesFetched = false;
                    Reload(app, root, end); // 바뀐 깃발 · 수입을 다시 받아 그린다
                });
            }, 88, 30);
            Ui.Size(go, 88, 360).flexibleWidth = 0;

            if (_plantSeg == "army")
            {
                FlagArmyCards.Draw(ctx, list, keys, Why, key => _plantPick.Count > 0 && FlagArmyCards.IsWhole(ctx, key, Why, _plantPick), (key, recolor) =>
                {
                    FillArmy(key);
                    if (_plantPick.Count == 0) { Game.Unity.UI.Toast.Show(ctx.T("ui.terr.armyNone"), bad: true); return; }
                    _plantArmy = key;
                    recolor();
                    Refresh();
                    Game.Unity.UI.Toast.Show(ctx.T("ui.terr.armyPicked", ctx.T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(key)), _plantPick.Count));
                });
            }
            else
            {
                // 모든 장수 (보낼 수 있는 장수 먼저, 그 안은 장수 목록 차례)
                var gids = new List<string>();
                foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals)) if (Why(g.GeneralId) == null) gids.Add(g.GeneralId); // 나 먼저 (R-182)
                foreach (var g in Game.Flow.GeneralRoster.MineFirst(ctx.State.Generals)) if (Why(g.GeneralId) != null) gids.Add(g.GeneralId);
                RectTransform row = null;
                for (int i = 0; i < gids.Count; i++)
                {
                    if (i % 3 == 0)
                    {
                        row = Ui.Row(list, "Row", 236, 12);
                        row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
                    }
                    string gid = gids[i];
                    string why = Why(gid);
                    var (cell, paint) = FlagArmyCards.GeneralCell(ctx, row, gid, why, () => _plantPick.Contains(gid));
                    var tap = cell.gameObject.AddComponent<Button>();
                    tap.targetGraphic = cell.GetComponent<Image>();
                    tap.onClick.AddListener(() =>
                    {
                        Sfx.Play("click", 0.5f);
                        if (why != null) { Game.Unity.UI.Toast.Show(ctx.GeneralName(gid) + ": " + why, bad: true); return; }
                        if (_plantPick.Contains(gid)) _plantPick.Remove(gid); else _plantPick.Add(gid);
                        paint();
                        Refresh();
                    });
                }
                if (row != null) for (int k = gids.Count % 3; k > 0 && k < 3; k++) Ui.Size(Ui.Rect(row, "Empty"), 236, -1, -1, 1);
            }
            Refresh();
        }

        /// <summary>내 깃발 판 (R-109, 2026-12-06 깃발 카드 공용): 깃발 카드 · 파견 부대 카드 가로 줄 (− 복귀 · + 파견) · [⚑ 이 자리에 깃발 더 꽂기].</summary>
        private static void OpenFlagSheet(GameApp app, RectTransform root, TerritoryOwner flag, GeoPoint? plantAt = null)
        {
            var ctx = app.Context;
            var fd = ctx.Territory?.Flags;
            long radius = TerritoryFlags.RadiusOf(ctx.Defs, ctx.State);
            bool canPlant = plantAt != null && Last != null && Last.Ok && fd != null && (ctx.IsMaster || fd.Within(Last.Point, fd.CellOf(plantAt.Value), radius)) && FlagDefs.KeyOf(fd.CellOf(plantAt.Value)) != flag.RegionId;
            var (content, close) = Ui.BottomSheet(root, null, 1010 + (canPlant ? 96 : 0));
            Ui.Column(content, 12, 0);
            FlagBody(app, root, content, flag, close, false);
            if (canPlant)
            {
                // 내 땅 안의 다른 자리에 깃발 더 꽂기 (내 원과는 겹쳐도 된다, R-96) — 깃발 아이콘 (2026-12-06 사용자)
                var at = plantAt.Value; var me = Last.Point;
                var more = Ui.SecondaryButton(content, ctx.T("ui.terr.plantMore"), () => { close(); OpenPlantSheet(app, root, me, at, radius); }, 80, 26);
                var label = more.GetComponentInChildren<Text>();
                var lr = label.rectTransform;
                lr.offsetMin = new Vector2(lr.offsetMin.x + 40f, lr.offsetMin.y);
                var ic = Ui.Rect(more.transform, "FlagIcon");
                ic.anchorMin = ic.anchorMax = new Vector2(0.5f, 0.5f);
                ic.sizeDelta = new Vector2(40f, 40f);
                ic.anchoredPosition = new Vector2(-label.preferredWidth / 2f - 6f, 0f);
                var ii = Ui.Background(ic, FlagViews.MineGreen); ii.sprite = SegmentArt.Icon("ico.flag"); ii.preserveAspect = true; ii.raycastTarget = false;
            }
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
            FlagViews.FlagCard(app, root, parent, flag, FlagViews.Kind.Mine, close, () => { close?.Invoke(); CollectOne(app, root, flagKey); },
                head ? (System.Action)(() => ShowOnMap(app, flag)) : null, onRefill: () => { close?.Invoke(); RefillOne(app, root, flag); });
            // 파견 부대: 머리 줄 + 우리 부대 카드(공통, 출진 화면과 같은 카드) 가로 줄, 카드마다 − (복귀), 끝에 + (파견)
            var gh = Ui.Row(parent, "UnitsHead", 44, 10);
            gh.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var ght = Ui.Label(gh, ctx.T("ui.terr.unitsOut", ids.Count), 26, TextAnchor.MiddleLeft);
            ght.fontStyle = FontStyle.Bold;
            Ui.Size(ght, 44, -1, -1, 1);
            Ui.SmallInfo(gh, anchor => Ui.TextTip(root, anchor, ctx.T("ui.terr.unitsOutHint")), 40); // 글 대신 ⓘ → 설명 (2026-12-06 사용자)
            var row = Ui.HScrollRow(parent, "Generals", SortiePrep.CardH + 14f, 14, 4); // 여백만큼 더 (2026-12-03 캡처: + 카드 아래 테두리가 잘림)
            var places = flag.Defense?.Board?.Places;
            foreach (var gid in ids)
            {
                string id = gid;
                var comp = ctx.State.FindCorps(id) ?? new Game.Campaign.Roster.CorpsComposition { GeneralId = id }; // 모든 군단에서 (R-175)
                var p = places?.Find(x => x.GeneralId == id);
                var (fn, ff) = TerritoryFlags.TroopsOf(ctx.Defs, flag, id); // 깃발 병력 (수비 복사본, R-193: 수비전에서 줄어듦 · R-194: 통솔 한도까지 충원)
                string troopsText = fn < ff ? fn.ToString("N0") + "<size=20> / " + ff.ToString("N0") + "</size>" : fn.ToString("N0"); // 지금 / 통솔 한도 (R-194)
                var card = SortiePrep.CorpsCard(ctx, row, comp, troopsText: troopsText, tag: p == null ? null : ctx.T("ui.defBoard.stance." + p.Stance) + (p.AmbushPoint > 0 ? " · " + ctx.T("ui.defBoard.ambushTag", p.AmbushPoint) : ""),
                    tagColor: p == null ? default : FlagViews.StanceColor(p.Stance), rightPad: 72f); // 이름이 − 단추 밑으로 가지 않게
                CornerBadge(card, "−", Palette.Bad, () =>
                {
                    if (ids.Count <= 1)
                        Ui.Confirm(root, ctx.T("ui.terr.recallLastTitle"), ctx.T("ui.terr.recallConfirm"), ctx.T("ui.terr.recallLastGo"), () => { close?.Invoke(); Recall(app, root, flagKey, null); }, (ctx.T("ui.common.cancel"), () => { }));
                    else { close?.Invoke(); Recall(app, root, flagKey, new List<string> { id }, reopen: !head); } // 한 명만 = (지도의) 판을 다시 열어 이어서 뺄 수 있게 · 내 깃발 목록은 그 자리에 다시 그려짐
                });
            }
            // + 카드 (장수 추가 파견, R-115 — 보낸 뒤 원래 장수를 복귀하면 바꾸기)
            {
                var here0 = Last != null && Last.Ok ? Last.Point : default;
                AddCard(row, ctx.T("ui.terr.dispatch"), !attacked ? (System.Action)(() => { close?.Invoke(); OpenPlantSheet(app, root, here0, here0, radius, flagKey); }) : null, SortiePrep.CardH, 200);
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

        /// <summary>카드 오른쪽 위 둥근 표 (− 복귀 · + 고르기 · ✓ 고름). 누름이 카드로 새지 않게 따로 Button. 돌려준 글 · 바탕으로 모양을 바꿀 수 있다.</summary>
        private static (Text text, Image back) CornerBadge(RectTransform card, string mark, Color color, System.Action onTap)
        {
            var dot = Ui.Rect(card, "Badge");
            dot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            dot.anchorMin = dot.anchorMax = new Vector2(1f, 1f);
            dot.pivot = new Vector2(0.5f, 0.5f);
            dot.sizeDelta = new Vector2(50f, 50f);
            dot.anchoredPosition = new Vector2(-38f, -38f); // 카드 안쪽 모서리 (2026-12-06 사용자: 카드 위로 9px 나가 스크롤 줄에 잘려 보였음)
            var img = Ui.Background(dot, color);
            img.sprite = UiShapes.Circle;
            var t = Ui.Label(dot, mark, 34, TextAnchor.MiddleCenter, Color.white);
            t.fontStyle = FontStyle.Bold; t.raycastTarget = false;
            Ui.Fill(t.rectTransform);
            var b = dot.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            if (onTap != null) b.onClick.AddListener(() => { Sfx.Play("click", 0.5f); onTap(); });
            return (t, img);
        }

        /// <summary>장수 복귀 (which = null이면 모두 → 깃발 거둠). 거두며 나온 수입은 바로 받는다.</summary>
        private static void Recall(GameApp app, RectTransform root, string flagKey, List<string> which, bool reopen = false)
        {
            var ctx = app.Context;
            var end = Loading.Begin(); // 공통 로딩 (H5): 회수 → 수입 받기 → 장부 다시 받기까지
            ctx.RecallFlag(new RecallRequest { FlagKey = flagKey, GeneralIds = which }, r =>
            {
                NamesFetched = false;
                if (r == null || !r.Ok)
                {
                    Notice = r == null ? ctx.T("ui.hire.failed") : ctx.T("ui.terr.recall." + r.Reason);
                    Reload(app, root, end); // 바뀐 깃발 · 수입을 다시 받아 그린다
                    return;
                }
                // 거두며 나온 수입 우편은 바로 받는다 (2026-11-16 사용자: 수입은 우편함을 거치지 않고)
                ctx.ClaimMailWhere(m => m.Kind == MailKinds.TerritoryIncome && m.RegionId == flagKey, sum =>
                {
                    string got = sum == null ? null : MailScreen.Amounts(ctx, sum);
                    Notice = r.Flag == null ? (got != null ? ctx.T("ui.terr.recall.removedGot", got) : ctx.T("ui.terr.recall.removed")) : ctx.T("ui.terr.recall.ok");
                    if (reopen && r.Flag != null) _reopenFlag = flagKey;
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
                    var owners = new Dictionary<string, TerritoryOwner>();
                    if (res != null) foreach (var o in res.Owners) owners[o.RegionId] = o;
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
            if (!force && Last != null && Last.Ok && Time.realtimeSinceStartup - _lastAt < LocationFreshSeconds) { then(true); return; } // 10분 안에 받은 위치면 그대로
            void Ask()
            {
                ctx.Location.Request(r =>
                {
                    // 다시 받다가 실패하면 전에 받은 위치를 그대로 (GPS가 잠깐 안 잡혀도 꽂기가 막히지 않게)
                    if (r != null && r.Ok) { Last = r; _lastAt = Time.realtimeSinceStartup; }
                    else if (Last == null || !Last.Ok) Last = r;
                    NamesFetched = false;
                    PanM = Vector2.zero;
                    then(Last != null && Last.Ok);
                });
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
        /// 충원 (R-194, 2026-12-06 사용자 "줄어들게 + 수동 충원", "곡식으로"): 깃발 수비 복사본의 줄어든 병력을 처음 인원까지, 곡식 = 징병 값 × 모자란 인원.
        /// 기기에서 행동(flag.refill)으로 곡식을 쓰고, 서버가 같은 규칙으로 검사(내 깃발 · 공격받는 중 아님 · 인원 = 모자란 인원) 뒤 깃발을 채운다. 다시 받아 그림.
        /// </summary>
        private static void RefillOne(GameApp app, RectTransform root, TerritoryOwner flag)
        {
            var ctx = app.Context;
            long need = TerritoryFlags.RefillNeed(ctx.Defs, flag);
            if (need <= 0) { Toast(root, ctx.T("ui.flagCard.refillFull")); return; }
            long tn = 0, tf = 0;
            foreach (var g in TerritoryFlags.GeneralsOf(flag)) { var (n1, f1) = TerritoryFlags.TroopsOf(ctx.Defs, flag, g); tn += n1; tf += f1; }
            long cost = new TroopService(ctx.Defs).ConscriptCost(need);
            string key = flag.RegionId;
            Ui.ActionPopup(ctx, root, new Ui.ActionSpec
            {
                Title = ctx.T("ui.flagCard.refillTitle"),
                Sub = ctx.T("ui.flagCard.refillSub"),
                Lines = (m, a) => new List<(string, string)> { (ctx.T("ui.troops.row.troops"), tn.ToString("N0") + " → " + tf.ToString("N0")) },
                Cost = (m, a) => (ResourceIds.Supply, cost),
                Primary = ctx.T("ui.flagCard.refillGo"),
                OnOk = (m, a) =>
                {
                    if (!ctx.Do(PlayerActionRunner.FlagRefill(key, need))) { Toast(root, ctx.T("ui.hire.failed"), true); return; }
                    var end = Loading.Begin();
                    ctx.Flush(r =>
                    {
                        bool bad = r != null && r.Outcome == SyncOutcomes.Rejected;
                        Notice = ctx.T(bad ? "ui.hire.failed" : "ui.flagCard.refillDone");
                        Reload(app, root, end); // 서버가 채운 깃발을 다시 받아 그림
                    });
                },
            });
        }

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
                if (r == null) { end(); Notice = ctx.T("ui.hire.failed"); if (root != null) app.ShowMain("territory"); return; }
                // 이 깃발의 수입 우편 (방금 것 + 전에 남은 것)을 우편함에서 찾아 바로 받는다
                ctx.ClaimMailWhere(m => m.Kind == MailKinds.TerritoryIncome && m.RegionId == regionId, sum =>
                {
                    string got = sum == null ? null : MailScreen.Amounts(ctx, sum);
                    Notice = sum == null ? ctx.T("ui.hire.failed") : got == null ? ctx.T("ui.territory.nothing") : ctx.T("ui.territory.got", got);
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
            var (content, close) = Ui.BottomSheet(root, null, ally ? 640 : 900);
            Ui.Column(content, 14, 0);
            // 2026-12-03 사용자 "상대방 정보 알 필요 없어 — 모르고 공격했다가 실패하는 게 이 게임의 핵심": 수비 배치 · 매복 · 함정 · 장수 수는 "?"
            FlagViews.FlagCard(app, root, content, o, ally ? FlagViews.Kind.Ally : FlagViews.Kind.Enemy, close);
            if (ally) return;
            FlagViews.RulesRow(ctx, content, false);
            string loc = Last != null && Last.Ok ? Last.Point.ToString() : null;
            // 위치를 모르면 [공격]을 누를 때 동의 · 확인한 뒤 검사 (위치는 공격 · 꽂기 때만)
            string err = loc == null ? null : TerritoryFlags.CheckSiege(ctx.Territory, ctx.Defs, ctx.State, ctx.AccountId, Owners, o.RegionId, loc, now);
            if (err == null)
            {
                string key = o.RegionId; var def = o.Defense;
                Ui.PrimaryButton(content, ctx.T("ui.terr.attack"), () =>
                {
                    close();
                    WithLocation(app, root, ok =>
                    {
                        string at = ok ? Last.Point.ToString() : null;
                        string why = !ok ? ctx.T("ui.territory.failed", Last?.Reason ?? "?")
                            : TerritoryFlags.CheckSiege(ctx.Territory, ctx.Defs, ctx.State, ctx.AccountId, Owners, key, at, ctx.Clock.UtcNow.ToUnixTimeSeconds());
                        if (why != null) { Notice = why; if (root != null) app.ShowMain("territory"); return; }
                        // 공성전 준비 (R-113): 서버에 준비 시작 → 준비 시간이 있으면 카운트다운 화면, 없으면 바로 출진
                        ctx.StartSiege(new SiegeRequest { FlagKey = key, Location = at }, Loading.Wrap<SiegeResponse>(sr =>
                        {
                            if (sr == null) { Notice = ctx.T("ui.hire.failed"); if (root != null) app.ShowMain("territory"); return; }
                            if (!sr.Ok) { Notice = sr.Reason == SiegeReasons.Busy ? ctx.T("ui.siege.busy") : sr.Message ?? ctx.T("ui.siege.cannot"); if (root != null) app.ShowMain("territory"); return; }
                            if (sr.StartsAtUnixSeconds > ctx.Clock.UtcNow.ToUnixTimeSeconds()) app.Show(new SiegePrepScreen(key, at, def, sr.StartsAtUnixSeconds));
                            else app.Show(new TerritorySortieScreen(key, at, def));
                        }));
                    });
                }, 100, 32);
            }
            else Ui.Label(content, o.ProtectedUntilUnixSeconds > now ? ctx.T("ui.terr.protected", (o.ProtectedUntilUnixSeconds - now + 59) / 60) : err, 24, TextAnchor.MiddleLeft, Palette.TextDim);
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
    /// 연합 (territory.md 6장, R-49): 내 연합(이름·인원·[탈퇴]) 또는 만들기(이름 입력), 다른 연합 목록과 [가입] (지금은 신청 없이 바로).
    /// </summary>
    public sealed class AllianceScreen : GameScreen
    {
        private int _max = 30;
        /// <summary>
        /// 마지막으로 받은 연합 목록 (앱이 켜져 있는 동안, 2026-12-02 사용자 "연합탭 누르면 2번 빤짝임"): 탭을 열면 이것부터 바로 그리고,
        /// 뒤에서 새로 받아(닉네임까지) 그린 것과 다를 때만 그 자리에서 다시 그린다. 처음 한 번만 "불러오는 중".
        /// </summary>
        private static AllianceListResponse _cache;
        /// <summary>지금 그려 둔 목록의 지문 (목록 JSON + 보이는 닉네임).</summary>
        private string _drawn;

        // 2026-12-01 사용자 "연합 너무 구려, 화려하게": 위 = 움직이는 연합 깃발 띠(빛살 · 빛 가루 + 문장), 내 연합이면 연합원 막대 · 관리 · 연합원 칸,
        // 없으면 연합의 좋은 점 · 만들기 칸 · 연합 목록 카드(문장 · 이름 · 인원 막대 · 가입 방식 · [가입]).
        private static readonly Color Ink = new Color(0.11f, 0.12f, 0.17f);
        private static readonly Color GoldC = new Color(0.86f, 0.66f, 0.18f);
        private static readonly Color Green = new Color(0.20f, 0.42f, 0.25f);
        private static readonly Color[] CrestColors =
        {
            new Color(0.62f, 0.20f, 0.17f), new Color(0.20f, 0.42f, 0.25f), new Color(0.22f, 0.34f, 0.58f),
            new Color(0.47f, 0.31f, 0.63f), new Color(0.72f, 0.55f, 0.18f), new Color(0.30f, 0.30f, 0.33f),
        };

        public override void Build()
        {
            // [연합] 탭 (공통 타이틀, 탭이라 뒤로 없음)
            var (header, list, _, _) = Ui.TitledPage(Root, T("ui.alliance.title"), null);
            if (_cache != null) Draw(list, _cache);
            else Ui.Label(list, T("ui.hire.loading"), Ui.FontSmall, TextAnchor.MiddleCenter, Palette.TextDim);
            Ctx.LoadAlliances(res =>
            {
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

        private void Draw(RectTransform list, AllianceListResponse res)
        {
            _drawn = Sig(res);
            {
                Alliance mine = res.MineId == null ? null : res.Alliances.Find(a => a.Id == res.MineId);
                _max = res.MemberMax;
                if (mine != null) MineView(list, mine, res.MemberMax);
                else
                {
                    Hero(list, null, T("ui.alliance.heroTitle"), T("ui.alliance.heroSub"), null, 0f);
                    CreateCard(list);
                }
                int shown = 0;
                foreach (var a in res.Alliances) if (a.Id != res.MineId) shown++;
                Ui.SectionHeader(list, T("ui.alliance.listTitle", shown));
                foreach (var a in res.Alliances)
                {
                    if (a.Id == res.MineId) continue;
                    AllianceRow(list, a, res.MemberMax, mine == null);
                }
                if (shown == 0) Ui.EmptyNote(list, T("ui.alliance.none"));
            }
        }

        /// <summary>연합 문장: 이름에 따라 정해지는 색 동그라미 + 금테 + 이름 첫 글자 (이름이 없으면 "盟").</summary>
        private RectTransform Crest(Transform parent, string name, float size)
        {
            var c = Ui.Rect(parent, "Crest");
            Ui.Size(c, size, size).flexibleWidth = 0;
            int h = 0;
            foreach (char ch in name ?? "") h = h * 31 + ch;
            var color = name == null ? Palette.Seal : CrestColors[(h & 0x7fffffff) % CrestColors.Length];
            var ring = Ui.Background(c, GoldC); ring.sprite = UiShapes.Circle; ring.raycastTarget = false;
            var inner = Ui.Fill(Ui.Rect(c, "Inner"));
            inner.offsetMin = new Vector2(size * 0.07f, size * 0.07f); inner.offsetMax = new Vector2(-size * 0.07f, -size * 0.07f);
            var ii = Ui.Background(inner, color); ii.sprite = UiShapes.Circle; ii.raycastTarget = false;
            var g = Ui.Label(inner, string.IsNullOrEmpty(name) ? "盟" : name.Substring(0, 1), Mathf.RoundToInt(size * 0.48f), TextAnchor.MiddleCenter, Ui.OnAccent);
            g.font = Ui.TitleFont;
            g.raycastTarget = false;
            Ui.Fill(g.rectTransform);
            return c;
        }

        /// <summary>위 띠: 먹색 바탕 · 금빛 빛살이 돌고 빛 가루가 날림 · 왼쪽 문장(떠오름) · 오른쪽 제목 · 부제 · (있으면) 인원 막대.</summary>
        private void Hero(RectTransform list, string crestName, string title, string sub, string gaugeText, float gauge)
        {
            const float H = 330f;
            var art = Ui.Rect(list, "Hero");
            Ui.Size(art, H);
            var ab = Ui.Background(art, Ink); ab.sprite = UiShapes.Rounded(18); ab.type = Image.Type.Sliced;
            art.gameObject.AddComponent<RectMask2D>();
            var fx = art.gameObject.AddComponent<BannerFx>();
            fx.Height = H;
            var rays = Ui.Rect(art, "Rays");
            rays.anchorMin = rays.anchorMax = new Vector2(0f, 0.5f);
            rays.anchoredPosition = new Vector2(200, 0);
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
            holder.anchoredPosition = new Vector2(200, 0);
            holder.sizeDelta = new Vector2(220, 220);
            var glow = Ui.Rect(holder, "Glow");
            glow.anchorMin = glow.anchorMax = new Vector2(0.5f, 0.5f);
            glow.sizeDelta = new Vector2(280, 280);
            var gi = Ui.Background(glow, new Color(1f, 0.8f, 0.35f, 0.4f)); gi.sprite = UiShapes.Circle; gi.raycastTarget = false;
            fx.Glow = gi;
            var crest = Crest(holder, crestName, 220);
            crest.anchorMin = crest.anchorMax = new Vector2(0.5f, 0.5f);
            crest.sizeDelta = new Vector2(220, 220);
            fx.Hero = holder;
            var rnd = new System.Random((crestName ?? "alliance").GetHashCode());
            for (int i = 0; i < 16; i++)
            {
                var sp = Ui.Rect(art, "Spark");
                sp.anchorMin = sp.anchorMax = new Vector2((float)rnd.NextDouble(), 1f);
                float sz = 5 + (float)rnd.NextDouble() * 8;
                sp.sizeDelta = new Vector2(sz, sz);
                var si = Ui.Background(sp, new Color(1f, 0.86f, 0.45f, 0f)); si.sprite = UiShapes.Circle; si.raycastTarget = false;
                fx.Sparks.Add((sp, si, 0.08f + (float)rnd.NextDouble() * 0.12f, (float)rnd.NextDouble()));
            }
            var tl = Ui.Label(Ui.Place(Ui.Rect(art, "Title"), 340, 50, 660, 80), title, 56, TextAnchor.MiddleLeft, Ui.OnAccent);
            tl.font = Ui.TitleFont; tl.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(tl.rectTransform);
            var sl = Ui.Label(Ui.Place(Ui.Rect(art, "Sub"), 342, 134, 660, 80), sub, 26, TextAnchor.UpperLeft, new Color(0.92f, 0.88f, 0.78f));
            Ui.Fill(sl.rectTransform);
            if (gaugeText != null)
            {
                var track = Ui.Place(Ui.Rect(art, "Track"), 342, 236, 420, 18);
                var tk = Ui.Background(track, new Color(1, 1, 1, 0.18f)); tk.sprite = UiShapes.Rounded(9); tk.type = Image.Type.Sliced;
                var fill = Ui.Rect(track, "Fill");
                fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(Mathf.Clamp01(gauge), 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
                var fi = Ui.Background(fill, GoldC); fi.sprite = UiShapes.Rounded(9); fi.type = Image.Type.Sliced;
                var gt = Ui.Label(Ui.Place(Ui.Rect(art, "GaugeText"), 776, 222, 230, 46), gaugeText, 26, TextAnchor.MiddleLeft, Ui.OnAccent);
                gt.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(gt.rectTransform);
            }
            else
            {
                // 연합의 좋은 점 알약 셋
                float x = 342;
                foreach (var k in new[] { "ui.alliance.perk1", "ui.alliance.perk2", "ui.alliance.perk3" })
                {
                    var pill = Ui.Place(Ui.Rect(art, "Perk"), x, 236, 10, 46);
                    var pi = Ui.Background(pill, new Color(1f, 1f, 1f, 0.14f)); pi.sprite = UiShapes.Rounded(12); pi.type = Image.Type.Sliced;
                    var pt = Ui.Label(pill, T(k, _max), 22, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.62f));
                    pt.fontStyle = FontStyle.Bold; Ui.Fill(pt.rectTransform);
                    float w = pt.preferredWidth + 32;
                    pill.sizeDelta = new Vector2(w, 46);
                    x += w + 10;
                }
            }
        }

        private void CreateCard(RectTransform list)
        {
            var card = Ui.Card(list, "Create", 22, 12);
            var title = Ui.Label(card, T("ui.alliance.createTitle"), 36);
            title.font = Ui.TitleFont;
            Ui.Size(title, 52);
            var row = Ui.Row(card, "Row", 96, 16);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            Crest(row, null, 88);
            var name = Ui.TextInput(row, T("ui.alliance.namePlaceholder"), 12, 88, 30);
            Ui.Size(name, 88, -1, -1, 1);
            var go = Ui.PrimaryButton(row, T("ui.alliance.create"), () => Ctx.CreateAlliance(name.text, Loading.Wrap<AllianceResponse>(r => Reopen(r))), 88, 30);
            Ui.Size(go, 88, 200).flexibleWidth = 0;
        }

        /// <summary>연합 목록 한 장: 문장 · 이름 · 인원 막대 (n/30) · 가입 방식 꼬리표 · [가입] / [가입 신청] / [신청함].</summary>
        private void AllianceRow(RectTransform list, Alliance a, int max, bool canJoin)
        {
            var card = Ui.Rect(list, "A_" + a.Id);
            Ui.Size(card, 150);
            var bg = Ui.Background(card, Palette.Card); bg.sprite = UiShapes.Rounded(16); bg.type = Image.Type.Sliced;
            var crest = Crest(card, a.Name, 110);
            crest.anchorMin = crest.anchorMax = crest.pivot = new Vector2(0f, 0.5f);
            crest.anchoredPosition = new Vector2(22, 0);
            var nm = Ui.Label(Ui.Place(Ui.Rect(card, "Name"), 154, 18, 460, 54), a.Name, 34);
            nm.fontStyle = FontStyle.Bold; nm.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(nm.rectTransform);
            var tag = Ui.Place(Ui.Rect(card, "Mode"), 154 + nm.preferredWidth + 16, 26, 10, 40);
            var ti = Ui.Background(tag, a.Open ? Green : Palette.TextDim); ti.sprite = UiShapes.Rounded(10); ti.type = Image.Type.Sliced;
            var tt = Ui.Label(tag, T(a.Open ? "ui.alliance.modeOpen" : "ui.alliance.modeAsk"), 20, TextAnchor.MiddleCenter, Ui.OnAccent);
            tt.fontStyle = FontStyle.Bold; Ui.Fill(tt.rectTransform);
            tag.sizeDelta = new Vector2(tt.preferredWidth + 24, 40);
            var track = Ui.Place(Ui.Rect(card, "Track"), 156, 92, 300, 16);
            var tk = Ui.Background(track, Palette.Track); tk.sprite = UiShapes.Rounded(8); tk.type = Image.Type.Sliced;
            var fill = Ui.Rect(track, "Fill");
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(max > 0 ? Mathf.Clamp01((float)a.Members.Count / max) : 0f, 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fi = Ui.Background(fill, GoldC); fi.sprite = UiShapes.Rounded(8); fi.type = Image.Type.Sliced;
            var mc = Ui.Label(Ui.Place(Ui.Rect(card, "Count"), 470, 80, 160, 40), T("ui.alliance.count", a.Members.Count, max), 24, TextAnchor.MiddleLeft, Palette.TextDim);
            Ui.Fill(mc.rectTransform);
            string id = a.Id;
            bool requested = a.Requests != null && a.Requests.Contains(Ctx.AccountId);
            bool can = canJoin && !requested && a.Members.Count < max;
            var join = can ? Ui.PrimaryButton(card, T(a.Open ? "ui.alliance.join" : "ui.alliance.apply"), () => Ctx.JoinAlliance(id, Loading.Wrap<AllianceResponse>(r => Reopen(r))), 84, 28)
                : Ui.SecondaryButton(card, T(requested ? "ui.alliance.requested" : "ui.alliance.join"), () => { }, 84, 26);
            var jr = (RectTransform)join.transform;
            jr.anchorMin = jr.anchorMax = jr.pivot = new Vector2(1f, 0.5f);
            jr.anchoredPosition = new Vector2(-22, 0);
            jr.sizeDelta = new Vector2(220, 84);
            if (!can) Ui.SetEnabled(join, false);
        }

        /// <summary>내 연합: 위 띠(문장 · 이름 · 연합원 막대) · 연합장이면 가입 방식 · 신청 · 연합원 칸(두 줄씩, 연합장 ★ · 나) · 탈퇴.</summary>
        private void MineView(RectTransform list, Alliance mine, int max)
        {
            bool leader = mine.LeaderAccountId == Ctx.AccountId;
            Hero(list, mine.Name, mine.Name, T(mine.Open ? "ui.alliance.modeOpen" : "ui.alliance.modeAsk") + (leader ? "  ·  " + T("ui.alliance.youLead") : ""),
                T("ui.alliance.count", mine.Members.Count, max), max > 0 ? (float)mine.Members.Count / max : 0f);
            if (leader)
            {
                var manage = Ui.Card(list, "Manage", 22, 10);
                var mh = Ui.Row(manage, "Mode", 72, 12);
                mh.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                mh.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                var ml = Ui.Label(mh, T(mine.Open ? "ui.alliance.openOn" : "ui.alliance.openOff"), 26);
                ml.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Size(ml, 72, -1, -1, 1);
                Ui.Size(Ui.SecondaryButton(mh, T(mine.Open ? "ui.alliance.close" : "ui.alliance.open"), () => Ctx.ManageAlliance(mine.Open ? AllianceActions.Close : AllianceActions.Open, null, Loading.Wrap<AllianceResponse>(r => Reopen(r))), 64, 24), 64, 320).flexibleWidth = 0;
                if (mine.Requests.Count > 0) Ui.Size(Ui.Label(manage, T("ui.alliance.requests", mine.Requests.Count), 26, TextAnchor.MiddleLeft, Palette.Seal), 44);
                foreach (var who in mine.Requests)
                {
                    string id = who;
                    var row = Ui.Row(manage, "Req" + id, 84, 12);
                    row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                    row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                    Crest(row, Short(id), 64);
                    var nl = Ui.Label(row, Short(id), 28); nl.fontStyle = FontStyle.Bold; Ui.Size(nl, 84, -1, -1, 1);
                    Ui.Size(Ui.PrimaryButton(row, T("ui.alliance.accept"), () => Ctx.ManageAlliance(AllianceActions.Accept, id, Loading.Wrap<AllianceResponse>(r => Reopen(r))), 68, 26), 68, 160).flexibleWidth = 0;
                    Ui.Size(Ui.SecondaryButton(row, T("ui.alliance.reject"), () => Ctx.ManageAlliance(AllianceActions.Reject, id, Loading.Wrap<AllianceResponse>(r => Reopen(r))), 68, 24), 68, 140).flexibleWidth = 0;
                }
            }
            Ui.SectionHeader(list, T("ui.alliance.members", mine.Members.Count));
            var grid = Ui.Rect(list, "Members");
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(505, 110); gl.spacing = new Vector2(20, 12);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 2;
            Ui.Size(grid, ((mine.Members.Count + 1) / 2) * 122);
            foreach (var who in mine.Members)
            {
                string id = who;
                bool isLeader = id == mine.LeaderAccountId, me = id == Ctx.AccountId;
                var cell = Ui.Rect(grid, "M_" + id);
                var cb = Ui.Background(cell, me ? Color.Lerp(Palette.Card, Green, 0.10f) : Palette.Card); cb.sprite = UiShapes.Rounded(14); cb.type = Image.Type.Sliced;
                var cr = Crest(cell, Short(id), 76);
                cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0f, 0.5f);
                cr.anchoredPosition = new Vector2(16, 0);
                var nm = Ui.Label(Ui.Place(Ui.Rect(cell, "Name"), 108, 14, 260, 46), Short(id), 28);
                nm.fontStyle = FontStyle.Bold; nm.horizontalOverflow = HorizontalWrapMode.Overflow; Ui.Fill(nm.rectTransform);
                var badge = Ui.Label(Ui.Place(Ui.Rect(cell, "Badge"), 108, 58, 260, 38), (isLeader ? Ui.Colored("★ " + T("ui.alliance.leader"), GoldC) + "  " : "") + (me ? T("ui.alliance.me") : ""), 22, TextAnchor.MiddleLeft, Palette.TextDim);
                Ui.Fill(badge.rectTransform);
                if (leader && !me)
                {
                    var kick = Ui.Button(cell, T("ui.alliance.kick"), () => Ctx.ManageAlliance(AllianceActions.Kick, id, Loading.Wrap<AllianceResponse>(r => Reopen(r))), 56, Palette.Danger, 22);
                    kick.GetComponentInChildren<Text>().color = Ui.OnAccent;
                    var kr = (RectTransform)kick.transform;
                    kr.anchorMin = kr.anchorMax = kr.pivot = new Vector2(1f, 0.5f);
                    kr.anchoredPosition = new Vector2(-14, 0); kr.sizeDelta = new Vector2(130, 56);
                }
            }
            var leaveRow = Ui.Row(list, "Leave", 72, 0);
            leaveRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
            leaveRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var leave = Ui.Button(leaveRow, T("ui.alliance.leave"), () => Ui.Confirm(Root, T("ui.alliance.leaveTitle"), T("ui.alliance.leaveBody", mine.Name), T("ui.alliance.leave"),
                () => Ctx.LeaveAlliance(Loading.Wrap<AllianceResponse>(r => Reopen(r))), (T("ui.common.cancel"), () => { })), 64, Palette.Danger, 24);
            leave.GetComponentInChildren<Text>().color = Ui.OnAccent;
            Ui.Size(leave, 64, 220).flexibleWidth = 0;
        }

        private string Short(string accountId) => Ctx.DisplayName(accountId);

        private void Reopen(AllianceResponse r)
        {
            if (Root == null) return;
            Toast.Show(r == null ? T("ui.hire.failed") : T("ui.alliance.result." + r.Reason), r == null || !r.Ok); // 결과는 토스트 (2026-11-20)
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
            if (TerritoryFlags.CorpsOf(ctx.State, gid) == null) return ctx.T("ui.terr.noUnit");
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

        /// <summary>장수 격자 칸: 초상 · 이름 · 병종 인원, 오른쪽 위 ✓, 못 보내면 흐리게 + 아래 까닭 띠. paint = 고름 표시만 다시.</summary>
        public static (RectTransform cell, System.Action paint) GeneralCell(GameContext ctx, RectTransform parent, string gid, string why, System.Func<bool> isOn)
        {
            var cell = Ui.Rect(parent, "G_" + gid);
            Ui.Size(cell, 236, -1, -1, 1);
            var bg = Ui.Background(cell, Palette.Card);
            bg.sprite = UiShapes.Rounded(14); bg.type = Image.Type.Sliced;
            var inner = Ui.Fill(Ui.Rect(cell, "Inner"));
            if (why != null) inner.gameObject.AddComponent<CanvasGroup>().alpha = 0.42f;
            var pic = Ui.Rect(inner, "Portrait");
            pic.anchorMin = pic.anchorMax = pic.pivot = new Vector2(0.5f, 1f);
            pic.sizeDelta = new Vector2(104, 104); pic.anchoredPosition = new Vector2(0f, -12f);
            new Portrait(pic, 104, true).Show(gid, ctx.GeneralName(gid), Palette.Ally);
            var g = ctx.State.FindGeneral(gid);
            var nm = Ui.Label(inner, ctx.GeneralName(gid) + "  " + Ui.Colored("Lv." + (g?.Level ?? 1), Palette.TextDim), 22, TextAnchor.MiddleCenter);
            nm.fontStyle = FontStyle.Bold; nm.raycastTarget = false;
            Place(nm.rectTransform, -122f, 32f);
            var gu = Game.Campaign.Roster.GeneralUnits.Of(ctx.State, gid);
            var pool = gu?.UnitId != null ? ctx.State.FindUnit(gu.UnitId) : null;
            string unitText = pool != null && gu.Troops > 0 ? FormationTabView.TroopName(ctx, pool.TroopType) + " " + Ui.Compact(gu.Troops, 1000) : ctx.T("ui.terr.noUnit");
            var ut = Ui.Label(inner, unitText == why ? "" : unitText, 20, TextAnchor.MiddleCenter, Palette.TextDim); // 까닭 띠와 같은 글은 한 번만
            ut.raycastTarget = false;
            Place(ut.rectTransform, -156f, 28f);
            if (why != null)
            {
                var band = Ui.Rect(cell, "Why");
                band.anchorMin = new Vector2(0f, 0f); band.anchorMax = new Vector2(1f, 0f); band.pivot = new Vector2(0.5f, 0f);
                band.sizeDelta = new Vector2(-12f, 38f); band.anchoredPosition = new Vector2(0f, 6f);
                var bb = Ui.Background(band, Palette.Bad);
                bb.sprite = UiShapes.Rounded(10); bb.type = Image.Type.Sliced; bb.raycastTarget = false;
                var bt = Ui.Label(band, why, 20, TextAnchor.MiddleCenter, Ui.OnAccent);
                bt.fontStyle = FontStyle.Bold; bt.raycastTarget = false;
                Ui.Fill(bt.rectTransform);
            }
            Image dot = null; Text mark = null;
            if (why == null)
            {
                var d = Ui.Rect(cell, "Check");
                d.anchorMin = d.anchorMax = d.pivot = new Vector2(1f, 1f);
                d.sizeDelta = new Vector2(46f, 46f); d.anchoredPosition = new Vector2(-8f, -8f);
                dot = Ui.Background(d, Palette.TextDim);
                dot.sprite = UiShapes.Circle; dot.raycastTarget = false;
                mark = Ui.Label(d, "", 30, TextAnchor.MiddleCenter, Color.white);
                mark.fontStyle = FontStyle.Bold; mark.raycastTarget = false;
                Ui.Fill(mark.rectTransform);
            }
            void Paint()
            {
                bool on = why == null && isOn();
                bg.color = on ? Palette.CellOn : Palette.Card;
                if (dot != null) { dot.color = on ? Palette.Good : new Color(Palette.TextDim.r, Palette.TextDim.g, Palette.TextDim.b, 0.35f); mark.text = on ? "✓" : ""; }
            }
            Paint();
            return (cell, Paint);
        }

        private static void Place(RectTransform rt, float y, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(6f, y - h); rt.offsetMax = new Vector2(-6f, y);
        }

        /// <summary>
        /// 군단 카드 세로 목록: [n군단 · 전용 지형 · 보낼 수 있음 n/m] / 장수 얼굴 줄 (못 가는 장수 흐리게 + 까닭). 빈 군단은 빼고.
        /// isSelected = 고른 카드 (초록 바탕), onPick(key, recolor) = 카드를 누름 (recolor = 모든 카드 고름 표시 다시).
        /// </summary>
        public static void Draw(GameContext ctx, RectTransform parent, IList<string> keys, System.Func<string, string> why, System.Func<string, bool> isSelected, System.Action<string, System.Action> onPick)
        {
            var cards = new List<(string key, Image bg)>();
            void Recolor() { foreach (var (k, b) in cards) b.color = isSelected(k) ? Palette.CellOn : Palette.Card; }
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
                cards.Add((key, bg));
                var v = Ui.Column(card, 6, 14);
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
            var (_, body, _, _) = Ui.TitledPage(Root, T("ui.siege.title"), null, infoGap: false);
            Ui.Column(body, 24, 40);
            Ui.Label(body, T("ui.siege.prep"), 34, TextAnchor.MiddleCenter);
            _count = Ui.Label(body, "", 120, TextAnchor.MiddleCenter, Palette.Seal);
            Ui.Size(_count, 200);
            Ui.Label(body, T("ui.siege.prepNote"), 24, TextAnchor.MiddleCenter, Palette.TextDim);
            Ui.Button(body, T("ui.siege.cancel"), Cancel, 96, fontSize: 30);
            Tick(0f);
        }

        public override bool OnBack() { Cancel(); return true; }

        private void Cancel()
        {
            if (_done) return;
            _done = true;
            Ctx.CancelSiege(_flagKey, Loading.Wrap<bool?>(_ =>
            {
                TerritoryTabView.Notice = T("ui.siege.cancelled");
                App.ShowMain("territory");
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
    /// 공격 준비 (2026-12-06 사용자 묶음, R-186): 적 깃발 카드 (공용, 수비 정보 "?") · 승패 조건 줄 · 아군 편성 [편성 ›] [용병 ›] · 군단 알약 · 출진판 (3×3, 맵 아래 절반) · 가져갈 곡식 · [관찰자 시점] [위임] [공격 개시].
    /// 출진판 = 고른 군단 편성의 사본: 군단 알약을 누르면 그 군단 편성을 다시 불러옴 (군단 편성은 안 바뀜). 칸을 누르면 공용 부대 판 (바꾸기 · 빼기 · ★ · 자리 옮기기).
    /// 파견 중 · 부상 · 포로 · 병력 없음은 흐리게 + 꼬리표, 출진 때 빠진다. 다른 군단 장수도 넣을 수 있다. 판은 전투 시작 · 군단 다시 누름까지 남는다.
    /// </summary>
    public sealed class TerritorySortieScreen : GameScreen
    {
        private readonly string _regionId;
        private readonly string _location;
        private readonly TerritoryDefense _defense;

        /// <param name="defense">주인의 수비 편성 (없으면 AI 수비군).</param>
        public TerritorySortieScreen(string regionId, string location, TerritoryDefense defense = null) { _regionId = regionId; _location = location; _defense = defense; }

        private string StepId => TerritoryBattles.StepIdOf(_regionId);

        // ---- 출진판 (앱이 켜져 있는 동안, 전투를 시작하거나 군단을 다시 누를 때까지) ----
        private static string _boardFor, _boardArmy, _moving;
        private static List<Game.Campaign.Roster.CorpsComposition> _board;
        private static readonly int[] CellOrder = { 1, 0, 2, 4, 3, 5, 7, 6, 8 };

        public override void Build()
        {
            var step = Ctx.Flow.LoadStep(StepId);
            var (header, body, footer) = Ui.PageLayout(Root, 130);
            TerritoryOwner fo = null;
            if (TerritoryTabView.Owners != null) TerritoryTabView.Owners.TryGetValue(_regionId, out fo);
            Ui.TitleBar(header, fo?.OwnerAccountId != null ? T("ui.sortie.siegeOf", Ctx.DisplayName(fo.OwnerAccountId)) : T(step.NameKey), () => App.ShowMain("territory"));
            bool flagBattle = FlagDefs.IsFlagKey(_regionId);
            if (_board == null || _boardFor != _regionId) { _boardFor = _regionId; _moving = null; LoadArmy(Ctx.State.ArmyFor(step.BattleType)); }

            var plan = Ctx.Flow.Prepare(Ctx.State, Request(false));
            // 1) 적 깃발 카드 (공용, 수비 정보 "?") + 승패 조건 줄
            if (flagBattle && fo != null) FlagViews.FlagCard(App, Root, body, fo, FlagViews.Kind.Enemy, null);
            FlagViews.RulesRow(Ctx, body, true);

            // 2) 아군 편성: 머리 줄 = 제목 + [편성 ›] [용병 ›] 작은 단추
            var ah = Ui.Row(body, "AlliesHead", 60, 10);
            ah.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            ah.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var at = Ui.Label(ah, T("ui.step.allies"), 30, TextAnchor.MiddleLeft);
            at.fontStyle = FontStyle.Bold;
            Ui.Size(at, 60, -1, -1, 1);
            Ui.Size(Ui.SecondaryButton(ah, T("ui.sortie.formation"), () => App.ShowMain("formation"), 52, 22), 52, 150).flexibleWidth = 0;
            if (Ctx.HiringAvailable) Ui.Size(Ui.SecondaryButton(ah, T("ui.sortie.mercenary"), () => App.ShowMain("hiring"), 52, 22), 52, 150).flexibleWidth = 0;
            // 군단 알약: 누르면 그 군단 편성을 출진판에 (다시 누르면 처음 값으로)
            var pills = new List<(string, string)>();
            foreach (var k in Ctx.State.ArmyKeys())
                if (Ctx.State.CompositionsFor(k).Count > 0) pills.Add((k ?? "", T("ui.army.no", Game.Campaign.CampaignState.ArmyNumber(k))));
            if (pills.Count > 0) Ui.MinorTabs(body, pills, _boardArmy ?? "", id => { Sfx.Play("click", 0.5f); _moving = null; LoadArmy(id == "" ? null : id); Redraw(); }, fill: false);

            // 3) 출진판: 머리 줄 (출진판 · 보낼 수 있음 n/max) + 맵 아래 절반 위 3×3
            int max = Game.Campaign.Roster.Army.Rank(Ctx.Defs, Ctx.State).Corps;
            int ready = 0;
            foreach (var c in _board) if (Why(c) == null) ready++;
            var bh = Ui.Row(body, "BoardHead", 48, 10);
            bh.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var bt = Ui.Label(bh, T("ui.sortie.board"), 28, TextAnchor.MiddleLeft);
            bt.fontStyle = FontStyle.Bold;
            Ui.Size(bt, 48, -1, -1, 1);
            var can = Ui.Label(bh, T("ui.terr.armyCanSend", System.Math.Min(ready, max), max), 24, TextAnchor.MiddleRight, ready > max ? Palette.Bad : Palette.TextDim);
            can.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Size(can, 48, can.preferredWidth + 6).flexibleWidth = 0;
            string mapId = flagBattle ? CrowdSorties.MapOf(Ctx.Territory?.Flags, fo) : step.Map;
            DrawBoard(body, mapId);
            Ui.Size(Ui.Label(body, _moving != null ? Ui.Colored(T("ui.defBoard.moveNow", Ctx.GeneralName(_moving)), Palette.Good) : T("ui.sortie.boardHint"), 21, TextAnchor.MiddleLeft, Palette.TextDim), 34);
            if (plan.Setup != null)
            {
                int corps = plan.Compositions?.Count ?? 0;
                var total = Ui.Label(body, T("ui.sortie.total", corps, SortiePrep.PlayerTroops(plan).ToString("N0")), 26, TextAnchor.MiddleRight);
                total.fontStyle = FontStyle.Bold;
                Ui.Size(total, 40);
            }
            if (_leftOut > 0) Ui.Label(body, Ui.Colored(T("ui.army.leftOut", _leftOut), Palette.TextDim), 22, TextAnchor.MiddleRight);
            if (_hired != null) Ui.Label(body, T("ui.merc.inSortie", _hired.Generals.Count), 22, TextAnchor.MiddleLeft, Palette.Good);
            // 반간 (R-99, hiring-v2.md 4장): 내 닉네임 장수가 반간을 알면, 이 깃발 주인의 용병이 섞여 있을 때만 낌새를 알린다
            var me = Ctx.State.FindGeneral(AvatarGeneral.GeneralId);
            if (_hired != null && _defense?.OwnerAccountId != null && me != null && me.LearnedSkills.Contains("counterIntrigue") && _hired.GeneralOwners.ContainsValue(_defense.OwnerAccountId))
                Ui.Label(body, Ui.Colored(T("ui.merc.hint"), Palette.Bad), 22);

            // 4) 가져갈 곡식
            var sortie = Ui.Card(body, "Sortie", 18, 6);
            SortiePrep.Info(Ctx, sortie, "ui.sortie.info.supply");
            {
                var sr = Ui.Row(sortie, "Supply", 52, 12);
                sr.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                sr.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                var sl = Ui.Label(sr, T("ui.sortie.supplyLabel"), 24, TextAnchor.MiddleLeft, Palette.TextDim);
                sl.horizontalOverflow = HorizontalWrapMode.Overflow;
                Ui.Size(sl, 52, sl.preferredWidth + 4).flexibleWidth = 0;
                Icons.Value(Ctx, sr, ResourceIds.Supply, Ui.Compact(plan.SupplyTaken, 1000) + Ui.Colored(" / " + Ui.Compact(Ctx.Resource(ResourceIds.Supply), 1000), Palette.TextDim), 40, 30);
            }

            // 관찰자 시점 (2026-12-03 사용자): 위임처럼 맡기고 전장 전체 보기로 시작
            var observe = Ui.Button(footer, T("ui.sortie.observe"), () => Sortie(step, true, true), 100, fontSize: 26);
            Ui.Size(observe, width: 240);
            var delegated = Ui.Button(footer, T("ui.sortie.delegate"), () => Sortie(step, true), 100);
            Ui.Size(delegated, width: 240);
            var direct = Ui.PrimaryButton(footer, T("ui.sortie.attack"), () => Sortie(step, false), 100);
            Ui.Size(direct, flexibleWidth: 1);
            // 못 누르면 흐리게 (까닭은 누를 때 토스트, 2026-12-06: 큰 빨간 오류 판은 뺌)
            bool ok = plan.Ok && Ctx.OnlineEnabled;
            Ui.SetPrimaryEnabled(direct, ok);
            Ui.SetEnabled(delegated, ok);
            Ui.SetEnabled(observe, ok);
            if (!Ctx.OnlineEnabled) Ui.Label(body, Ui.Colored(T("ui.sortie.needOnline"), Palette.Bad), Ui.FontSmall, TextAnchor.MiddleCenter);
            else if (!plan.Ok) Ui.Label(body, Ui.Colored(plan.Errors.Count > 0 ? plan.Errors[0] : T("ui.sortie.cannotStart"), Palette.Bad), Ui.FontSmall, TextAnchor.MiddleCenter);
        }

        private void Redraw() => App.Show(new TerritorySortieScreen(_regionId, _location, _defense));

        /// <summary>그 군단 편성을 출진판에 사본으로 (칸 없는 부대는 앞줄 가운데부터 빈 칸, 총대장 하나).</summary>
        private void LoadArmy(string key)
        {
            _boardArmy = key ?? "";
            _board = new List<Game.Campaign.Roster.CorpsComposition>();
            var used = new HashSet<int>();
            var later = new List<Game.Campaign.Roster.CorpsComposition>();
            foreach (var c in Ctx.State.CompositionsFor(key))
            {
                var copy = Copy(c);
                if (copy.BoardRow.HasValue && copy.BoardCol.HasValue && copy.BoardRow >= 0 && copy.BoardRow <= 2 && copy.BoardCol >= 0 && copy.BoardCol <= 2 && used.Add(copy.BoardRow.Value * 3 + copy.BoardCol.Value)) _board.Add(copy);
                else later.Add(copy);
            }
            foreach (var c in later)
            {
                int cell = -1;
                foreach (int k in CellOrder) if (!used.Contains(k)) { cell = k; break; }
                if (cell < 0) break;
                used.Add(cell); c.BoardRow = cell / 3; c.BoardCol = cell % 3;
                _board.Add(c);
            }
            if (_board.Count > 0 && !_board.Exists(x => x.Commander)) _board[0].Commander = true;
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
            var on = TerritoryTabView.Owners != null ? TerritoryFlags.GeneralsOnFlags(TerritoryTabView.Owners, Ctx.AccountId) : new HashSet<string>();
            if (on.Contains(c.GeneralId)) return T("ui.terr.busyShort");
            var g = Ctx.State.FindGeneral(c.GeneralId);
            if (g == null) return T("ui.terr.cantDeploy");
            if (!Game.Campaign.Roster.GeneralStatus.CanDeploy(g.Status)) return T(g.Status == Game.Campaign.Roster.GeneralStatus.Captured ? "ui.terr.captured" : "ui.terr.injured");
            long troops = 0;
            foreach (var p in c.Picks) troops += p.Troops;
            if (troops <= 0) return T("ui.sortie.noTroops");
            return null;
        }

        /// <summary>
        /// 출진판 그림: 깃발 맵의 아래 절반 (공격 쪽, 위 = 적 깃발 쪽 = 앞) 위에 3×3 칸 (실제 시작 자리). 부대 칸 = 초상 · 이름 · 인원 (못 나가면 흐리게 + 꼬리표).
        /// 칸을 누르면 부대 판, 빈 칸 = 장수 넣기, 옮기는 중이면 그 칸으로 (장수가 있으면 맞바꿈).
        /// </summary>
        private void DrawBoard(RectTransform body, string mapId)
        {
            var specs = new List<CrowdUnitSpec>();
            foreach (var c in _board) specs.Add(FlagField.SpecOf(Ctx, c, c.BoardRow ?? 0, c.BoardCol ?? 1));
            var f = FlagField.Of(Ctx, mapId, null, specs);
            float w = GameApp.ReferenceWidth - 72f;
            var holder = Ui.Rect(body, "BoardHolder");
            var fb = FieldBox.Make(holder, f, w, 0f, 0.5f, "Board");
            Ui.Size(holder, fb.Height, w);
            var le = fb.Box.GetComponent<LayoutElement>(); if (le != null) le.ignoreLayout = true;
            var br = fb.Box; br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 1f); br.sizeDelta = new Vector2(w, fb.Height); br.anchoredPosition = Vector2.zero;
            var shade = Ui.Background(Ui.Fill(Ui.Rect(fb.Box, "Shade")), new Color(0f, 0f, 0f, 0.18f)); shade.raycastTarget = false;
            var (pw, ph) = f.Pitch(CrowdBattle.Ally);
            float sx = w / (float)f.W.ToDisplayDouble();
            float cw = Mathf.Clamp((float)pw.ToDisplayDouble() * sx * 0.94f, 150f, 300f), chh = Mathf.Clamp((float)ph.ToDisplayDouble() * sx * 0.94f, 96f, 150f);
            var pos = new Vector2[9];
            for (int i = 0; i < 9; i++)
            {
                var p = fb.Pos(f.Cell(CrowdBattle.Ally, i / 3, i % 3));
                pos[i] = new Vector2(Mathf.Clamp(p.x, cw / 2f, w - cw / 2f), Mathf.Clamp(p.y, chh / 2f + 4f, fb.Height - chh / 2f - 44f));
            }
            for (int i = 0; i < 9; i++)
            {
                int row = i / 3, col = i % 3;
                var c = _board.Find(x => x.BoardRow == row && x.BoardCol == col);
                var cell = fb.At(pos[i], new Vector2(cw, chh), "Cell" + row + col);
                string why = c == null ? null : Why(c);
                bool moving = c != null && c.GeneralId == _moving;
                var bg = Ui.Background(cell, c != null ? new Color(Palette.PictureBack.r, Palette.PictureBack.g, Palette.PictureBack.b, 0.95f) : new Color(1f, 1f, 1f, 0.18f));
                bg.sprite = UiShapes.Rounded(14); bg.type = Image.Type.Sliced; bg.raycastTarget = false;
                var ring = Ui.Fill(Ui.Rect(cell, "Ring")).gameObject.AddComponent<Image>();
                ring.sprite = UiKit.Ring(14, moving || (c != null && c.Commander) ? 5 : 2); ring.type = Image.Type.Sliced; ring.fillCenter = false; ring.raycastTarget = false;
                ring.color = moving ? Palette.Good : c != null && c.Commander ? new Color(0.85f, 0.66f, 0.2f) : c != null ? new Color(0.16f, 0.13f, 0.10f, 0.9f) : new Color(1f, 1f, 1f, 0.6f);
                if (c == null)
                {
                    var l = Ui.Label(cell, "+", 44, TextAnchor.MiddleCenter, Color.white); l.raycastTarget = false; Ui.Fill(l.rectTransform);
                    continue;
                }
                var inner = Ui.Fill(Ui.Rect(cell, "Inner"));
                if (why != null) inner.gameObject.AddComponent<CanvasGroup>().alpha = 0.42f; // 파견 중 · 부상 · 병력 없음 = 흐리게
                float pic = Mathf.Min(chh - 16f, cw * 0.40f);
                var pr = Ui.Rect(inner, "Pic");
                pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0f, 0.5f); pr.sizeDelta = new Vector2(pic, pic); pr.anchoredPosition = new Vector2(8f, 0f);
                new Portrait(pr, pic, true).Show(c.GeneralId, Ctx.GeneralName(c.GeneralId), Palette.Ally);
                var nm = Ui.Label(inner, (c.Commander ? "★ " : "") + Ctx.GeneralName(c.GeneralId), 21, TextAnchor.UpperLeft, new Color(0.16f, 0.12f, 0.08f));
                nm.fontStyle = FontStyle.Bold; nm.raycastTarget = false; nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                nm.rectTransform.anchorMin = new Vector2(0f, 0.5f); nm.rectTransform.anchorMax = Vector2.one;
                nm.rectTransform.offsetMin = new Vector2(pic + 14f, 0f); nm.rectTransform.offsetMax = new Vector2(-4f, -8f);
                long troops = 0; foreach (var p in c.Picks) troops += p.Troops;
                var tr = Ui.Label(inner, Ui.Compact(troops, 1000), 20, TextAnchor.LowerLeft, new Color(0.30f, 0.25f, 0.18f));
                tr.raycastTarget = false;
                tr.rectTransform.anchorMin = Vector2.zero; tr.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                tr.rectTransform.offsetMin = new Vector2(pic + 14f, 8f); tr.rectTransform.offsetMax = new Vector2(-4f, 0f);
                if (why != null) // 꼬리표 (흐리지 않게 칸 위에)
                {
                    var tag = FlagViews.Chip(cell, why, Palette.Danger, 32, 18);
                    var tle = tag.GetComponent<LayoutElement>(); if (tle != null) tle.ignoreLayout = true;
                    tag.anchorMin = tag.anchorMax = tag.pivot = new Vector2(1f, 0f);
                    tag.sizeDelta = new Vector2(tag.GetComponentInChildren<Text>().preferredWidth + 24f, 32f); tag.anchoredPosition = new Vector2(-6f, 6f);
                }
            }
            // 위 = 적 깃발 쪽 (앞)
            var pill = FlagViews.Chip(fb.Box, T("ui.sortie.enemySide"), new Color(FlagViews.EnemyRed.r, FlagViews.EnemyRed.g, FlagViews.EnemyRed.b, 0.9f), 34, 18);
            var ple = pill.GetComponent<LayoutElement>(); if (ple != null) ple.ignoreLayout = true;
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0.5f, 1f);
            pill.sizeDelta = new Vector2(pill.GetComponentInChildren<Text>().preferredWidth + 28f, 34f); pill.anchoredPosition = new Vector2(0f, -6f);
            fb.OnTap(local =>
            {
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < 9; i++) { float d = Vector2.Distance(pos[i], local); if (d < bd) { bd = d; best = i; } }
                if (best < 0 || bd > Mathf.Max(cw, chh)) { if (_moving != null) { _moving = null; Redraw(); } return; }
                Sfx.Play("click", 0.5f);
                int row = best / 3, col = best % 3;
                var c = _board.Find(x => x.BoardRow == row && x.BoardCol == col);
                if (_moving != null)
                {
                    var me = _board.Find(x => x.GeneralId == _moving);
                    _moving = null;
                    if (me != null && me != c)
                    {
                        if (c != null) { c.BoardRow = me.BoardRow; c.BoardCol = me.BoardCol; } // 장수가 있으면 맞바꿈
                        me.BoardRow = row; me.BoardCol = col;
                    }
                    Redraw();
                    return;
                }
                if (c != null) CellSheet(c);
                else
                {
                    var items = Candidates(gid => { var n = Fresh(gid); n.BoardRow = row; n.BoardCol = col; if (_board.Count == 0) n.Commander = true; _board.Add(n); Redraw(); }, null);
                    if (!items.Exists(x => x.Item3)) { Toast.Show(T("ui.formation.noFreeGeneral"), bad: true); return; } // 고르기 판은 편성 가능만 보임
                    GeneralPicker.Open(Ctx, Root, T("ui.army.pickTitle", T("ui.board.spot." + row + col)), items); // 공용 장수 고르기 판 (같은 카드)
                }
            });
        }

        /// <summary>그 장수의 출진판 부대 (그 장수가 든 군단 편성의 사본, 없으면 자기 부대).</summary>
        private Game.Campaign.Roster.CorpsComposition Fresh(string gid)
        {
            var src = TerritoryFlags.CorpsOf(Ctx.State, gid);
            var n = src != null ? Copy(src) : new Game.Campaign.Roster.CorpsComposition { GeneralId = gid };
            n.Commander = false;
            return n;
        }

        /// <summary>넣을 수 있는 장수 (판에 없는 내 장수 모두 — 다른 군단 장수도 빌림). 못 나가는 장수는 까닭과 함께 흐리게.</summary>
        private List<(string, string, bool, System.Action)> Candidates(System.Action<string> pick, Game.Campaign.Roster.CorpsComposition replacing)
        {
            int max = Game.Campaign.Roster.Army.Rank(Ctx.Defs, Ctx.State).Corps;
            int ready = 0;
            foreach (var c in _board) if (c != replacing && Why(c) == null) ready++;
            var items = new List<(string, string, bool, System.Action)>();
            foreach (var gs in Game.Flow.GeneralRoster.MineFirst(Ctx.State.Generals))
            {
                string gid = gs.GeneralId;
                if (_board.Exists(x => x.GeneralId == gid)) continue;
                var n = Fresh(gid);
                string why = Why(n);
                long troops = 0; string tt = null;
                foreach (var p in n.Picks) { troops += p.Troops; if (tt == null) tt = Ctx.State.FindUnit(p.UnitId)?.TroopType; }
                string sub = why ?? (tt != null ? FormationTabView.TroopName(Ctx, tt) + " " + Ui.Compact(troops, 1000) : "");
                items.Add((gid, why, why == null, () =>
                {
                    if (ready >= max) { Toast.Show(T("ui.sortie.boardMax", max), bad: true); return; }
                    pick(gid);
                }));
            }
            return items;
        }

        /// <summary>출진판 칸 부대 판 (공용): 장수 바꾸기 · ★ 총대장 · 빼기 · 자리 옮기기. 군단 편성은 안 바뀜.</summary>
        private void CellSheet(Game.Campaign.Roster.CorpsComposition c)
        {
            CorpsSheet.Open(Ctx, Root, new CorpsSheetSpec
            {
                Title = T("ui.sortie.boardSpot", T("ui.board.spot." + c.BoardRow + c.BoardCol)),
                GeneralId = c.GeneralId,
                Tag = Why(c),
                Commander = c.Commander,
                OnCommander = () => { foreach (var x in _board) x.Commander = x == c; Redraw(); },
                ChangeItems = () => Candidates(gid =>
                {
                    var n = Fresh(gid); n.BoardRow = c.BoardRow; n.BoardCol = c.BoardCol; n.Commander = c.Commander;
                    _board[_board.IndexOf(c)] = n;
                    Redraw();
                }, c),
                OnRemove = () =>
                {
                    _board.Remove(c);
                    if (c.Commander && _board.Count > 0) _board[0].Commander = true;
                    Redraw();
                },
                Side = (T("ui.defBoard.move"), () => { _moving = c.GeneralId; Redraw(); }),
                Height = 560f,
                OnChanged = () =>
                {
                    // 카드에서 부대를 바꾸거나 치료함 (R-189): 출진판 사본을 그 장수 군단으로 새로
                    int at = _board.IndexOf(c);
                    if (at >= 0) { var n = Fresh(c.GeneralId); n.BoardRow = c.BoardRow; n.BoardCol = c.BoardCol; n.Commander = c.Commander; _board[at] = n; }
                    Redraw();
                },
            }, c);
        }

        private HiredForces _hired;
        private List<Game.Campaign.Roster.CorpsComposition> _comps;
        /// <summary>출진판에서 빠지는 부대 수 (파견 중 · 부상 · 포로 · 병력 없음).</summary>
        private int _leftOut;

        /// <summary>
        /// 보낼 편성: 출진판에서 못 나가는 부대(파견 중 R-175 · 부상 · 포로 · 병력 없음)를 뺀 것, 앞줄부터 (계급 군단 수까지 — ForSortie).
        /// 예전엔 부상 장수 · 병력 0 장수가 있으면 오류로 [위임] · [공격 개시]가 막혔음 (2026-12-06 사용자 "그 장수 빼고 하면 되지").
        /// </summary>
        private List<Game.Campaign.Roster.CorpsComposition> BoardComps()
        {
            var list = new List<Game.Campaign.Roster.CorpsComposition>();
            _leftOut = 0;
            var sorted = new List<Game.Campaign.Roster.CorpsComposition>(_board ?? new List<Game.Campaign.Roster.CorpsComposition>());
            sorted.Sort((a, b) => ((a.BoardRow ?? 0) * 3 + (a.BoardCol ?? 1)).CompareTo((b.BoardRow ?? 0) * 3 + (b.BoardCol ?? 1)));
            foreach (var c in sorted) { if (Why(c) != null) _leftOut++; else list.Add(Copy(c)); }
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
            var (comps, hired) = Ctx.HiresFor(StepId).Build(Ctx.State, step.BattleType, Ctx.AccountId, out _, BoardComps());
            _hired = hired; _comps = comps;
            return new SortieRequest { StepId = StepId, Seed = Ctx.NewSeed(), Delegate = delegate_, Location = _location, Defense = _defense, Hired = _hired, Compositions = _comps };
        }

        /// <param name="observe">관찰자 시점: 위임 + 전체 보기로 시작.</param>
        private void Sortie(StepDef step, bool delegate_, bool observe = false)
        {
            _observe = observe;
            Ctx.Flow.Tick(Ctx.State); // 출진 시각 기준 시간 경과 (서버도 같은 시각으로 맞춘다, R-61)
            var plan = Ctx.Flow.Prepare(Ctx.State, Request(delegate_));
            if (!Ctx.Flow.Confirm(Ctx.State, plan))
            {
                // 예전엔 아무 말 없이 같은 화면을 다시 그려 "눌러도 안 된다"로 보였음 → 까닭을 토스트로
                string why = plan.Errors.Count > 0 ? plan.Errors[0] : T("ui.sortie.notEnough");
                Toast.Show(why, true);
                Redraw();
                return;
            }
            _board = null; // 출진판은 전투를 시작하면 끝 (다음 공격은 군단 편성부터)
            FlagBattle(plan); // 공성전 = 병사 단위 전투 (R-163)
        }

        /// <summary>
        /// 깃발전 (R-163 · R-166): 전장 = 깃발의 맵, 수비 = 주인의 수비판. 끝나면 결과 반영 (병력 손실 · 경험) + 명령 기록을 올려 서버가 확인.
        /// </summary>
        private bool _observe;

        private void FlagBattle(SortiePlan plan)
        {
            TerritoryOwner flag = null;
            if (TerritoryTabView.Owners != null) TerritoryTabView.Owners.TryGetValue(_regionId, out flag);
            var screen = CrowdSortie.Start(App, plan, CrowdSorties.MapOf(Ctx.Territory?.Flags, flag));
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
