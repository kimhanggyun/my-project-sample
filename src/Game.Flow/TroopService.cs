using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Campaign.Troops;
using Game.Data.Defs;
using Game.Economy;
using Game.Foundation.Math;

namespace Game.Flow
{
    /// <summary>
    /// 병력 관리 (formation.md 4.1, verification R-10·R-33): 징병(군량)·모병(돈)으로 부대를 채우고, 부상병을 치료한다.
    /// 병종 묶음 최대 병력 = 병력 + 부상병 ≤ 계급의 병종 최대 병력 (army-v2.md 2장). 새 병사는 계급의 기본 훈련도·결속으로 섞인다 (3.1). 비용이 모자라면 아무것도 바뀌지 않는다.
    /// </summary>
    public sealed class TroopService
    {
        private readonly DefinitionSet _defs;

        public TroopService(DefinitionSet defs) { _defs = defs; }

        /// <summary>더 채울 수 있는 인원.</summary>
        public long Room(CampaignState state, UnitState u) => System.Math.Max(0, Army.TroopMax(_defs, state) - u.Troops - u.Wounded);

        /// <summary>징병: 군량으로 count명(남은 자리까지) 채운다. 채운 인원 (0이면 실패).</summary>
        public long Conscript(CampaignState state, string unitId, long count) =>
            Fill(state, unitId, count, ResourceIds.Supply, n => HealCostCalculator.ConscriptCost(_defs.Balance, n));

        /// <summary>모병: 돈으로 채운다.</summary>
        public long Recruit(CampaignState state, string unitId, long count) =>
            Fill(state, unitId, count, ResourceIds.Gold, n => HealCostCalculator.RecruitCost(_defs.Balance, n));

        /// <summary>치료: 부상병 count명을 즉시 병력으로 (비용 = 징병·모병의 절반, R-10). payWith = supply 또는 gold.</summary>
        public long Heal(CampaignState state, string unitId, long count, string payWith)
        {
            var u = state.FindUnit(unitId);
            if (u == null || count <= 0) return 0;
            if (count > u.Wounded) count = u.Wounded;
            if (count <= 0) return 0;
            long cost = payWith == ResourceIds.Gold ? HealCostCalculator.HealCostInGold(_defs.Balance, count) : HealCostCalculator.HealCostInSupply(_defs.Balance, count);
            if (!new Wallet(state.Wallet).TrySpend(payWith == ResourceIds.Gold ? ResourceIds.Gold : ResourceIds.Supply, cost)) return 0;
            return CasualtyService.Heal(u, count);
        }

        /// <summary>새로 만들 수 있는 병종: 기본 병종(1단계, formation.md 4.1).</summary>
        public List<string> CreatableTroopTypes()
        {
            var list = new List<string>();
            foreach (var t in _defs.TroopTypes.Values) if (t.Tier == 1) list.Add(t.Id);
            list.Sort(System.StringComparer.Ordinal);
            return list;
        }

        public bool CanCreate(CampaignState state) => state.Units.Count < _defs.Campaign.UnitCountMax;

        /// <summary>
        /// 새 부대 창설 (verification R-39): 기본 병종만, 부대 수 상한까지. 병력 0·훈련도 0·결속 0으로 만들고 징병·모병으로 채운다.
        /// 만들 수 없으면 null.
        /// </summary>
        public UnitState Create(CampaignState state, string troopType)
        {
            if (!CanCreate(state) || !_defs.TroopTypes.TryGetValue(troopType ?? "", out var t) || t.Tier != 1) return null;
            if (Army.Pool(state, t.Id) != null) return null; // 병종마다 묶음 하나 (army-v2.md 3장)
            return Army.EnsurePool(_defs, state, t.Id);
        }

        /// <summary>해산할 수 있는가: 기본·상황별 어느 편성에도 들어 있지 않아야 한다.</summary>
        public bool CanDisband(CampaignState state, string unitId) => state.FindUnit(unitId) != null && !InAnyComposition(state, unitId);

        /// <summary>부대 해산 (R-39): 편성에 없는 부대만. 병력·부상병은 사라진다.</summary>
        public bool Disband(CampaignState state, string unitId)
        {
            if (!CanDisband(state, unitId)) return false;
            state.Units.Remove(state.FindUnit(unitId));
            foreach (var u in state.Units) if (u.ParentUnitId == unitId) u.ParentUnitId = null; // 승급 부대는 기본 부대가 없어지면 맨 위 부대로
            GeneralUnits.Clamp(state); // 없어진 묶음을 쓰던 장수 부대 (R-174)
            return true;
        }

        /// <summary>
        /// 병사 해산 (R-177, 2026-12-01 사용자: 유지비가 생겨 남는 병사를 줄이는 길): 병력에서 count명을 뺀다 (1 ≤ count ≤ 병력, 부상병은 그대로, 비용 · 보상 없음).
        /// 장수 부대는 그 묶음 병력이 모자랄 때만 줄어든다 (GeneralUnits.Clamp — 예비 병력부터).
        /// </summary>
        public bool Dismiss(CampaignState state, string unitId, long count)
        {
            var u = state.FindUnit(unitId);
            if (u == null || count <= 0 || count > u.Troops) return false;
            u.Troops -= count;
            GeneralUnits.Clamp(state);
            return true;
        }

        public static bool InAnyComposition(CampaignState state, string unitId)
        {
            foreach (var c in state.Compositions) if (c.Picks.Exists(x => x.UnitId == unitId)) return true;
            foreach (var p in state.CompositionPresets.Values)
                if (p != null) foreach (var c in p) if (c.Picks.Exists(x => x.UnitId == unitId)) return true;
            return false;
        }

        /// <summary>"u" + 두 자리 이상 번호. 지금 있는 번호 중 가장 큰 것 + 1.</summary>
        internal static string NextUnitId(CampaignState state)
        {
            int max = 0;
            foreach (var u in state.Units)
                if (u.UnitId != null && u.UnitId.Length > 1 && u.UnitId[0] == 'u' && int.TryParse(u.UnitId.Substring(1), out var n) && n > max) max = n;
            string id;
            do { id = "u" + (++max).ToString("D2"); } while (state.FindUnit(id) != null);
            return id;
        }

        /// <summary>
        /// 편성 인원까지 보충 (R-61, army-v2.md 4장): 출진에 쓰일 편성(계급의 군단·칸 수까지)에 적힌 병종마다
        /// 적힌 인원 합 − (병력 + 부상병)만큼, 그 병종 최대 병력(계급)까지. 실제 보충은 병종마다 징병 행동.
        /// </summary>
        public List<KeyValuePair<string, long>> RefillPlan(CampaignState state)
        {
            var plan = new List<KeyValuePair<string, long>>();
            var rank = Army.Rank(_defs, state);
            var asked = new Dictionary<string, long>();
            var order = new List<string>();
            for (int i = 0; i < state.Compositions.Count && i < rank.Corps; i++)
            {
                var c = state.Compositions[i];
                for (int j = 0; j < c.Picks.Count && j < rank.Slots; j++)
                {
                    var p = c.Picks[j];
                    if (!asked.ContainsKey(p.UnitId)) order.Add(p.UnitId);
                    asked[p.UnitId] = (asked.TryGetValue(p.UnitId, out var a) ? a : 0) + p.Troops;
                }
            }
            foreach (var id in order)
            {
                var u = state.FindUnit(id);
                if (u == null) continue;
                long add = System.Math.Min(asked[id] - u.Troops - u.Wounded, Room(state, u));
                if (add > 0) plan.Add(new KeyValuePair<string, long>(id, add));
            }
            return plan;
        }

        public long ConscriptCost(long count) => HealCostCalculator.ConscriptCost(_defs.Balance, count);
        public long RecruitCost(long count) => HealCostCalculator.RecruitCost(_defs.Balance, count);

        private long Fill(CampaignState state, string unitId, long count, string resource, System.Func<long, long> cost)
        {
            var u = state.FindUnit(unitId);
            if (u == null || count <= 0) return 0;
            long n = System.Math.Min(count, Room(state, u));
            if (n <= 0) return 0;
            if (!new Wallet(state.Wallet).TrySpend(resource, cost(n))) return 0;
            Army.AddRecruits(_defs, state, u, n); // 새 병사 = 계급 기본 훈련도·결속, 가중 평균
            return n;
        }
    }
}
