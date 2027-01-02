using System;
using System.Collections.Generic;
using System.Globalization;
using Game.Campaign;
using Game.Data.Defs;
using Game.Foundation;
using Game.Foundation.Geo;
using Game.Foundation.Random;
using Game.Online;
using Game.Territory;
using Newtonsoft.Json.Linq;

namespace Game.Flow
{
    /// <summary>지도에 선 떠돌이 부대 하나 (R-218).</summary>
    public sealed class Band
    {
        /// <summary>"band:기간,구역 위도,구역 경도" — 이것만으로 진형 · 맵 · 자리가 정해진다.</summary>
        public string Key { get; internal set; }
        public GeoPoint Cell { get; internal set; }
        public string Formation { get; internal set; }
        public string TroopType { get; internal set; }
        public BandTier Tier { get; internal set; }
        public string MapId { get; internal set; }
        public long RadiusM { get; internal set; }
        /// <summary>머무는 시간 (시작은 들고 끝은 안 듦).</summary>
        public long StartsAt { get; internal set; }
        public long EndsAt { get; internal set; }
    }

    /// <summary>
    /// 떠돌이 부대 (R-218, territory-v2.md 2.7, 2027-01-03 사용자): 지도에 잠깐 머무는 적 부대. 한 진형으로 서 있고, 깃발처럼 공격해 이기면 그 진형을 배운다.
    /// 구역 · 기간으로 정해지는 난수라 저장하지 않고, 기기 · 서버 · 모든 유저가 같은 자리를 본다. 땅은 차지할 수 없고 유저마다 따로 싸운다.
    /// 이기면 내 지도에서만 사라지고, 지면 깃발 보호 시간만큼 뒤에 다시 (세이브 BandWaits).
    /// </summary>
    public static class Bands
    {
        public const string KeyPrefix = "band:";
        /// <summary>물을 피해 자리를 다시 고르는 횟수. 다 물이면 그 구역은 이번에 없음.</summary>
        private const int PlaceTries = 12;

        public static bool IsKey(string key) => key != null && key.StartsWith(KeyPrefix, StringComparison.Ordinal);
        /// <summary>떠돌이 부대 전투인가 (스텝 id).</summary>
        public static bool IsStep(string stepId) => TerritoryBattles.IsTerritoryStep(stepId) && IsKey(TerritoryBattles.RegionOf(stepId));

        private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);
        private static long Mod(long a, long b) => a - FloorDiv(a, b) * b;

        private static string KeyOf(long period, long a, long b) =>
            KeyPrefix + period.ToString(CultureInfo.InvariantCulture) + "," + a.ToString(CultureInfo.InvariantCulture) + "," + b.ToString(CultureInfo.InvariantCulture);

        private static bool TryParse(string key, out long period, out long a, out long b)
        {
            period = a = b = 0;
            if (!IsKey(key)) return false;
            var parts = key.Substring(KeyPrefix.Length).Split(',');
            const NumberStyles sign = NumberStyles.AllowLeadingSign;
            var inv = CultureInfo.InvariantCulture;
            return parts.Length == 3 && long.TryParse(parts[0], sign, inv, out period) && long.TryParse(parts[1], sign, inv, out a) && long.TryParse(parts[2], sign, inv, out b)
                && Math.Abs(period) < 1_000_000 && Math.Abs(a) < 1_000_000 && Math.Abs(b) < 1_000_000
                && KeyOf(period, a, b) == key; // "01" 같은 다른 표기로 이긴 기록을 비키지 못하게
        }

        /// <summary>키 글자로 정해지는 난수 (FNV-1a — 기기 · 서버에서 같은 값).</summary>
        private static SeededRandom Rng(string key)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                foreach (char c in key) { h ^= c; h *= 1099511628211UL; }
                return new SeededRandom(h);
            }
        }

        /// <summary>그 키의 부대 (없으면 null). place = 자리까지 (지도 자료를 읽어 물을 피한다). 머무는 시간은 <see cref="Find"/>가 채운다.</summary>
        private static Band Make(TerritoryDefs territory, string key, bool place)
        {
            var bd = territory?.Bands;
            if (bd == null || !TryParse(key, out _, out long a, out long b)) return null;
            var rng = Rng(key);
            if (!rng.Chance(bd.Chance)) return null;
            int roll = rng.NextInt(bd.TotalWeight);
            BandTier tier = bd.Tiers[0];
            foreach (var t in bd.Tiers) { if (roll < t.Weight) { tier = t; break; } roll -= t.Weight; }
            var form = tier.Formations[rng.NextInt(tier.Formations.Count)];
            var band = new Band { Key = key, Tier = tier, Formation = form.Id, TroopType = form.TroopType, MapId = bd.Maps[rng.NextInt(bd.Maps.Count)], RadiusM = bd.RadiusM };
            if (!place) return band;
            for (int i = 0; i < PlaceTries; i++)
            {
                var p = territory.Flags.CellOf(new GeoPoint(a * bd.AreaLatE6 + rng.NextInt((int)bd.AreaLatE6), b * bd.AreaLonE6 + rng.NextInt((int)bd.AreaLonE6)));
                if (!p.IsValid || !territory.Flags.IsDryLand(p)) continue;
                band.Cell = p;
                return band;
            }
            return null;
        }

        /// <summary>구역마다 바뀌는 날이 다르다: 하루에 구역의 1/stayDays씩.</summary>
        private static long Shift(BandDefs bd, long a, long b) => Mod(a + b, bd.StayDays);

        private static void SetTimes(DefinitionSet defs, BandDefs bd, Band band, long period, long a, long b)
        {
            long first = period * bd.StayDays - Shift(bd, a, b);
            band.StartsAt = first * GameDay.SecondsPerDay - GameDay.OffsetSeconds(defs);
            band.EndsAt = band.StartsAt + bd.StayDays * GameDay.SecondsPerDay;
        }

        /// <summary>키 → 부대 (시각과 상관없이, 그런 부대가 없으면 null).</summary>
        public static Band Find(DefinitionSet defs, TerritoryDefs territory, string key)
        {
            var band = Make(territory, key, true);
            if (band == null || !TryParse(key, out long period, out long a, out long b)) return null;
            SetTimes(defs, territory.Bands, band, period, a, b);
            return band;
        }

        /// <summary>그 점 둘레 radiusM 안에 지금 선 부대들 (원이 걸치면 포함). state가 있으면 이미 이긴 부대는 뺀다.</summary>
        public static List<Band> Around(DefinitionSet defs, TerritoryDefs territory, CampaignState state, GeoPoint center, long radiusM, long now)
        {
            var list = new List<Band>();
            var bd = territory?.Bands;
            if (bd == null) return list;
            long reach = radiusM + bd.RadiusM, day = GameDay.Of(defs, now);
            long dLat = reach * GeoPoint.Scale / territory.Flags.MetersPerDegreeLat, dLon = reach * GeoPoint.Scale / territory.Flags.MetersPerDegreeLon;
            for (long a = FloorDiv(center.LatE6 - dLat, bd.AreaLatE6); a <= FloorDiv(center.LatE6 + dLat, bd.AreaLatE6); a++)
                for (long b = FloorDiv(center.LonE6 - dLon, bd.AreaLonE6); b <= FloorDiv(center.LonE6 + dLon, bd.AreaLonE6); b++)
                {
                    long period = FloorDiv(day + Shift(bd, a, b), bd.StayDays);
                    var band = Make(territory, KeyOf(period, a, b), true);
                    if (band == null || !territory.Flags.Within(center, band.Cell, reach)) continue;
                    SetTimes(defs, bd, band, period, a, b);
                    if (!Beaten(state, band)) list.Add(band);
                }
            return list;
        }

        /// <summary>이미 이긴 부대인가 (내 지도에서만 사라짐).</summary>
        public static bool Beaten(CampaignState state, Band band) =>
            state != null && band != null && state.BandWaits.TryGetValue(band.Key, out var until) && until >= band.EndsAt;

        /// <summary>진 뒤 다시 공격할 수 있는 시각 (기다리는 중이 아니면 0).</summary>
        public static long WaitUntil(CampaignState state, string key, long now) =>
            state != null && key != null && state.BandWaits.TryGetValue(key, out var until) && until > now ? until : 0;

        /// <summary>출진 검사 (기기 · 서버 같은 코드, 출진 시각 now): 지금 서 있고, 이기지 않았고, 진 뒤 기다리는 중이 아니어야. 되면 null, 아니면 까닭.</summary>
        public static string Check(DefinitionSet defs, TerritoryDefs territory, CampaignState state, string key, long now)
        {
            var band = Find(defs, territory, key);
            if (band == null || now < band.StartsAt || now >= band.EndsAt) return Why.Of("band.gone");
            if (Beaten(state, band)) return Why.Of("band.beaten");
            return WaitUntil(state, key, now) > 0 ? Why.Of("band.wait") : null;
        }

        /// <summary>깃발과 같은 공격 규칙 (R-172): 그 원이 내 깃발 원 하나와 겹쳐야. 되면 null, 아니면 까닭.</summary>
        public static string CheckReach(TerritoryDefs territory, string accountId, IReadOnlyDictionary<string, TerritoryOwner> owners, string key)
        {
            var band = Make(territory, key, true);
            if (band == null) return Why.Of("band.gone");
            return TerritoryFlags.OverlapsMine(territory.Flags, owners, accountId, band.Cell, band.RadiusM) ? null : Why.Of("band.noOverlap");
        }

        /// <summary>화면 · 전장이 깃발과 같은 것을 쓰게 (주인 없는 깃발 모양). 장부에는 없다.</summary>
        public static TerritoryOwner AsFlag(Band band) =>
            band == null ? null : new TerritoryOwner { RegionId = band.Key, RadiusM = band.RadiusM, MapId = band.MapId, SinceUnixSeconds = band.StartsAt, CollectedUnixSeconds = band.StartsAt };

        /// <summary>그 부대의 전장 맵 (없으면 null). 장부가 아니라 키에서 정해진다.</summary>
        public static string MapOf(TerritoryDefs territory, string key) => Make(territory, key, false)?.MapId;
        /// <summary>그 부대의 진형 (없으면 null).</summary>
        public static string FormationOf(TerritoryDefs territory, string key) => Make(territory, key, false)?.Formation;

        /// <summary>전투 스텝: 깃발 공성전 틀 (flags.json battle)에 적만 바꾼 것 — 모든 부대가 배울 진형으로 선다. 군량 없음 (이겨도 곡식은 없다).</summary>
        public static StepDef StepFor(TerritoryDefs territory, string key)
        {
            var band = Make(territory, key, false);
            if (band == null) return null;
            var o = (JObject)territory.Flags.Battle.DeepClone();
            o["id"] = TerritoryBattles.StepIdOf(key);
            o["kind"] = StepDef.TerritoryKind;
            o["nameKey"] = "ui.band.name";
            o["rewards"] = new JObject { ["exp"] = band.Tier.Exp };
            var enemy = new JArray();
            for (int i = 0; i < band.Tier.Corps; i++)
            {
                var c = new JObject
                {
                    ["id"] = "band_" + (i + 1).ToString(CultureInfo.InvariantCulture),
                    ["general"] = band.Tier.Generals[i],
                    ["formation"] = band.Formation,
                    ["ai"] = "defensive",
                    ["units"] = new JArray { new JObject { ["slot"] = "vanguard", ["troopType"] = band.TroopType, ["troops"] = band.Tier.Troops } },
                };
                if (i == 0) c["role"] = "commander";
                enemy.Add(c);
            }
            o["enemy"] = enemy;
            return StepDef.From(o);
        }

        /// <summary>
        /// 전투 결과: 이기면 그 진형을 배우고(이미 알면 경험치만) 내 지도에서 사라진다, 지면 깃발 보호 시간 뒤에 다시. 새로 배운 진형 id, 없으면 null.
        /// </summary>
        public static string Settle(DefinitionSet defs, TerritoryDefs territory, CampaignState state, string key, bool won, long now)
        {
            var band = Find(defs, territory, key);
            if (band == null || state == null) return null;
            // 지난 기록은 지운다
            var old = new List<string>();
            foreach (var kv in state.BandWaits) if (kv.Value <= now) old.Add(kv.Key);
            foreach (var k in old) state.BandWaits.Remove(k);
            // 이긴 기록 = 떠나는 시각까지. 진 기록은 그보다 1초 앞까지만 (이긴 것으로 보이지 않게)
            state.BandWaits[key] = won ? band.EndsAt : Math.Min(now + territory.Flags.ProtectSeconds, band.EndsAt - 1);
            if (!won || state.LearnedFormations.Contains(band.Formation)) return null;
            state.LearnedFormations.Add(band.Formation);
            return band.Formation;
        }
    }
}
