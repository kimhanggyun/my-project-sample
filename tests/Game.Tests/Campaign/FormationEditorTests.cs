using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Economy;
using Game.Flow;
using Game.Foundation.Math;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>부대 편성 편집 (formation.md 4장, army-v2.md 4장, R-5)과 병력 관리 (4.1, R-10·R-33).</summary>
    public class FormationEditorTests
    {
        private static CampaignState Fresh() => StartingKitService.CreateNewGame(Kit.D);

        [Fact(DisplayName = "편성 편집: 세이브가 통째로 바뀌어도 (서버 답) 고치던 사본은 그대로, 고치지 않았으면 새 편성으로 다시 읽는다 (검토 7-33)")]
        public void Rebase()
        {
            var state = Fresh();
            string other = state.LearnedFormations.Last();
            Assert.NotEqual(other, state.Compositions[0].Formation);
            // 고치지 않은 편집기: 새 상태의 편성을 따른다
            var plain = new FormationEditor(Kit.D, state);
            var next = Fresh();
            next.Compositions[0].Formation = other;
            plain.Rebase(next);
            Assert.Equal(other, plain.Draft[0].Formation);
            Assert.False(plain.Edited());
            // 고치던 편집기: 사본은 그대로, 저장은 새 상태에
            var ed = new FormationEditor(Kit.D, state);
            ed.SetFormation(0, other);
            Assert.True(ed.Edited());
            var server = Fresh();
            ed.Rebase(server);
            Assert.Equal(other, ed.Draft[0].Formation);
            Assert.True(ed.Edited());
            Assert.True(ed.Apply());
            Assert.Equal(other, server.Compositions[0].Formation);
            Assert.NotEqual(other, state.Compositions[0].Formation); // 옛 상태는 건드리지 않는다
        }

        [Fact(DisplayName = "편성 편집: 사본만 고치고, 검사를 통과해야 저장된다 (R-5, 군단 병력 ≤ 통솔 한도)")]
        public void EditAndApply()
        {
            var state = Fresh();
            var ed = new FormationEditor(Kit.D, state);
            Assert.Empty(ed.Errors());
            Assert.False(ed.Changed());

            ed.SetFormation(0, state.LearnedFormations.Last());
            Assert.True(ed.Changed());
            Assert.NotEqual(state.Compositions[0].Formation, ed.Draft[0].Formation); // 아직 저장 전
            Assert.True(ed.Apply());
            Assert.Equal(state.LearnedFormations.Last(), state.Compositions[0].Formation);

            // 한도를 넘기면 저장 안 됨: 대장군에서 한 병종 30,000 > 통솔 한도(최고 20,000) (R-159: 군단마다 병종 하나)
            state.LordLevel = 21;
            Army.Pool(state, "infantry").Troops = 30_000;
            var ed2 = new FormationEditor(Kit.D, state);
            ed2.SetFormation(0, state.LearnedFormations.First());
            Assert.True(ed2.SetPick(0, "infantry", 30_000));
            Assert.False(ed2.SetPick(0, "spearman", 100)); // 병종 둘째 칸은 없음
            Assert.True(ed2.Troops(0) > ed2.Cap(0));
            Assert.Contains(ed2.Errors(), e => Game.Foundation.Why.Is(e, "corps.overCap"));
            Assert.False(ed2.Apply());
            Assert.Equal(state.LearnedFormations.Last(), state.Compositions[0].Formation); // 저장된 편성은 그대로
        }

        [Fact(DisplayName = "R-175 판은 계급과 상관없이 9칸, 병종 칸은 늘 1, 장수를 바꾸면 맞바꾼다")]
        public void RankLimits()
        {
            var state = Fresh();
            var ed = new FormationEditor(Kit.D, state);
            Assert.Equal((9, 1), (ed.MaxCorps, ed.MaxPicks)); // R-175: 십부장도 판 9칸
            Assert.False(ed.SetPick(0, "archer", 500));       // 칸 1개뿐
            Assert.True(ed.SetPick(0, "infantry", 2000));     // 같은 병종은 인원만 바뀜

            state.LordLevel = 6; // 천부장
            ed = new FormationEditor(Kit.D, state);
            Assert.Equal((9, 1), (ed.MaxCorps, ed.MaxPicks));
            var added = ed.AddCorps();
            Assert.NotNull(added);
            Assert.False(ed.SetPick(0, "archer", 500));      // 군단마다 병종 하나
            Assert.True(ed.SetTroop(0, "archer", 500));      // 병종 바꾸기 = 그 칸을 다른 병종으로 (R-159)
            Assert.Equal(("archer", 500L), (ed.Draft[0].Picks.Single().UnitId, ed.Draft[0].Picks.Single().Troops));
            Assert.True(ed.SetTroop(0, "infantry", 2000));
            Assert.True(ed.SetPick(1, "cavalry", 1000));
            Assert.Empty(ed.Errors());
            Assert.True(ed.Apply());

            string g0 = ed.Draft[0].GeneralId, g1 = ed.Draft[1].GeneralId;
            ed.SetGeneral(0, g1);
            Assert.Equal((g1, g0), (ed.Draft[0].GeneralId, ed.Draft[1].GeneralId));

            // 계급이 내려가도 판 9칸은 그대로 (R-175: 계급은 군단 개수만 정한다)
            state.LordLevel = 1;
            Assert.Empty(CorpsValidator.Validate(Kit.D, state, state.Compositions));
            var sortie = Army.ForSortie(Kit.D, state, state.Compositions);
            Assert.Equal(state.Compositions.Count, sortie.Count);
            Assert.All(sortie, c => Assert.Single(c.Picks));
        }

        [Fact(DisplayName = "R-94 같은 병종을 여러 군단이 나눠 쓰면 합이 보유 병력을 넘을 수 없다, 한 군단에 같은 병종 두 칸 금지")]
        public void PoolShared()
        {
            var state = Fresh();
            state.LordLevel = 6;
            var ed = new FormationEditor(Kit.D, state);
            ed.AddCorps();
            ed.SetPick(0, "infantry", 2000);
            ed.SetPick(1, "infantry", 2000); // 합 4,000 > 보병 3,000
            Assert.Equal(2000, ed.UsedElsewhere(0, "infantry"));
            Assert.Contains(ed.Errors(), e => Game.Foundation.Why.Is(e, "corps.overOwned"));
            ed.SetPick(1, "infantry", 1000);
            Assert.Empty(ed.Errors());
            ed.Draft[1].Picks.Add(new TroopPick { UnitId = "infantry", Troops = 1 });
            Assert.Contains(ed.Errors(), e => Game.Foundation.Why.Is(e, "corps.troopTwice"));
        }

        [Fact(DisplayName = "R-33 · R-176 징병·모병은 인원 한도 없이 비용만큼, 비용이 모자라면 아무것도 바뀌지 않는다")]
        public void R33()
        {
            var state = Fresh();
            var troops = new TroopService(Kit.D);
            var u = Army.Pool(state, "infantry");
            u.Troops = 2700;
            u.Wounded = 100;
            Assert.True(troops.Room(state, u) > 1_000_000_000L); // R-176: 계급 병종 최대 인원 없음

            long supply = state.Wallet[ResourceIds.Supply];
            Assert.Equal(1000, troops.Conscript(state, u.UnitId, 1000));
            Assert.Equal(3700, u.Troops);
            Assert.Equal(supply - troops.ConscriptCost(1000), state.Wallet[ResourceIds.Supply]);

            u.Troops = 0;
            u.Wounded = 0;
            state.Wallet[ResourceIds.Gold] = troops.RecruitCost(500) - 1;
            Assert.Equal(0, troops.Recruit(state, u.UnitId, 500));
            Assert.Equal(0, u.Troops);
            Assert.Equal(troops.RecruitCost(500) - 1, state.Wallet[ResourceIds.Gold]);
        }

        [Fact(DisplayName = "R-94 새 병사: 계급 기본 훈련도(Lv1 50, 레벨마다 +2, 최대 90) · 사기 70(R-210)으로 섞인다 — 보병 2,000(훈련도 80 · 사기 90) + 500 → 74 · 86")]
        public void RecruitQuality()
        {
            var state = Fresh();
            var troops = new TroopService(Kit.D);
            var u = Army.Pool(state, "infantry");
            u.Troops = 2000;
            u.Training = Fix.FromRaw(8000);
            u.Morale = Fix.FromInt(90);
            Assert.Equal(500, troops.Conscript(state, u.UnitId, 500));
            Assert.Equal((7400L, 86L), (u.Training.Raw, u.Morale.FloorToLong()));
            Assert.Equal((50, 58, 68, 90, 90), (Kit.D.Campaign.RecruitQuality(1), Kit.D.Campaign.RecruitQuality(5), Kit.D.Campaign.RecruitQuality(10), Kit.D.Campaign.RecruitQuality(21), Kit.D.Campaign.RecruitQuality(30)));
            // 치료는 값을 바꾸지 않는다
            u.Wounded = 100;
            var before = u.Training;
            troops.Heal(state, u.UnitId, 100, ResourceIds.Supply);
            Assert.Equal(before, u.Training);
        }

        [Fact(DisplayName = "R-10 치료: 부상병만큼만, 고른 자원으로 징병·모병 비용의 절반")]
        public void Heal()
        {
            var state = Fresh();
            var troops = new TroopService(Kit.D);
            var u = state.Units[0];
            u.Wounded = 400;
            long troopsBefore = u.Troops, supply = state.Wallet[ResourceIds.Supply];
            Assert.Equal(400, troops.Heal(state, u.UnitId, 1000, ResourceIds.Supply));
            Assert.Equal(troopsBefore + 400, u.Troops);
            Assert.Equal(0, u.Wounded);
            Assert.Equal(supply - HealCostCalculator.HealCostInSupply(Kit.D.Balance, 400), state.Wallet[ResourceIds.Supply]);
        }
    }
}
