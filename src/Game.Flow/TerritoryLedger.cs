using System;
using System.Collections.Generic;
using Game.Online;
using Game.Territory;

namespace Game.Flow
{
    /// <summary>
    /// 영토 주인·수입 장부 (verification R-46, R-47): 저장소와 무관한 계산. 참고 서버·가짜 서버가 같이 쓴다.
    /// 수입은 세이브를 직접 고치지 않고 우편으로 보낸다 (받기 = 행동 mail.claim).
    /// </summary>
    public static class TerritoryLedger
    {
        /// <summary>
        /// 차지 (R-46): 주인이 바뀌면 이전 주인에게 그때까지 쌓인 수입을 우편으로 보내고, 새 주인은 지금부터 쌓인다.
        /// 깃발은 다르다 (R-216): 징수하지 않은 창고는 빼앗은 사람 것 (<see cref="Loot"/>).
        /// </summary>
        public static void Capture(TerritoryDefs defs, Dictionary<string, TerritoryOwner> owners, string regionId, string accountId, long at, Action<string, Mail> sendMail)
        {
            if (owners.TryGetValue(regionId, out var old) && old.OwnerAccountId == accountId) return; // 이미 내 지역: 그대로 (수입도 이어서)
            if (old != null && FlagDefs.IsFlagKey(regionId)) Loot(defs, old, accountId, at, sendMail);
            else if (old != null) foreach (var m in MailsFor(defs, regionId, old, at)) sendMail(old.OwnerAccountId, m);
            owners[regionId] = new TerritoryOwner { RegionId = regionId, OwnerAccountId = accountId, SinceUnixSeconds = at, CollectedUnixSeconds = at };
        }

        /// <summary>
        /// 창고 빼앗기 (R-216): 이긴 사람에게 징수하지 않은 창고를 우편(territoryLoot)으로, 진 주인에게는 깃발을 잃은 알림(flagLost, 받을 것 없음, Note = 잃은 양).
        /// </summary>
        public static void Loot(TerritoryDefs defs, TerritoryOwner flag, string winnerId, long at, Action<string, Mail> sendMail)
        {
            var lost = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (var m in MailsFor(defs, flag.RegionId, flag, at))
            {
                m.Kind = MailKinds.TerritoryLoot;
                lost[m.Resource] = m.Amount;
                sendMail?.Invoke(winnerId, m);
            }
            sendMail?.Invoke(flag.OwnerAccountId, new Mail { Kind = MailKinds.FlagLost, RegionId = flag.RegionId, Note = MailKinds.WriteAmounts(lost), CreatedAtUnixSeconds = at });
        }

        /// <summary>깃발 · 지역 내놓기 (R-109 깃발 거두기): 주인에게 그때까지 쌓인 수입을 우편으로 보내고 장부에서 지운다. 보낸 우편.</summary>
        public static List<Mail> Release(TerritoryDefs defs, Dictionary<string, TerritoryOwner> owners, string regionId, long at, Action<string, Mail> sendMail)
        {
            var sent = new List<Mail>();
            if (regionId == null || !owners.TryGetValue(regionId, out var o)) return sent;
            if (defs != null) foreach (var m in MailsFor(defs, regionId, o, at)) { sendMail(o.OwnerAccountId, m); sent.Add(m); }
            owners.Remove(regionId);
            return sent;
        }

        /// <summary>수비 편성 등록 (R-48): 그 지역의 주인만. 판 = 앞 판 + 1. 되면 등록한 것, 아니면 null.</summary>
        public static TerritoryDefense RegisterDefense(Dictionary<string, TerritoryOwner> owners, string regionId, string accountId, TerritoryDefense defense, long at)
        {
            if (defense == null || !owners.TryGetValue(regionId ?? "", out var o) || o.OwnerAccountId != accountId) return null;
            defense.Version = (o.Defense?.Version ?? 0) + 1;
            defense.OwnerAccountId = accountId;
            defense.RegisteredAtUnixSeconds = at;
            o.Defense = defense;
            return defense;
        }

        /// <summary>그 지역의 지금 수비 편성 (없으면 null = AI 수비군).</summary>
        public static TerritoryDefense DefenseOf(Dictionary<string, TerritoryOwner> owners, string regionId) =>
            regionId != null && owners.TryGetValue(regionId, out var o) ? o.Defense : null;

        /// <summary>수입 받기 (R-47): 내 지역마다 쌓인 수입을 우편으로, 받은 시각 = 지금. 보낸 우편 목록.</summary>
        /// <param name="regionId">이 지역 · 깃발만 (null = 내 것 모두, 2026-11-15 지도에서 깃발마다 받기).</param>
        public static List<Mail> Collect(TerritoryDefs defs, Dictionary<string, TerritoryOwner> owners, string accountId, long now, Action<string, Mail> sendMail, string regionId = null)
        {
            var sent = new List<Mail>();
            if (defs == null) return sent;
            foreach (var o in owners.Values)
            {
                if (regionId != null && o.RegionId != regionId) continue;
                if (o.OwnerAccountId != accountId || AccruedOf(defs, o.RegionId, o.CollectedUnixSeconds, now) == null) continue;
                int before = sent.Count;
                foreach (var m in MailsFor(defs, o.RegionId, o, now)) { sendMail(accountId, m); sent.Add(m); }
                // 받은 것이 있을 때만 받은 시각을 옮긴다: 쌓인 양이 아직 1 미만(내림 0)인데 시각만 옮기면 자주 받을수록 수입이 사라졌다 (2026-12-06 검토 7-20b)
                if (sent.Count > before) o.CollectedUnixSeconds = now;
            }
            return sent;
        }

        /// <summary>그 계정이 꽂은 깃발 수 (R-214 연합원 소식).</summary>
        public static int FlagsOf(IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId)
        {
            int n = 0;
            foreach (var kv in owners) if (kv.Value.OwnerAccountId == accountId && FlagDefs.IsFlagKey(kv.Key)) n++;
            return n;
        }

        /// <summary>목록 보기: 주인 사본, 요청한 계정의 지역에만 지금 받을 수 있는 수입.</summary>
        /// <param name="allianceOf">계정 → 연합 (없으면 null). 주인의 연합 이름을 붙인다 (R-49).</param>
        public static TerritoryResponse View(TerritoryDefs defs, Dictionary<string, TerritoryOwner> owners, string accountId, long now, Func<string, Alliance> allianceOf = null)
        {
            var r = new TerritoryResponse();
            foreach (var o in owners.Values)
            {
                var copy = new TerritoryOwner { RegionId = o.RegionId, OwnerAccountId = o.OwnerAccountId, SinceUnixSeconds = o.SinceUnixSeconds, CollectedUnixSeconds = o.CollectedUnixSeconds, Defense = o.Defense,
                    GeneralId = o.GeneralId, GeneralIds = o.GeneralIds == null ? null : new List<string>(o.GeneralIds), RadiusM = o.RadiusM, ProtectedUntilUnixSeconds = o.ProtectedUntilUnixSeconds,
                    // 깃발전 맵 · 주인 계급 · 하루 잃은 수 · 공성전 준비도 (2026-12-06: 맵이 빠져 기기는 평원, 서버는 깃발 맵으로 다시 돌려 공성전이 늘 거절됐음)
                    MapId = o.MapId, MapChangedAtUnixSeconds = o.MapChangedAtUnixSeconds, OwnerRank = o.OwnerRank, LossDay = o.LossDay, LossCount = o.LossCount, };
                // 공성전은 살아 있을 때만 (시간이 지난 기록 = "공격받는 중"이 아님)
                if (TerritoryFlags.SiegeActive(defs?.Flags, o, now)) { copy.SiegeAttackerId = o.SiegeAttackerId; copy.SiegeStartedAtUnixSeconds = o.SiegeStartedAtUnixSeconds; }
                var al = allianceOf?.Invoke(o.OwnerAccountId);
                copy.OwnerAllianceId = al?.Id;
                copy.OwnerAllianceName = al?.Name;
                if (o.OwnerAccountId == accountId) copy.Pending = AccruedOf(defs, o.RegionId, o.CollectedUnixSeconds, now);
                r.Owners.Add(copy);
            }
            r.Owners.Sort((a, b) => string.CompareOrdinal(a.RegionId, b.RegionId));
            return r;
        }

        /// <summary>지역 또는 깃발("flag:" 키, R-97)의 쌓인 수입. 모르는 키면 null.</summary>
        public static Dictionary<string, long> AccruedOf(TerritoryDefs defs, string key, long since, long now)
        {
            if (defs == null || key == null) return null;
            if (FlagDefs.IsFlagKey(key)) return defs.Flags?.Accrued(since, now);
            return defs.Regions.TryGetValue(key, out var r) ? defs.Accrued(r, since, now) : null;
        }

        private static IEnumerable<Mail> MailsFor(TerritoryDefs defs, string key, TerritoryOwner o, long now)
        {
            foreach (var kv in AccruedOf(defs, key, o.CollectedUnixSeconds, now) ?? new Dictionary<string, long>())
                yield return new Mail { Kind = MailKinds.TerritoryIncome, Resource = kv.Key, Amount = kv.Value, RegionId = key, CreatedAtUnixSeconds = now };
        }
    }
}
