using System;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Online;

namespace Game.Flow
{
    /// <summary>깃발에서 장수 한 명에게 일어난 일 하나 (R-217). 깃발 장부를 고친 뒤 그 계정의 기록에 더한다.</summary>
    public sealed class FlagDeed
    {
        public string AccountId { get; internal set; }
        public string GeneralId { get; internal set; }
        /// <summary>수비 전투: 이김 · 짐 (null = 전투가 아님).</summary>
        public bool? DefenseWon { get; internal set; }
        /// <summary>깃발을 빼앗아 그 깃발에 남음.</summary>
        public bool Taken { get; internal set; }
        /// <summary>있던 깃발을 잃음.</summary>
        public bool Lost { get; internal set; }
        /// <summary>파견이 끝남: 그 깃발을 지킨 시간 (초). 아직 지키는 중이면 0.</summary>
        public long HeldSeconds { get; internal set; }
    }

    /// <summary>
    /// 장수의 전적 (R-217). 공격 = 전투 결과 반영 때 내 세이브의 장수 기록에, 수비 · 깃발 = 주인이 없을 때도 일어나므로 서버가 계정마다 따로 쌓는다
    /// (상대의 세이브는 직접 고치지 않는다). 서버 · 기기 안 가짜 서버가 같은 함수를 쓴다.
    /// </summary>
    public static class FlagRecords
    {
        /// <summary>장수 기록 카운터: 공격해서 이긴 수 · 진 수 (비긴 것 포함).</summary>
        public const string AttackWins = "attackWins", AttackLosses = "attackLosses";

        /// <summary>공격 전적: 그 전투에 나간 내 장수마다 1전. 용병은 내 장수가 아니므로 빠진다.</summary>
        public static void RecordAttack(CampaignState state, IEnumerable<CorpsComposition> corps, bool won)
        {
            string key = won ? AttackWins : AttackLosses;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in corps)
            {
                var g = c?.GeneralId == null || !seen.Add(c.GeneralId) ? null : state.FindGeneral(c.GeneralId);
                if (g == null) continue;
                g.Records.TryGetValue(key, out var n);
                g.Records[key] = n + 1;
            }
        }

        public static (long wins, long losses) AttackOf(GeneralState g)
        {
            g.Records.TryGetValue(AttackWins, out var w);
            g.Records.TryGetValue(AttackLosses, out var l);
            return (w, l);
        }

        /// <summary>그 장수가 이 깃발에 파견된 시각. 모르면(예전 깃발) 깃발을 차지한 시각.</summary>
        public static long SinceOf(TerritoryOwner flag, string generalId) =>
            flag.GeneralSince != null && generalId != null && flag.GeneralSince.TryGetValue(generalId, out var at) ? at : flag.SinceUnixSeconds;

        /// <summary>파견 시각을 적는다.</summary>
        internal static void Station(TerritoryOwner flag, IEnumerable<string> generalIds, long now)
        {
            if (flag.GeneralSince == null) flag.GeneralSince = new Dictionary<string, long>();
            foreach (var id in generalIds) if (id != null) flag.GeneralSince[id] = now;
        }

        private static long Held(TerritoryOwner flag, string generalId, long now) => Math.Max(0, now - SinceOf(flag, generalId));

        /// <summary>수비 전투가 끝남: 그 깃발의 장수마다 수비 1전. 잃었으면 잃음 + 지킨 시간.</summary>
        internal static void Defended(List<FlagDeed> deeds, TerritoryOwner flag, bool held, long at)
        {
            if (deeds == null) return;
            foreach (var id in TerritoryFlags.GeneralsOf(flag))
                deeds.Add(new FlagDeed { AccountId = flag.OwnerAccountId, GeneralId = id, DefenseWon = held, Lost = !held, HeldSeconds = held ? 0 : Held(flag, id, at) });
        }

        /// <summary>깃발을 빼앗아 그 장수가 남음.</summary>
        internal static void Took(List<FlagDeed> deeds, string accountId, string generalId)
        {
            if (deeds != null && generalId != null) deeds.Add(new FlagDeed { AccountId = accountId, GeneralId = generalId, Taken = true });
        }

        /// <summary>직접 회수함: 잃은 것이 아니라 지킨 시간만.</summary>
        internal static void Left(List<FlagDeed> deeds, TerritoryOwner flag, IEnumerable<string> generalIds, long now)
        {
            if (deeds != null)
                foreach (var id in generalIds) deeds.Add(new FlagDeed { AccountId = flag.OwnerAccountId, GeneralId = id, HeldSeconds = Held(flag, id, now) });
            foreach (var id in generalIds) flag.GeneralSince?.Remove(id);
        }

        /// <summary>기록할 계정들 (개발용 적 깃발의 가짜 주인 bot-은 뺀다).</summary>
        public static List<string> Accounts(List<FlagDeed> deeds)
        {
            var list = new List<string>();
            foreach (var d in deeds)
                if (!string.IsNullOrEmpty(d.AccountId) && !d.AccountId.StartsWith("bot-", StringComparison.Ordinal) && !list.Contains(d.AccountId)) list.Add(d.AccountId);
            return list;
        }

        /// <summary>그 계정의 일만 기록에 더한다.</summary>
        public static void Apply(FlagRecordBook book, List<FlagDeed> deeds, string accountId)
        {
            foreach (var d in deeds)
            {
                if (d.AccountId != accountId || d.GeneralId == null) continue;
                if (!book.Generals.TryGetValue(d.GeneralId, out var r) || r == null) book.Generals[d.GeneralId] = r = new FlagRecord();
                if (d.DefenseWon == true) r.DefenseWins++;
                else if (d.DefenseWon == false) r.DefenseLosses++;
                if (d.Taken) r.Taken++;
                if (d.Lost) r.Lost++;
                r.HeldSeconds += d.HeldSeconds;
                r.LongestSeconds = Math.Max(r.LongestSeconds, d.HeldSeconds);
            }
        }

        /// <summary>보기: 기록 + 지금 파견 중인 장수의 파견 시각 (내 깃발만).</summary>
        public static FlagRecordResponse View(FlagRecordBook book, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId, long now)
        {
            var r = new FlagRecordResponse { Generals = new Dictionary<string, FlagRecord>(book?.Generals ?? new Dictionary<string, FlagRecord>()), NowUnixSeconds = now };
            foreach (var kv in owners)
                if (kv.Value?.OwnerAccountId == accountId && Game.Territory.FlagDefs.IsFlagKey(kv.Key))
                    foreach (var id in TerritoryFlags.GeneralsOf(kv.Value)) r.OnFlagSince[id] = SinceOf(kv.Value, id);
            return r;
        }
    }
}
