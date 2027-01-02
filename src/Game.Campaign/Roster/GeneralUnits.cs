using System.Collections.Generic;
using Game.Campaign.Troops;
using Game.Data.Defs;

namespace Game.Campaign.Roster
{
    /// <summary>장수 한 명의 부대 (R-174): 병종 묶음 하나 · 인원 · 진형. 장수 하나 = 부대 하나.</summary>
    public sealed class GeneralUnit
    {
        public string UnitId { get; set; }
        public long Troops { get; set; }
        public string Formation { get; set; }
    }

    /// <summary>
    /// 장수별 부대 (R-174, army-v2.md 14장, 2026-11-30 사용자: 군대 = [장수][병력][부대][군단]). 부대는 장수마다 한 벌이고 상황(공격 · 수비 …)과 무관하다.
    /// 정하면 그 장수가 든 모든 군단 편성(기본 · 상황별)의 병종 · 인원 · 진형이 같이 바뀐다 — 군단 편성은 자리 · 총대장만 따로 정한다.
    /// 아직 정하지 않은 장수는 기본 편성의 그 장수 군단에서 읽는다 (예전 세이브).
    /// </summary>
    public static class GeneralUnits
    {
        /// <summary>그 장수의 부대 (저장된 것, 없으면 기본 편성의 그 장수 군단, 그것도 없으면 null).</summary>
        public static GeneralUnit Of(CampaignState state, string generalId)
        {
            if (state == null || generalId == null) return null;
            if (state.GeneralUnits != null && state.GeneralUnits.TryGetValue(generalId, out var u) && u != null) return u;
            foreach (var c in state.Compositions)
            {
                if (c.GeneralId != generalId) continue;
                foreach (var p in c.Picks)
                    if (!p.Hired) return new GeneralUnit { UnitId = p.UnitId, Troops = p.Troops, Formation = c.Formation };
                return c.Formation == null ? null : new GeneralUnit { Formation = c.Formation };
            }
            return null;
        }

        /// <summary>그 장수가 이끌 수 있는 인원 (통솔 한도, R-5와 같은 계산).</summary>
        public static long Cap(DefinitionSet defs, CampaignState state, string generalId) => CapOf(defs, state?.FindGeneral(generalId));

        /// <summary>장수 하나의 통솔 한도 (깃발 수비 사본의 장수도, R-194).</summary>
        public static long CapOf(DefinitionSet defs, GeneralState g) =>
            g == null ? 0 : TroopCapCalculator.Cap(defs.Balance, CorpsValidator.EffectiveStat(defs, g, "leadership"));

        /// <summary>다른 장수들의 부대가 그 병종 묶음에서 쓰는 인원 합.</summary>
        public static long UsedByOthers(CampaignState state, string generalId, string unitId)
        {
            long n = 0;
            foreach (var g in state.Generals)
            {
                if (g.GeneralId == generalId) continue;
                var u = Of(state, g.GeneralId);
                if (u != null && u.UnitId == unitId) n += u.Troops;
            }
            return n;
        }

        /// <summary>그 병종 묶음에서 그 장수가 더 쓸 수 있는 인원 (보유 − 다른 장수 부대).</summary>
        public static long Left(CampaignState state, string generalId, string unitId)
        {
            var unit = state.FindUnit(unitId);
            return unit == null ? 0 : System.Math.Max(0, unit.Troops - UsedByOthers(state, generalId, unitId));
        }

        /// <summary>부대를 바꿀 수 있는 장수인가: 있고, 포로가 아님 (R-190 고침, 2026-12-06 사용자 "중상은 전쟁을 못 할 뿐, 부대 편성은 가능해야" — 경상 · 중상도 됨). 깃발에 나간 장수는 서버 · 화면이 따로 막는다.</summary>
        public static bool CanChange(CampaignState state, string generalId)
        {
            var g = state?.FindGeneral(generalId);
            return g != null && g.Status != GeneralStatus.Captured;
        }

        /// <summary>
        /// 부대 정하기 (행동 unit.assign): 병종 묶음이 있고, 1 ≤ 인원 ≤ 통솔 한도 · 남은 인원(보유 − 다른 장수 부대), 진형은 배운 것 (null이면 지금 진형 · 없으면 배운 첫 진형).
        /// 되면 저장하고 그 장수가 든 모든 군단 편성의 병종 · 인원 · 진형을 맞춘다 (고용 칸이 있는 군단은 진형만).
        /// </summary>
        public static bool Set(DefinitionSet defs, CampaignState state, string generalId, string unitId, long troops, string formation)
        {
            if (!CanChange(state, generalId) || state.FindUnit(unitId) == null) return false;
            if (troops < 1 || troops > Cap(defs, state, generalId) || troops > Left(state, generalId, unitId)) return false;
            formation = formation ?? Of(state, generalId)?.Formation ?? (FormationAccess.Known(defs, state).Count > 0 ? FormationAccess.Known(defs, state)[0] : null);
            if (formation == null || !FormationAccess.Known(defs, state).Contains(formation)) return false;
            if (state.GeneralUnits == null) state.GeneralUnits = new Dictionary<string, GeneralUnit>();
            state.GeneralUnits[generalId] = new GeneralUnit { UnitId = unitId, Troops = troops, Formation = formation };
            Sync(state, generalId);
            return true;
        }

        /// <summary>진형만 바꾸기 (병종 · 인원은 그대로). 병종이 아직 없으면 진형만 저장.</summary>
        public static bool SetFormation(DefinitionSet defs, CampaignState state, string generalId, string formation)
        {
            if (!CanChange(state, generalId) || formation == null || !FormationAccess.Known(defs, state).Contains(formation)) return false;
            var now = Of(state, generalId);
            if (now?.UnitId != null) return Set(defs, state, generalId, now.UnitId, now.Troops, formation);
            if (state.GeneralUnits == null) state.GeneralUnits = new Dictionary<string, GeneralUnit>();
            state.GeneralUnits[generalId] = new GeneralUnit { Formation = formation };
            Sync(state, generalId);
            return true;
        }

        /// <summary>
        /// 자동 편성 (행동 unit.auto): 그 장수가 더 쓸 수 있는 인원이 가장 많은 병종 묶음(같으면 id 순)을 통솔 한도까지, 진형은 그 병종에 어울리는 배운 진형
        /// (지금 진형이 어울리면 그대로, 아니면 배운 순서로 첫째), 어울리는 것이 없으면 지금 진형 · 배운 첫 진형.
        /// </summary>
        public static bool Auto(DefinitionSet defs, CampaignState state, string generalId)
        {
            if (!CanChange(state, generalId)) return false;
            string best = null;
            long bestLeft = 0;
            foreach (var u in state.Units)
            {
                long left = Left(state, generalId, u.UnitId);
                if (left > bestLeft || (left == bestLeft && left > 0 && best != null && string.CompareOrdinal(u.UnitId, best) < 0)) { best = u.UnitId; bestLeft = left; }
            }
            if (best == null || bestLeft < 1) return false;
            long troops = System.Math.Min(bestLeft, Cap(defs, state, generalId));
            if (troops < 1) return false;
            return Set(defs, state, generalId, best, troops, BestFormation(defs, state, state.FindUnit(best).TroopType, Of(state, generalId)?.Formation));
        }

        /// <summary>그 병종에 어울리는 배운 진형 (지금 것이 어울리면 그대로). 없으면 지금 진형, 그것도 없으면 배운 첫 진형.</summary>
        public static string BestFormation(DefinitionSet defs, CampaignState state, string troopType, string current)
        {
            if (current != null && Suits(defs, troopType, current) && FormationAccess.Known(defs, state).Contains(current)) return current;
            foreach (var f in FormationAccess.Known(defs, state)) if (Suits(defs, troopType, f)) return f;
            if (current != null && FormationAccess.Known(defs, state).Contains(current)) return current;
            return FormationAccess.Known(defs, state).Count > 0 ? FormationAccess.Known(defs, state)[0] : null;
        }

        /// <summary>그 진형이 그 병종에 어울리나 (formations.json suits에 그 병종 또는 그 계열 맨 위 병종이 있음).</summary>
        public static bool Suits(DefinitionSet defs, string troopType, string formation)
        {
            if (troopType == null || formation == null || !defs.Formations.TryGetValue(formation, out var f) || f.Suits == null) return false;
            for (string t = troopType, guard = null; t != null && t != guard; guard = t, t = defs.TroopTypes.TryGetValue(t, out var d) ? d.Parent : null)
                foreach (var s in f.Suits) if (s == t) return true;
            return false;
        }

        /// <summary>
        /// 전투 손실 반영 (R-174): 그 장수 부대가 그 묶음이면 인원에서 뺀다 (0이 되면 병종 없음 — 다시 채운다). 군단 편성도 같이.
        /// </summary>
        public static void Lose(CampaignState state, string generalId, string unitId, long losses)
        {
            if (losses <= 0 || generalId == null) return;
            var u = Of(state, generalId);
            if (u == null || u.UnitId != unitId) return;
            Store(state, generalId, u.UnitId, u.Troops - losses, u.Formation);
        }

        /// <summary>
        /// 장수 부대 인원 합이 보유 병력을 넘지 않게 맞춘다 (R-174: 전투 손실 · 승급 · 해산 · 세이브 읽기 뒤). 넘는 만큼 장수 목록 뒤쪽 장수부터 줄이고,
        /// 없어진 묶음을 가리키는 부대는 병종 없음으로. 바꾼 것이 있으면 true.
        /// </summary>
        public static bool Clamp(CampaignState state)
        {
            if (state == null) return false;
            bool changed = false;
            foreach (var g in state.Generals)
            {
                var u = Of(state, g.GeneralId);
                if (u?.UnitId != null && state.FindUnit(u.UnitId) == null) { Store(state, g.GeneralId, null, 0, u.Formation); changed = true; }
            }
            foreach (var unit in state.Units)
            {
                long total = 0;
                foreach (var g in state.Generals) { var u = Of(state, g.GeneralId); if (u?.UnitId == unit.UnitId) total += u.Troops; }
                long excess = total - System.Math.Max(0, unit.Troops);
                for (int i = state.Generals.Count - 1; i >= 0 && excess > 0; i--)
                {
                    string gid = state.Generals[i].GeneralId;
                    var u = Of(state, gid);
                    if (u?.UnitId != unit.UnitId || u.Troops <= 0) continue;
                    long cut = System.Math.Min(excess, u.Troops);
                    Store(state, gid, u.UnitId, u.Troops - cut, u.Formation);
                    excess -= cut;
                    changed = true;
                }
            }
            return changed;
        }

        /// <summary>깃발 파견 (R-195): 병사가 집을 떠났으므로 그 장수 부대를 비운다 (진형은 그대로 — 돌아오면 ComeBack으로 다시 채움).</summary>
        public static void SendOut(CampaignState state, string generalId)
        {
            if (state?.FindGeneral(generalId) == null) return;
            Store(state, generalId, null, 0, Of(state, generalId)?.Formation);
        }

        /// <summary>
        /// 깃발에서 돌아옴 (R-195): 그 장수 부대 = 돌아온 묶음 · 인원 (통솔 한도 · 남은 인원 안으로), 진형 = 깃발 진형(없으면 지금 것). 돌아온 인원이 없으면 진형만.
        /// </summary>
        public static void ComeBack(DefinitionSet defs, CampaignState state, string generalId, string unitId, long troops, string formation)
        {
            if (state?.FindGeneral(generalId) == null) return;
            var cur = Of(state, generalId);
            string f = formation ?? cur?.Formation;
            if (unitId == null || troops <= 0 || state.FindUnit(unitId) == null) { Store(state, generalId, cur?.UnitId, cur?.Troops ?? 0, f); return; }
            long n = System.Math.Min(troops, System.Math.Min(Cap(defs, state, generalId), Left(state, generalId, unitId)));
            Store(state, generalId, unitId, n, f);
        }

        /// <summary>장수 부대를 저장하고 군단 편성을 맞춘다. 인원 0 이하면 병종 없음 (진형은 그대로).</summary>
        private static void Store(CampaignState state, string generalId, string unitId, long troops, string formation)
        {
            if (state.GeneralUnits == null) state.GeneralUnits = new Dictionary<string, GeneralUnit>();
            state.GeneralUnits[generalId] = troops > 0 && unitId != null
                ? new GeneralUnit { UnitId = unitId, Troops = troops, Formation = formation }
                : new GeneralUnit { Formation = formation };
            Sync(state, generalId);
        }

        /// <summary>그 장수가 든 모든 군단 편성(기본 · 상황별)을 장수 부대에 맞춘다. 고용 칸이 있는 군단은 진형만. 병종 없음이면 칸을 비운다.</summary>
        public static void Sync(CampaignState state, string generalId)
        {
            var u = Of(state, generalId);
            if (u == null) return;
            void Fix(List<CorpsComposition> list)
            {
                if (list == null) return;
                foreach (var c in list)
                {
                    if (c.GeneralId != generalId) continue;
                    if (u.Formation != null) c.Formation = u.Formation;
                    if (c.Picks.Exists(p => p.Hired)) continue;
                    c.Picks.Clear();
                    if (u.UnitId != null && u.Troops > 0) c.Picks.Add(new TroopPick { UnitId = u.UnitId, Troops = u.Troops });
                }
            }
            Fix(state.Compositions);
            foreach (var kv in state.CompositionPresets) Fix(kv.Value);
        }
    }

    /// <summary>
    /// 쓸 수 있는 진형 (R-174): 계정이 익힌 진형 — 처음엔 startingKit.json formations, 나머지는 떠돌이 부대를 이겨 배운다 (R-218). campaign.json formationsAllOpen이면 진형 데이터 전부.
    /// 차례 = 익힌 진형 다음 나머지 (데이터 차례).
    /// </summary>
    public static class FormationAccess
    {
        public static List<string> Known(DefinitionSet defs, CampaignState state)
        {
            if (defs?.Campaign == null || !defs.Campaign.FormationsAllOpen) return state.LearnedFormations;
            var all = new List<string>(state.LearnedFormations);
            foreach (var id in defs.FormationOrder) if (!all.Contains(id)) all.Add(id); // 데이터에 적힌 차례 (기기 · 서버가 같은 "첫 진형")
            return all;
        }

        public static bool Knows(DefinitionSet defs, CampaignState state, string formation) =>
            formation != null && (state.LearnedFormations.Contains(formation) || (defs?.Campaign != null && defs.Campaign.FormationsAllOpen && defs.Formations.ContainsKey(formation)));

        /// <summary>
        /// 진형이 다 열려 있던 때(2027-01-03 앞)의 세이브: 장수 부대 · 군단 편성에 쓰고 있던 진형을 익힌 것으로 적는다 (R-218). 세이브마다 한 번 —
        /// 기기 · 서버가 같은 불러오기에서 하므로 결과가 같다.
        /// </summary>
        public static void KeepUsed(CampaignState state)
        {
            if (state.FormationsKept) return;
            state.FormationsKept = true;
            void Keep(string f) { if (!string.IsNullOrEmpty(f) && !state.LearnedFormations.Contains(f)) state.LearnedFormations.Add(f); }
            var ids = new List<string>(state.GeneralUnits?.Keys ?? (IEnumerable<string>)new string[0]);
            ids.Sort(System.StringComparer.Ordinal); // 사전 차례에 기대지 않게 (익힌 차례 = 화면 · 자동 편성의 차례)
            foreach (var id in ids) Keep(state.GeneralUnits[id]?.Formation);
            foreach (var key in state.ArmyKeys()) foreach (var c in state.CompositionsFor(key)) Keep(c.Formation);
        }
    }
}
