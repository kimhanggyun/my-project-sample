using Game.Foundation;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Campaign.Troops;
using Game.Data.Defs;
using Game.Online;

namespace Game.Flow
{
    /// <summary>출진 화면에서 고른 고용 하나: 등록, 넣을 군단(편성 순번), 부대면 인원.</summary>
    public sealed class HirePick
    {
        public HireListing Listing { get; set; }
        /// <summary>넣을 군단: 그 상황의 편성 순번. 장수 고용이면 그 군단의 지휘관을 바꾸고(부대는 그대로), 부대 고용이면 첫 빈 칸에 넣는다.</summary>
        public int CorpsIndex { get; set; }
        public long Count { get; set; }
    }

    /// <summary>
    /// 출진 전 고용 고르기 (hiring.md 6장 "출진 준비"): 고른 것을 편성 사본에 넣고, 고용 해석(<see cref="HireRules.Resolve"/>)까지 해서
    /// 출진 요청에 넘길 편성·고용을 만든다. 화면은 이것만 부른다 (R-43).
    /// </summary>
    public sealed class HireDraft
    {
        private readonly DefinitionSet _defs;
        public List<HirePick> Picks { get; } = new List<HirePick>();

        public HireDraft(DefinitionSet defs) { _defs = defs; }

        public bool IsEmpty => Picks.Count == 0;

        /// <summary>이미 고른 등록인지.</summary>
        public bool Has(string listingId) => Picks.Exists(p => p.Listing?.Id == listingId);

        public void Remove(string listingId) => Picks.RemoveAll(p => p.Listing?.Id == listingId);

        /// <summary>
        /// 편성 사본 + 고용 해석. 문제가 있으면 error (그때 나머지는 null).
        /// </summary>
        /// <param name="battleType">스텝의 전장 유형 (상황별 편성, R-35).</param>
        /// <param name="from">고른 군단 편성 (R-175: 깃발 공격에서 고른 군단 · 파견 중 장수 뺀 것). 없으면 그 전투 지형의 기본 군단.</param>
        public (List<CorpsComposition> compositions, HiredForces hired) Build(CampaignState state, string battleType, string hirerAccountId, out string error, IEnumerable<CorpsComposition> from = null)
        {
            error = null;
            var comps = new List<CorpsComposition>();
            foreach (var c in from ?? state.CompositionsFor(state.ArmyFor(battleType)))
                comps.Add(FormationEditor.Copy(c));
            if (IsEmpty) return (comps, null);

            var byId = new Dictionary<string, HireListing>();
            var uses = new List<HireUse>();
            foreach (var p in Picks)
            {
                var l = p.Listing;
                if (l == null || p.CorpsIndex < 0 || p.CorpsIndex >= comps.Count) { error = Why.Of("hire.noCorps"); return (null, null); }
                byId[l.Id] = l;
                var comp = comps[p.CorpsIndex];
                if (l.Kind == HireKinds.General)
                {
                    // 세트 (R-179): 그 군단의 장수와 병종을 통째로 용병 장수 + 그 부대로
                    comp.GeneralId = l.GeneralId;
                    if (l.IsSet)
                    {
                        comp.Picks.Clear();
                        comp.Picks.Add(new TroopPick { UnitId = HireRules.UnitIdOf(l.Id), Troops = l.Troops, Hired = true });
                    }
                    uses.Add(new HireUse { ListingId = l.Id, Version = l.Version });
                }
                else
                {
                    // R-159: 한 군단 = 병종 하나 → 고용 부대는 그 군단의 병종을 대신한다 (내 병력은 이번 출진에서 빠짐). 한 군단에 고용 부대 하나
                    if (comp.Picks.Exists(x => x.Hired)) { error = Why.Of("hire.oneHired"); return (null, null); }
                    comp.Picks.Clear();
                    comp.Picks.Add(new TroopPick { UnitId = HireRules.UnitIdOf(l.Id), Troops = p.Count, Hired = true });
                    uses.Add(new HireUse { ListingId = l.Id, Version = l.Version, Count = p.Count });
                }
            }
            var hired = new HireRules(_defs).Resolve(uses, id => byId.TryGetValue(id, out var x) ? x : null, hirerAccountId, state, out error);
            if (hired == null) return (null, null);
            // 고용 부대 칸의 인원 = 해석된 고용 인원
            foreach (var c in comps)
                foreach (var pk in c.Picks)
                {
                    var hu = hired.Units.Find(x => x.UnitId == pk.UnitId);
                    if (hu != null) pk.Troops = hu.Troops;
                }
            return (comps, hired);
        }

        /// <summary>
        /// 부대 고용 기본 인원 (R-24 일부): 등록 인원과 그 군단 장수 한도의 남은 자리 중 작은 쪽.
        /// 군량으로 먹일 수 있는지는 출진 준비가 본다 (군량이 모자라면 출진 불가로 보인다).
        /// </summary>
        public long DefaultCount(CampaignState state, string battleType, HireListing unitListing, int corpsIndex)
        {
            var (comps, hired) = Build(state, battleType, null, out var error);
            if (comps == null || corpsIndex < 0 || corpsIndex >= comps.Count) return 0;
            var comp = comps[corpsIndex];
            var general = hired?.Generals.Find(g => g.GeneralId == comp.GeneralId) ?? state.FindGeneral(comp.GeneralId);
            if (general == null) return 0;
            long cap = TroopCapCalculator.Cap(_defs.Balance, CorpsValidator.EffectiveStat(_defs, general, "leadership"));
            long used = 0;
            foreach (var pk in comp.Picks) if (pk.Hired) used += pk.Troops; // R-159: 고용 부대는 내 병종을 대신하므로 내 병력은 자리를 차지하지 않음
            return System.Math.Max(0, System.Math.Min(unitListing.Troops, cap - used));
        }
    }
}
