using Game.Foundation;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Campaign.Troops;
using Game.Data.Defs;
using Game.Online;

namespace Game.Flow
{
    /// <summary>이번 공격에 데려갈 용병 하나 (R-211): 등록과 출진판의 자리.</summary>
    public sealed class HirePick
    {
        public HireListing Listing { get; set; }
        /// <summary>출진판 칸 (줄 0 = 앞, 칸 0 = 왼쪽). 없으면 아직 판에 세우지 않음 = 나가지 않음.</summary>
        public int? Row { get; set; }
        public int? Col { get; set; }
        /// <summary>고른 진형 (R-211, 2027-01-02 사용자). 없으면 그 병종에 어울리는 진형 (<see cref="HireDraft.FormationOf"/>).</summary>
        public string Formation { get; set; }
    }

    /// <summary>
    /// 출진 전 용병 (hiring-v2.md, R-43 · R-211): 한 번의 공격에 용병은 하나. 저절로 서지 않고, 사용자가 출진판의 빈 칸에 세우면 한 군단으로 나간다 (2027-01-02 사용자).
    /// 고용 해석(<see cref="HireRules.Resolve"/>)까지 해서 출진 요청에 넘길 편성 · 고용을 만든다. 화면은 이것만 부른다.
    /// </summary>
    public sealed class HireDraft
    {
        /// <summary>빈 칸을 찾는 차례 (군단 판의 기본 자리 차례와 같음).</summary>
        private static readonly (int row, int col)[] Spots = { (0, 1), (1, 0), (1, 2), (0, 0), (0, 2), (2, 1), (1, 1), (2, 0), (2, 2) };

        private readonly DefinitionSet _defs;
        public HirePick Pick { get; private set; }

        public HireDraft(DefinitionSet defs) { _defs = defs; }

        public bool IsEmpty => Pick?.Listing == null;

        /// <summary>이미 고른 등록인지.</summary>
        public bool Has(string listingId) => !IsEmpty && Pick.Listing.Id == listingId;

        /// <summary>이 용병을 데려간다 (먼저 고른 용병이 있으면 바꾼다).</summary>
        public void Take(HireListing listing) => Pick = listing == null ? null : new HirePick { Listing = listing };

        public void Clear() => Pick = null;

        /// <summary>출진판의 그 칸에 세움 (옮김).</summary>
        public void MoveTo(int row, int col)
        {
            if (IsEmpty || row < 0 || row > 2 || col < 0 || col > 2) return;
            Pick.Row = row; Pick.Col = col;
        }

        /// <summary>판에서만 내림 (고용은 그대로).</summary>
        public void Lift()
        {
            if (IsEmpty) return;
            Pick.Row = Pick.Col = null;
        }

        /// <summary>용병 부대의 진형: 고른 것, 없으면 그 병종에 어울리는 내가 쓸 수 있는 진형 (등록에는 진형이 없다). 쓸 수 있는 진형이 없으면 null.</summary>
        public string FormationOf(CampaignState state)
        {
            if (IsEmpty) return null;
            if (FormationAccess.Knows(_defs, state, Pick.Formation)) return Pick.Formation;
            return GeneralUnits.BestFormation(_defs, state, RetiredTroops.Of(Pick.Listing.TroopType), null);
        }

        /// <summary>용병 부대의 진형을 고름. 내가 쓸 수 없는 진형이면 false.</summary>
        public bool SetFormation(CampaignState state, string formation)
        {
            if (IsEmpty || !FormationAccess.Knows(_defs, state, formation)) return false;
            Pick.Formation = formation;
            return true;
        }

        /// <summary>
        /// 용병이 선 칸. 세우지 않았으면 null. 그 칸에 내 부대가 들어왔으면 (군단 · 자동으로 판을 새로 채움) 첫 빈 칸, 판이 max 부대로 다 찼으면 null — 내 부대를 밀어내지 않는다.
        /// </summary>
        public (int row, int col)? SeatOn(IReadOnlyList<CorpsComposition> board, int max)
        {
            if (IsEmpty || !Pick.Row.HasValue || board.Count >= max) return null;
            var at = (Pick.Row.Value, Pick.Col.Value);
            if (At(board, at) == null) return at;
            foreach (var s in Spots) if (At(board, s) == null) return s;
            return null;
        }

        private static CorpsComposition At(IReadOnlyList<CorpsComposition> board, (int row, int col) s)
        {
            foreach (var c in board) if (c.BoardRow == s.row && c.BoardCol == s.col) return c;
            return null;
        }

        /// <summary>
        /// 편성 사본 + 고용 해석. 용병을 데려갈 수 없으면 error와 함께 내 편성만 돌려준다 (hired = null) — 예전에는 편성까지 null이라
        /// 출진판 대신 저장된 군단이, 용병 없이 말없이 나갔다 (2027-01-01 고침).
        /// </summary>
        /// <param name="battleType">스텝의 전장 유형 (상황별 편성, R-35).</param>
        /// <param name="from">고른 군단 편성 (R-175: 깃발 공격에서 고른 군단 · 파견 중 장수 뺀 것). 없으면 그 전투 지형의 기본 군단.</param>
        /// <param name="board">화면의 출진판 전체 (못 나가는 부대까지): 용병 칸을 판에 보이는 자리 그대로. 없으면 나가는 편성에서 찾는다.</param>
        public (List<CorpsComposition> compositions, HiredForces hired) Build(CampaignState state, string battleType, string hirerAccountId, out string error, IEnumerable<CorpsComposition> from = null, IReadOnlyList<CorpsComposition> board = null)
        {
            error = null;
            var comps = new List<CorpsComposition>();
            foreach (var c in from ?? state.CompositionsFor(state.ArmyFor(battleType)))
                comps.Add(FormationEditor.Copy(c));
            if (IsEmpty) return (comps, null);

            var l = Pick.Listing;
            if (!l.IsSet) { error = Why.Of("hire.unitOnly"); return (comps, null); } // 예전 부대만 · 장수만 등록 (R-179)
            var hired = new HireRules(_defs).Resolve(new[] { new HireUse { ListingId = l.Id, Version = l.Version } }, id => id == l.Id ? l : null, hirerAccountId, state, out error);
            if (hired == null) return (comps, null);
            string formation = FormationOf(state);
            if (formation == null) { error = Why.Of("hire.noCorps"); return (comps, null); }

            // 자리 없는 내 부대는 기본 자리부터 (군단 판과 같게) — 용병과 같은 칸에 서지 않게
            foreach (var c in comps)
                if (!c.BoardRow.HasValue)
                    foreach (var s in Spots) if (At(comps, s) == null) { c.BoardRow = s.row; c.BoardCol = s.col; break; }
            var seat = SeatOn(board ?? comps, Army.Rank(_defs, state).Corps);
            if (seat == null) return (comps, null); // 판에 세우지 않은 용병은 나가지 않고 값도 없다
            var spot = seat.Value;
            var unit = hired.Units[0];
            // 장수 id는 해석한 것으로: 남의 닉네임 장수는 avatar_hired — 등록의 id(avatar)를 쓰면 내 닉네임 장수가 용병 부대를 이끌었다 (2027-01-01 고침)
            comps.Add(new CorpsComposition
            {
                GeneralId = hired.Generals[0].GeneralId, Formation = formation, BoardRow = spot.row, BoardCol = spot.col,
                Picks = { new TroopPick { UnitId = unit.UnitId, Troops = unit.Troops, Hired = true } },
            });
            comps[comps.Count - 1].Role = Army.RoleOf(comps[comps.Count - 1]);
            if (!comps.Exists(c => c.Commander)) comps[0].Commander = true;
            return (comps, hired);
        }
    }
}
