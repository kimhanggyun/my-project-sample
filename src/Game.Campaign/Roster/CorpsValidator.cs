using Game.Foundation;
using System.Collections.Generic;
using Game.Campaign.Troops;
using Game.Data.Defs;
using Game.Foundation.Math;

namespace Game.Campaign.Roster
{
    /// <summary>
    /// 편성 검사 (verification R-5, army-v2.md 4장): 군단 수 ≤ 계급의 출진 군단 수, 군단마다 병종 칸 수 ≤ 계급의 칸 수·같은 병종 두 칸 금지·인원 1 이상,
    /// 병종마다 모든 군단에 넣은 인원 합 ≤ 그 묶음 병력, 군단 병력 합 ≤ 장수 통솔 한도, 장수가 출전 가능한지, 배운 진형인지.
    /// </summary>
    public static class CorpsValidator
    {
        /// <param name="board">군단 판 저장 (R-190, 2026-12-06 사용자 "병사가 0이면 회색 처리"): 출전 불가 장수(부상 · 포로) · 병력 0 군단도 판에 둘 수 있음 — 판에 흐리게 + 띠, 출진할 때 빠짐. 출진 · 깃발 수비 검사는 false (그대로).</param>
        public static List<string> Validate(DefinitionSet defs, CampaignState state, IReadOnlyList<CorpsComposition> compositions, bool board = false)
        {
            var errors = new List<string>();
            var rank = Army.Rank(defs, state);
            if (compositions.Count > rank.Corps) errors.Add(Why.Of("corps.tooMany", compositions.Count, rank.Corps));
            var asked = new Dictionary<string, long>();
            foreach (var c in compositions)
                if (c.Formation == null || !FormationAccess.Knows(defs, state, c.Formation)) errors.Add(Why.Of("corps.formation", c.GeneralId, c.Formation));
            var usedGenerals = new HashSet<string>();
            foreach (var c in compositions)
            {
                var general = state.FindGeneral(c.GeneralId);
                if (general == null) { errors.Add(Why.Of("corps.noGeneral", c.GeneralId)); continue; }
                if (!usedGenerals.Add(c.GeneralId)) errors.Add(Why.Of("corps.generalTwice", c.GeneralId));
                if (!board && !GeneralStatus.CanDeploy(general.Status)) errors.Add(Why.Of("corps.cannotDeploy", c.GeneralId, general.Status));

                long total = 0;
                int own = Army.OwnPicks(c);
                if (own > rank.Slots) errors.Add(Why.Of("corps.slots", c.GeneralId, own, rank.Slots));
                if (c.Picks.Count > Army.MaxPicksPerCorps) errors.Add(Why.Of("corps.picks", c.GeneralId, c.Picks.Count, Army.MaxPicksPerCorps));
                var inCorps = new HashSet<string>();
                foreach (var p in c.Picks)
                {
                    var unit = state.FindUnit(p.UnitId);
                    if (unit == null) { errors.Add(Why.Of("corps.noUnit", p.UnitId)); continue; }
                    if (!inCorps.Add(p.UnitId)) errors.Add(Why.Of("corps.troopTwice", c.GeneralId, unit.TroopType));
                    if (p.Troops < 1) errors.Add(Why.Of("corps.pickTroops", c.GeneralId, unit.TroopType, p.Troops));
                    asked[p.UnitId] = (asked.TryGetValue(p.UnitId, out var a) ? a : 0) + p.Troops;
                    total += p.Troops;
                }
                if (!board && c.Picks.Count == 0) errors.Add(Why.Of("corps.empty", c.GeneralId));
                // R-159 (2026-11-28 사용자): 한 군단 = 장수 하나 + 병종 하나 (새 전투의 부대 하나). 고용 부대도 그 군단의 병종을 대신할 뿐 더하지 않는다
                if (c.Picks.Count > 1) errors.Add(Why.Of("corps.manyTroopTypes", c.GeneralId, c.Picks.Count));
                long cap = TroopCapCalculator.Cap(defs.Balance, EffectiveStat(defs, general, "leadership"));
                if (total > cap) errors.Add(Why.Of("corps.overCap", c.GeneralId, total, cap, total - cap));
            }
            var spots = new HashSet<(int, int)>();
            int commanders = 0;
            foreach (var c in compositions)
            {
                if (c.Commander) commanders++;
                if (!c.BoardRow.HasValue && !c.BoardCol.HasValue) continue;
                int r = c.BoardRow ?? -1, k = c.BoardCol ?? -1;
                if (r < 0 || r > 2 || k < 0 || k > 2) errors.Add(Why.Of("corps.spotOut", c.GeneralId, r, k));
                else if (!spots.Add((r, k))) errors.Add(Why.Of("corps.spotTaken", c.GeneralId, r, k));
            }
            if (commanders > 1) errors.Add(Why.Of("corps.commanders", commanders));
            foreach (var kv in asked)
            {
                var u = state.FindUnit(kv.Key);
                if (u != null && kv.Value > u.Troops) errors.Add(Why.Of("corps.overOwned", u.TroopType, kv.Value, u.Troops));
            }
            return errors;
        }

        /// <summary>정의 능력치 + 성장분, 경상이면 × 경상 배율 (battle.md 2.5.3).</summary>
        public static Fix EffectiveStat(DefinitionSet defs, GeneralState g, string statId)
        {
            Fix v = defs.Generals[g.GeneralId].Stats.Get(statId);
            if (g.StatGrowth.TryGetValue(statId, out var add)) v += add;
            if (g.Status == GeneralStatus.LightInjury) v = v * defs.Balance.LightInjuryStatMultiplier;
            var def = defs.Stats[statId];
            return Fix.Clamp(v, def.Min, def.Max);
        }
    }
}
