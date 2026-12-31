using System.Collections.Generic;

namespace Game.Campaign.Roster
{
    /// <summary>
    /// 없앤 병종 (R-204, 2026-12-31 사용자 "첨병은 없애고"): 첨병 → 보병, 철기 → 궁기병 (R-207), 같은 인원으로. 세이브는 읽을 때(<see cref="Apply"/>),
    /// 깃발 수비 사본 · 용병 등록은 꺼내 쓸 때(<see cref="Current"/>) 바꾼다. 병종 데이터(troopTypes.json kind retired)는 예전 녹화를 틀 수 있게 남긴다.
    /// </summary>
    public static class RetiredTroops
    {
        private static readonly Dictionary<string, string> Map = new Dictionary<string, string> { ["scout"] = "infantry", ["ironCavalry"] = "horseArcher" };

        /// <summary>승급에서 빠져 이제 위 병종이 없는 병종 (공병 = 특수병).</summary>
        private static readonly HashSet<string> NoParent = new HashSet<string> { "engineer" };

        /// <summary>지금 병종 id (없앤 병종이면 바뀐 병종, 아니면 그대로).</summary>
        public static string Of(string id) => id != null && Map.TryGetValue(id, out var now) ? now : id;

        /// <summary>사본 하나(깃발 수비 · 용병)를 지금 병종으로. 받은 것을 고쳐 돌려준다.</summary>
        public static UnitState Current(UnitState u)
        {
            if (u == null) return null;
            u.TroopType = Of(u.TroopType);
            u.UnitId = Of(u.UnitId);
            return u;
        }

        /// <summary>
        /// 세이브의 없앤 병종 묶음을 바뀐 병종 묶음에 합친다 (병력 · 부상병 더함, 훈련도 · 결속은 인원 가중 평균). 편성 칸 · 장수 부대도 같이.
        /// 병종마다 묶음이 하나인 세이브(<see cref="Army.Normalize"/> 뒤)에 쓴다. 바꾼 것이 있으면 true — 두 번째부터는 아무것도 안 한다.
        /// </summary>
        public static bool Apply(CampaignState s)
        {
            if (s == null) return false;
            bool changed = false;
            foreach (var old in new List<UnitState>(s.Units))
            {
                if (old.TroopType != null && NoParent.Contains(old.TroopType) && old.ParentUnitId != null) { old.ParentUnitId = null; changed = true; }
                if (Of(old.TroopType) == old.TroopType) continue;
                changed = true;
                var into = s.Units.Find(u => u != old && u.UnitId == Of(old.UnitId));
                if (into == null) { Current(old); continue; }
                long na = into.Troops + into.Wounded, nb = old.Troops + old.Wounded;
                into.Training = Army.Mix(into.Training, na, old.Training, nb);
                into.Cohesion = Army.Mix(into.Cohesion, na, old.Cohesion, nb);
                into.Troops += old.Troops;
                into.Wounded += old.Wounded;
                if (old.Wounded > 0) into.WoundedRecoverAtUnixSeconds = System.Math.Max(into.WoundedRecoverAtUnixSeconds, old.WoundedRecoverAtUnixSeconds);
                s.Units.Remove(old);
            }
            changed |= Picks(s.Compositions);
            if (s.CompositionPresets != null) foreach (var kv in s.CompositionPresets) changed |= Picks(kv.Value);
            if (s.GeneralUnits != null)
                foreach (var g in s.GeneralUnits.Values)
                    if (g != null && Of(g.UnitId) != g.UnitId) { g.UnitId = Of(g.UnitId); changed = true; }
            return changed;
        }

        private static bool Picks(List<CorpsComposition> comps)
        {
            bool changed = false;
            foreach (var c in comps ?? new List<CorpsComposition>())
                foreach (var p in new List<TroopPick>(c.Picks))
                {
                    if (Of(p.UnitId) == p.UnitId) continue;
                    changed = true;
                    p.UnitId = Of(p.UnitId);
                    var same = c.Picks.Find(x => x != p && x.UnitId == p.UnitId && x.Hired == p.Hired);
                    if (same == null) continue;
                    same.Troops += p.Troops;
                    c.Picks.Remove(p);
                }
            return changed;
        }
    }
}
