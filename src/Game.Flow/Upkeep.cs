using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Campaign.Troops;
using Game.Data.Defs;
using Game.Economy;

namespace Game.Flow
{
    /// <summary>
    /// 병사 유지비 · 이탈 (army-v2.md 16장, verification R-176, 2026-11-30 사용자: 모집은 무제한, 가진 병사 수만큼 곡식을 먹고, 곡식이 없으면 병사가 떠난다).
    /// 한 시간씩 정산한다: 그 시간 곡식 = 하루 소비(병력 + 부상병) × 병종 supplyPerDay를 하루 24칸으로 나눈 몫 (하루 합은 정확히 하루 소비).
    /// 모자라면 남은 곡식을 다 쓰고 굶기 시작 (첫 못 낸 시간의 시작 시각). 굶은 지 유예(graceHours)가 지나고 하루마다 병력의 desertPctPerDay%가 떠난다
    /// (병종마다 같은 비율, 부대에 안 든 예비 병력부터 — 장수 부대는 남는 병력이 모자랄 때만 GeneralUnits.Clamp로 줄어듦), 전체 병력이 floorTroops 아래로는 안 내려감.
    /// 정산은 정시(1시간 칸) 단위라 언제 몇 번 나눠 정산해도 같은 답 (기기가 화면을 열 때 · 서버가 행동을 적용할 때 같이 맞음).
    /// 이탈을 셀 때는 그 시각까지 회복이 끝난 부상병(R-61)을 먼저 병력으로 돌린다 — 화면을 열 때마다 회복해 둔 기기와, 다음 행동 시각에 한꺼번에
    /// 정산한 뒤 회복하는 서버가 같은 인원을 세도록 (2026-12-06 검토 5-4: 예전에는 서버가 회복 전 병력의 10%를 셌다).
    /// </summary>
    public static class Upkeep
    {
        public const long Hour = 3600;
        public const long Day = 86400;
        /// <summary>한 번에 정산하는 최대 시간 (이보다 오래 비었으면 그만큼 건너뜀: 400일).</summary>
        public const long MaxHours = 24 * 400;

        /// <summary>하루 곡식 소비 (병력 + 부상병 × 병종 하루 군량).</summary>
        public static long DailyOf(DefinitionSet defs, CampaignState s)
        {
            long sum = 0;
            foreach (var u in s.Units)
            {
                long per = u.TroopType != null && defs.TroopTypes.TryGetValue(u.TroopType, out var t) ? t.SupplyPerDay : 1;
                sum = checked(sum + (u.Troops + u.Wounded) * per);
            }
            return sum;
        }

        /// <summary>유지비가 켜져 있나 (campaign.json upkeep).</summary>
        public static bool On(DefinitionSet defs) => defs?.Campaign != null && defs.Campaign.UpkeepOn;

        /// <summary>
        /// now까지 다 지난 시간들을 정산한다. start = 아직 정산 시작 전이면 지금 시간 칸부터 시작 (행동을 적용할 때만 — 기기 · 서버가 같은 시각에 시작하도록).
        /// 화면을 열 때(Tick)는 start=false: 시작 전이면 아무것도 안 함.
        /// </summary>
        public static void Settle(DefinitionSet defs, CampaignState s, long now, bool start)
        {
            if (!On(defs) || s == null || now <= 0) return;
            if (s.UpkeepAtUnixSeconds <= 0)
            {
                if (start) s.UpkeepAtUnixSeconds = now / Hour * Hour;
                return;
            }
            long hours = (now - s.UpkeepAtUnixSeconds) / Hour;
            if (hours <= 0) return;
            if (hours > MaxHours) { s.UpkeepAtUnixSeconds += (hours - MaxHours) * Hour; hours = MaxHours; }
            var c = defs.Campaign;
            var wallet = new Wallet(s.Wallet);
            for (long i = 0; i < hours; i++)
            {
                long from = s.UpkeepAtUnixSeconds, to = from + Hour;
                long daily = DailyOf(defs, s);
                long h = (from / Hour) % 24;
                long cost = daily * (h + 1) / 24 - daily * h / 24;
                long have = wallet.Get(ResourceIds.Supply);
                if (have >= cost)
                {
                    if (cost > 0) wallet.TrySpend(ResourceIds.Supply, cost);
                    s.StarveSinceUnixSeconds = 0;
                }
                else
                {
                    if (have > 0) wallet.TrySpend(ResourceIds.Supply, have);
                    if (s.StarveSinceUnixSeconds <= 0) s.StarveSinceUnixSeconds = from;
                    long starved = to - s.StarveSinceUnixSeconds - c.UpkeepGraceHours * Hour;
                    if (starved > 0 && starved % Day == 0)
                    {
                        foreach (var u in s.Units) CasualtyService.RecoverDue(u, to);
                        Desert(defs, s, to);
                    }
                }
                s.UpkeepAtUnixSeconds = to;
            }
        }

        /// <summary>이탈 한 번: 병력(부상병 빼고)의 desertPctPerDay%, 전체가 floorTroops 아래로는 안 감. 병종마다 같은 비율 (나머지는 앞 병종부터 1명씩).</summary>
        public static long Desert(DefinitionSet defs, CampaignState s, long at)
        {
            var c = defs.Campaign;
            long total = 0;
            foreach (var u in s.Units) total += u.Troops;
            long loss = System.Math.Min(total * c.UpkeepDesertPctPerDay / 100, total - c.UpkeepFloorTroops);
            if (loss <= 0) return 0;
            long done = 0;
            var cut = new List<long>();
            foreach (var u in s.Units) { long l = u.Troops * loss / total; cut.Add(l); done += l; }
            for (int i = 0; i < s.Units.Count && done < loss; i++)
                if (s.Units[i].Troops > cut[i]) { cut[i]++; done++; }
            for (int i = 0; i < s.Units.Count; i++) s.Units[i].Troops -= cut[i];
            GeneralUnits.Clamp(s);
            s.DesertedTroops = checked(s.DesertedTroops + loss);
            s.DesertedAtUnixSeconds = at;
            return loss;
        }

        /// <summary>지금 곡식으로 버틸 수 있는 날 (하루 소비가 0이면 -1 = 끝없음).</summary>
        public static long DaysLeft(DefinitionSet defs, CampaignState s)
        {
            long daily = DailyOf(defs, s);
            return daily <= 0 ? -1 : new Wallet(s.Wallet).Get(ResourceIds.Supply) / daily;
        }
    }
}
