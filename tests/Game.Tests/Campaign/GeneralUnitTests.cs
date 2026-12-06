using Game.Campaign;
using Game.Campaign.Roster;
using Game.Flow;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>R-174 장수별 부대 (army-v2.md 14장): 장수 하나 = 부대 하나 (병종 묶음 · 인원 · 진형), 정하면 그 장수가 든 군단 편성도 같이.</summary>
    public class GeneralUnitTests
    {
        [Fact(DisplayName = "R-174 부대 읽기: 정하지 않은 장수는 기본 편성의 그 장수 군단에서, 편성에 없으면 null")]
        public void ReadsFromComposition()
        {
            var s = Kit.Veteran();
            var a = GeneralUnits.Of(s, "general_a");
            Assert.Equal(("spearman", 8500L, "fishScale"), (a.UnitId, a.Troops, a.Formation));
            Assert.Null(GeneralUnits.Of(s, "nobody"));
            Assert.Empty(s.GeneralUnits);
        }

        [Fact(DisplayName = "R-174 부대 정하기: 저장 + 그 장수가 든 기본 · 상황별 군단 편성이 같은 병종 · 인원 · 진형으로")]
        public void SetSyncsCompositions()
        {
            var s = Kit.Veteran();
            var ed = new FormationEditor(Kit.D, s, "field");
            Assert.True(ed.Apply()); // 상황별 편성 (기본을 복사)
            string form = s.LearnedFormations.Find(f => f != "fishScale");
            Assert.True(GeneralUnits.Set(Kit.D, s, "general_a", "cavalry", 3000, form));
            Assert.Equal(("cavalry", 3000L, form), (s.GeneralUnits["general_a"].UnitId, s.GeneralUnits["general_a"].Troops, s.GeneralUnits["general_a"].Formation));
            foreach (var list in new[] { s.Compositions, s.CompositionPresets["field"] })
            {
                var c = list.Find(x => x.GeneralId == "general_a");
                Assert.Equal(form, c.Formation);
                var p = Assert.Single(c.Picks);
                Assert.Equal(("cavalry", 3000L), (p.UnitId, p.Troops));
            }
            Assert.Empty(CorpsValidator.Validate(Kit.D, s, s.Compositions));
        }

        [Fact(DisplayName = "R-174 거절: 인원 0 · 통솔 한도 초과 · 남은 인원(보유 − 다른 장수 부대) 초과 · 없는 묶음 · 안 배운 진형 · 포로 (중상은 됨, R-190)")]
        public void Rejects()
        {
            var s = Kit.Veteran();
            long cap = GeneralUnits.Cap(Kit.D, s, "general_a");
            Assert.False(GeneralUnits.Set(Kit.D, s, "general_a", "cavalry", 0, null));
            Assert.False(GeneralUnits.Set(Kit.D, s, "general_a", "infantry", cap + 1, null));
            // 보병 10,500 중 장수 B가 9,000을 쓰므로 A는 1,500까지
            Assert.Equal(1500, GeneralUnits.Left(s, "general_a", "infantry"));
            Assert.False(GeneralUnits.Set(Kit.D, s, "general_a", "infantry", 1501, null));
            Assert.True(GeneralUnits.Set(Kit.D, s, "general_a", "infantry", 1500, null));
            Assert.False(GeneralUnits.Set(Kit.D, s, "general_a", "nothing", 100, null));
            Assert.False(GeneralUnits.Set(Kit.D, s, "general_a", "cavalry", 100, "notLearned"));
            s.FindGeneral("general_a").Status = GeneralStatus.SeriousInjury;
            Assert.True(GeneralUnits.Set(Kit.D, s, "general_a", "cavalry", 100, null)); // 다쳐도 부대는 바꿈 (R-190 고침, 2026-12-06)
            s.FindGeneral("general_a").Status = GeneralStatus.Captured;
            Assert.False(GeneralUnits.Auto(Kit.D, s, "general_a"));
        }

        [Fact(DisplayName = "R-42 · R-61 행동 시각까지 시간 경과: 기기가 화면 Tick으로 부상병을 회복한 뒤 한 부대 정하기를 회복 전 서버 세이브도 같은 시각으로 받는다 (2026-12-06 폰: 서버 badAction unit.assign)")]
        public void ActionCatchesUpRecovery()
        {
            var server = Kit.Veteran();
            var cav = server.FindUnit("cavalry");
            const long T0 = 1_800_000_000, T1 = T0 + 60;
            cav.Wounded = 500; cav.WoundedRecoverAtUnixSeconds = T0;
            long before = GeneralUnits.Left(server, "general_a", "cavalry");
            long count = before + 1;
            Assert.True(count <= GeneralUnits.Cap(Kit.D, server, "general_a"));
            var device = SaveJson.Read(SaveJson.Write(server));
            StoryFlow.CatchUp(Kit.D, Kit.D.ResolveFlags(), device, T1); // 기기: 화면을 열 때 회복
            Assert.Equal(before + 500, GeneralUnits.Left(device, "general_a", "cavalry"));
            var act = PlayerActionRunner.AssignUnit("general_a", "cavalry", count);
            act.DoneAtUnixSeconds = T1;
            var runner = new PlayerActionRunner(Kit.D);
            Assert.True(runner.Apply(device, act));
            Assert.True(runner.Apply(server, act)); // 서버: 행동 시각까지 회복한 뒤 같은 검사
            Assert.Equal(SaveJson.Write(device), SaveJson.Write(server));
            // 회복 시각 전이면 서버도 기기도 거절
            var early = SaveJson.Read(SaveJson.Write(Kit.Veteran()));
            early.FindUnit("cavalry").Wounded = 500; early.FindUnit("cavalry").WoundedRecoverAtUnixSeconds = T0;
            var act2 = PlayerActionRunner.AssignUnit("general_a", "cavalry", count);
            act2.DoneAtUnixSeconds = T0 - 1;
            Assert.False(runner.Apply(early, act2));
        }

        [Fact(DisplayName = "R-174 자동 편성: 남은 인원이 가장 많은 병종을 통솔 한도까지, 진형은 그 병종에 어울리는 배운 진형 (suits)")]
        public void Auto()
        {
            var s = Kit.Veteran();
            // 장수 C를 비우면 궁병 9,000이 가장 많이 남는다 (보병 1,500 · 창병 0 · 기병 6,000 · 첨병 1,000)
            s.Compositions.RemoveAll(c => c.GeneralId == "general_c");
            Assert.True(GeneralUnits.Auto(Kit.D, s, "general_c"));
            var u = s.GeneralUnits["general_c"];
            Assert.Equal("archer", u.UnitId);
            Assert.Equal(System.Math.Min(9000, GeneralUnits.Cap(Kit.D, s, "general_c")), u.Troops);
            Assert.True(GeneralUnits.Suits(Kit.D, "archer", u.Formation) || !s.LearnedFormations.Exists(f => GeneralUnits.Suits(Kit.D, "archer", f)));
        }

        [Fact(DisplayName = "R-174 진형만 바꾸기 · 군단 판에 놓으면 그 장수 부대 그대로 · 행동(unit.assign · unit.formation · unit.auto)으로도 같음")]
        public void FormationAndBoardAndActions()
        {
            var s = Kit.Veteran();
            string form = s.LearnedFormations.Find(f => f != "fishScale");
            Assert.True(GeneralUnits.SetFormation(Kit.D, s, "general_a", form));
            Assert.Equal(("spearman", 8500L, form), (s.GeneralUnits["general_a"].UnitId, s.GeneralUnits["general_a"].Troops, s.GeneralUnits["general_a"].Formation));

            // 군단 판: 장수 A를 빼고 다시 놓으면 그 부대로
            var ed = new FormationEditor(Kit.D, s);
            ed.RemoveCorps(ed.Draft.FindIndex(c => c.GeneralId == "general_a"));
            var placed = ed.AddCorps("general_a");
            Assert.Equal(form, placed.Formation);
            Assert.Equal(("spearman", 8500L), (placed.Picks[0].UnitId, placed.Picks[0].Troops));

            var runner = new PlayerActionRunner(Kit.D);
            var t = Kit.Veteran();
            Assert.True(runner.Apply(t, PlayerActionRunner.AssignUnit("general_a", "cavalry", 2000)));
            Assert.Equal("cavalry", t.GeneralUnits["general_a"].UnitId);
            Assert.True(runner.Apply(t, PlayerActionRunner.SetUnitFormation("general_a", form)));
            Assert.Equal(form, t.GeneralUnits["general_a"].Formation);
            Assert.False(runner.Apply(t, PlayerActionRunner.AssignUnit("general_a", "cavalry", 999999)));
            Assert.True(runner.Apply(t, PlayerActionRunner.AutoUnit("general_a")));
        }

        [Fact(DisplayName = "R-174 전투 손실: 그 장수 부대 인원에서 빼고 군단 편성도 같이, 0이 되면 병종 없음")]
        public void LossesReduceUnit()
        {
            var s = Kit.Veteran();
            s.FindUnit("spearman").Troops -= 3000; // 전투 손실 (CasualtyService)
            GeneralUnits.Lose(s, "general_a", "spearman", 3000);
            Assert.Equal(5500, GeneralUnits.Of(s, "general_a").Troops);
            Assert.Equal(5500, s.Compositions.Find(c => c.GeneralId == "general_a").Picks[0].Troops);
            GeneralUnits.Lose(s, "general_a", "infantry", 100); // 다른 묶음 손실은 무관
            Assert.Equal(5500, GeneralUnits.Of(s, "general_a").Troops);
            GeneralUnits.Lose(s, "general_a", "spearman", 99999);
            Assert.Null(GeneralUnits.Of(s, "general_a").UnitId);
            Assert.Empty(s.Compositions.Find(c => c.GeneralId == "general_a").Picks);
            Assert.Equal("fishScale", GeneralUnits.Of(s, "general_a").Formation); // 진형은 그대로
        }

        [Fact(DisplayName = "R-174 맞추기: 부대 인원 합이 보유 병력을 넘으면 장수 목록 뒤쪽부터 줄임 (보유 병력 줄이 음수가 되지 않게), 세이브를 읽을 때도")]
        public void ClampOverAllocation()
        {
            var s = Kit.Veteran();
            Assert.False(GeneralUnits.Clamp(s));
            s.FindUnit("spearman").Troops = 2500; // 손실이 부대에 안 빠진 예전 세이브 (8,500 편성)
            Assert.True(GeneralUnits.Clamp(s));
            Assert.Equal(2500, GeneralUnits.Of(s, "general_a").Troops);
            Assert.Equal(0, GeneralUnits.UsedByOthers(s, null, "spearman") - 2500);
            Assert.Empty(CorpsValidator.Validate(Kit.D, s, s.Compositions));

            var t = Kit.Veteran();
            t.FindUnit("archer").Troops = 1000;
            var loaded = SaveJson.Read(SaveJson.Write(t));
            Assert.Equal(1000, GeneralUnits.Of(loaded, "general_c").Troops);
            Assert.Equal(1000, loaded.Compositions.Find(c => c.GeneralId == "general_c").Picks[0].Troops);
        }

        [Fact(DisplayName = "R-174 데이터: 진형마다 어울리는 병종 (suits)은 아는 병종, 승급 병종은 계열 맨 위로 맞춤")]
        public void SuitsData()
        {
            foreach (var f in Kit.D.Formations.Values)
                foreach (var t in f.Suits) Assert.True(Kit.D.TroopTypes.ContainsKey(t), f.Id + " suits " + t);
            Assert.True(GeneralUnits.Suits(Kit.D, "archer", "craneWing"));
            Assert.False(GeneralUnits.Suits(Kit.D, "cavalry", "craneWing"));
            foreach (var tt in Kit.D.TroopTypes.Values)
                if (tt.Parent == "archer") Assert.True(GeneralUnits.Suits(Kit.D, tt.Id, "craneWing"), tt.Id);
        }
    }
}
