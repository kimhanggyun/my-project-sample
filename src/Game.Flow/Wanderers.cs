using System;
using System.Collections.Generic;
using System.Globalization;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Campaign.Troops;
using Game.Data.Defs;
using Game.Economy;
using Game.Foundation.Math;
using Game.Foundation.Random;
using Game.Online;

namespace Game.Flow
{
    /// <summary>
    /// 떠돌이 용병 (R-212, hiring-v2.md 7장): 유저가 등록하지 않아도 늘 몇 명은 고용할 수 있게, 계정마다 하루 몇 명이 온다.
    /// 저장하지 않는다 — 등록 id에 날 · 차례 · 레벨이 들어 있어 기기 안 가짜 서버 · 참고 서버가 같은 것을 다시 만든다 (검증 때도).
    /// 값은 엽전만 (추천 가격), 등록자가 없으므로 보상 우편 · 이력 · 배신이 없다. 대기 시간 · 하루 고용 수는 유저 용병과 같다.
    /// </summary>
    public static class Wanderers
    {
        public const string IdPrefix = "wander.";
        /// <summary>등록자 자리에 들어가는 이름 (계정이 아님).</summary>
        public const string Account = "wanderer";

        public static bool IsWanderer(string listingId) => listingId != null && listingId.StartsWith(IdPrefix, StringComparison.Ordinal);

        /// <summary>오늘 온 떠돌이 용병들.</summary>
        public static List<HireListing> Today(DefinitionSet defs, CampaignState state, string accountId, long now)
        {
            var list = new List<HireListing>();
            var w = defs.Wanderers;
            if (!w.Enabled || state == null) return list;
            long day = GameDay.Of(defs, now);
            int mine = LevelOf(state), count = CountOn(w, accountId, day);
            for (int i = 0; i < count; i++)
            {
                var rng = Rng(accountId, day, i);
                int level = Math.Max(1, Math.Min(defs.Levels.MaxLevel, mine + rng.NextInt(-w.LevelSpread, w.LevelSpread + 1)));
                list.Add(Make(defs, accountId, day, i, level));
            }
            return list;
        }

        /// <summary>
        /// 등록 id → 그 용병 (없거나 지난 것이면 null). 어제 온 용병도 받는다 (자정 앞에 시작한 전투).
        /// 레벨은 id에 적힌 것: 목록을 본 뒤 내 레벨이 올라도 같은 용병이다. 내 레벨 + 폭보다 높게 적은 id는 받지 않는다.
        /// </summary>
        public static HireListing Find(DefinitionSet defs, CampaignState state, string accountId, string listingId, long now)
        {
            var w = defs.Wanderers;
            if (!w.Enabled || state == null || !IsWanderer(listingId)) return null;
            var parts = listingId.Substring(IdPrefix.Length).Split('.');
            if (parts.Length != 3 || !Num(parts[0], out long day) || !Num(parts[1], out long index) || !Num(parts[2], out long level)) return null;
            long today = GameDay.Of(defs, now);
            if (day != today && day != today - 1) return null;
            if (index >= CountOn(w, accountId, day)) return null;
            if (level < 1 || level > Math.Min(defs.Levels.MaxLevel, LevelOf(state) + w.LevelSpread)) return null;
            var l = Make(defs, accountId, day, (int)index, (int)level);
            return l.Id == listingId ? l : null; // "01" 같은 다른 표기로 대기 시간을 비키지 못하게
        }

        private static bool Num(string s, out long n) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);

        private static int LevelOf(CampaignState state) => state.FindGeneral(AvatarGeneral.GeneralId)?.Level ?? 1;

        private static int CountOn(WandererRules w, string accountId, long day) => Rng(accountId, day, -1).NextInt(w.CountMin, w.CountMax + 1);

        /// <summary>계정 · 날 · 차례로 정해지는 난수 (FNV-1a — 기기 · 서버에서 같은 값).</summary>
        private static SeededRandom Rng(string accountId, long day, int index)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                foreach (char c in (accountId ?? "") + "|" + day.ToString(CultureInfo.InvariantCulture) + "|" + index.ToString(CultureInfo.InvariantCulture)) { h ^= c; h *= 1099511628211UL; }
                return new SeededRandom(h);
            }
        }

        private static HireListing Make(DefinitionSet defs, string accountId, long day, int index, int level)
        {
            var w = defs.Wanderers;
            var rng = Rng(accountId, day, index + 1000); // 레벨 뽑기와 다른 줄기: 같은 id면 레벨을 어떻게 정했든 같은 용병
            var g = GeneralState.Join(defs.Generals[AvatarGeneral.GeneralId]);
            g.Level = level;
            foreach (var kv in defs.Generals[AvatarGeneral.GeneralId].GrowthRates) g.StatGrowth[kv.Key] = kv.Value * (level - 1);
            string troop = w.TroopTypes[rng.NextInt(w.TroopTypes.Count)];
            long cap = TroopCapCalculator.Cap(defs.Balance, CorpsValidator.EffectiveStat(defs, g, "leadership"));
            long troops = Math.Max(1, (Between(rng, w.FillMin, w.FillMax) * cap).FloorToLong() / 100 * 100);
            var u = new UnitState { UnitId = troop, TroopType = troop, Troops = troops, Training = Between(rng, w.TrainingMin, w.TrainingMax) };
            return new HireListing
            {
                Id = IdPrefix + day.ToString(CultureInfo.InvariantCulture) + "." + index.ToString(CultureInfo.InvariantCulture) + "." + level.ToString(CultureInfo.InvariantCulture),
                Version = 1, Kind = HireKinds.General, OwnerAccountId = Account, SourceId = AvatarGeneral.GeneralId,
                GeneralId = AvatarGeneral.GeneralId, Level = level, SnapshotJson = OnlineJson.Write(g), UnitSnapshotJson = OnlineJson.Write(u),
                TroopType = troop, Troops = troops, TrainingRaw = u.Training.Raw,
                PayWith = ResourceIds.Gold, Price = new HireRules(defs).RecommendedSetPrice(g, u, troops, ResourceIds.Gold),
                NameKey = w.Names[(int)((day + index) % w.Names.Count)], Face = FaceOf(defs, rng),
                CreatedAtUnixSeconds = day * GameDay.SecondsPerDay - GameDay.OffsetSeconds(defs),
            };
        }

        private static Fix Between(SeededRandom rng, Fix min, Fix max) => min + (max - min) * rng.NextFix01();

        private static string FaceOf(DefinitionSet defs, SeededRandom rng)
        {
            var ids = new List<string>();
            foreach (var g in defs.Generals.Values) if (!AvatarGeneral.IsAvatar(g.Id)) ids.Add(g.Id);
            ids.Sort(string.CompareOrdinal);
            return ids.Count == 0 ? null : ids[rng.NextInt(ids.Count)];
        }
    }
}
