using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Flow;
using Game.Foundation.Math;
using Game.Online;
using Xunit;

namespace Game.Tests.Battle
{
    /// <summary>장수 병종 적성 (R-209) · 부대 사기와 훈련도 (R-210), battle-crowd.md 3.16.</summary>
    public class CrowdAptitudeMoraleTests
    {
        private static readonly DefinitionSet Defs = TestData.Real();
        private static readonly CrowdRules Rules = CrowdRules.Load(new FileDataSource(TestData.DataRoot));

        private static CorpsSetup Corps(string id, string team, string general, string troop, Fix? morale, string training = "0") => new CorpsSetup
        {
            Id = id, Team = team, Role = "commander", Formation = "square", General = GeneralSnapshot.From(Defs.Generals[general]),
            Units = { new UnitSetup { UnitId = troop, TroopType = troop, Troops = 3000, Morale = morale, Training = Fix.Parse(training) } },
        };

        private static CrowdBattle Battle(CorpsSetup ally, CorpsSetup enemy)
        {
            var old = new BattleSetup { Seed = 5, Defs = Defs };
            old.Corps.Add(ally); old.Corps.Add(enemy);
            return new CrowdBattle(Rules, CrowdBridge.FromOld(old, Rules, "player", TestField.Plain(Rules)), Defs.TroopTypes, Defs.TroopCounters);
        }

        [Fact(DisplayName = "R-209 데이터: 등급마다 적성 1 · 1 · 2 · 2 · 3 · 4개, 신화 밖 등급은 네 병종에 고르게 (차이 1명까지)")]
        public void CountsAndSpread()
        {
            Assert.Equal(new[] { "infantry", "spearman", "archer", "cavalry" }, Defs.Aptitudes.Lines);
            var want = new Dictionary<string, int> { ["common"] = 1, ["advanced"] = 1, ["rare"] = 2, ["hero"] = 2, ["legend"] = 3, ["myth"] = 4 };
            foreach (var grade in Defs.Generals.Values.GroupBy(g => g.Grade))
            {
                Assert.All(grade, g => Assert.Equal(want[g.Grade], g.Aptitude.Distinct().Count()));
                var each = Defs.Aptitudes.Lines.Select(l => grade.Count(g => g.Aptitude.Contains(l))).ToList();
                Assert.True(each.Max() - each.Min() <= 1, grade.Key + ": " + string.Join(" ", each));
            }
        }

        [Fact(DisplayName = "R-209 적성: 가진 계열이면 승급병까지 +8%p, 다른 계열 · 특수병은 0 (벌점 없음)")]
        public void AptitudeApplies()
        {
            string horse = Defs.Generals.Values.First(g => g.Aptitude.Count == 1 && g.Aptitude[0] == "cavalry").Id;
            foreach (var (troop, pp) in new[] { ("cavalry", 8), ("heavyCavalry", 8), ("raider", 8), ("infantry", 0), ("engineer", 0) })
            {
                var b = Battle(Corps("a", "player", horse, troop, null), Corps("e", "enemy", horse, "infantry", null));
                Assert.Equal(Fix.FromInt(pp), b.AptitudePp(b.Armies[0]));
                Assert.Equal(pp > 0, AptitudeRules.Matches(Defs, horse, troop));
            }
            foreach (var t in Defs.TroopTypes.Values.Where(t => t.Parent != null))
                Assert.Equal(AptitudeRules.LineOf(Defs, t.Id) == "cavalry", AptitudeRules.Matches(Defs, horse, t.Id));
        }

        [Fact(DisplayName = "R-210 사기 · 훈련도: 부대 사기로 전투를 시작하고 가만히 있어도 그 위로 안 오름, 사기가 없는 이야기 적은 100. 훈련도 80% = +8%p")]
        public void MoraleAndTraining()
        {
            var b = Battle(Corps("a", "player", "general_a", "infantry", Fix.FromInt(82), "0.8"), Corps("e", "enemy", "general_a", "infantry", null));
            Assert.Equal((Fix.FromInt(82), Fix.FromInt(100)), (b.Armies[0].Morale, b.Armies[1].Morale));
            Assert.Equal(b.AptitudePp(b.Armies[0]) + Fix.FromInt(8), b.SkillPp(b.Armies[0]));
            for (int i = 0; i < 200; i++) b.Step();
            Assert.Equal(Fix.FromInt(82), b.Armies[0].Morale);
            b.Armies[0].Morale = Fix.FromInt(79);
            for (int i = 0; i < 200; i++) b.Step();
            Assert.Equal(Fix.FromInt(82), b.Armies[0].Morale);
        }

        [Fact(DisplayName = "R-209 · R-210 같은 수 · 같은 병종이면 적성과 훈련도가 있는 쪽이 이김 (4판)")]
        public void SkilledSideWins()
        {
            int wins = 0;
            for (ulong seed = 1; seed <= 4; seed++)
            {
                bool ally = seed % 2 == 0;
                CrowdUnitSpec U(bool skilled) => new CrowdUnitSpec
                {
                    Row = 0, Col = 1, Troop = "infantry", Count = 100, Commander = true, General = "strategist",
                    Aptitude = skilled ? new[] { "infantry" } : null, Training = skilled ? Fix.OneValue : Fix.Zero,
                };
                var b = TestField.Battle(Rules, new CrowdSetup
                {
                    AllyUnits = new List<CrowdUnitSpec> { U(ally) }, EnemyUnits = new List<CrowdUnitSpec> { U(!ally) },
                    AllyAdvance = true, EnemyAdvance = true, Seed = seed,
                }, Defs.TroopTypes, Defs.TroopCounters);
                foreach (var a in b.Armies) { a.General.MaxHp = 1000000; a.General.Hp = 1000000; }
                for (int t = 0; t < 20000 && !b.IsOver; t++) b.Step();
                if (b.Winner == (ally ? CrowdBattle.Ally : CrowdBattle.Enemy)) wins++;
            }
            Assert.Equal(4, wins);
        }

        [Fact(DisplayName = "R-210 예전 저장: 결속 54 → 사기 86.2 (70 + 결속 × 0.3), 한 번 바뀐 뒤에는 결속을 저장하지 않음 — 세이브 · 깃발 사본")]
        public void OldCohesionConverts()
        {
            var u = OnlineJson.Read<UnitState>("{\"UnitId\":\"infantry\",\"TroopType\":\"infantry\",\"Troops\":100,\"Training\":5000,\"Cohesion\":540000}");
            Assert.Equal(Fix.Parse("86.2"), u.Morale);
            string again = OnlineJson.Write(u);
            Assert.DoesNotContain("Cohesion", again);
            Assert.Equal(Fix.Parse("86.2"), OnlineJson.Read<UnitState>(again).Morale);

            var s = StartingKitService.CreateNewGame(Defs);
            Assert.All(s.Units, x => Assert.Equal(Defs.Campaign.MoraleBase, x.Morale));
            s.Units[0].Morale = Fix.FromInt(54); // 예전 이름으로 바꿔 쓴 세이브
            string old = SaveJson.Write(s).Replace("\"Morale\"", "\"Cohesion\"");
            Assert.Equal(Fix.Parse("86.2"), SaveJson.Read(old).Units[0].Morale);
            Assert.DoesNotContain("Cohesion", SaveJson.Write(SaveJson.Read(old)));
        }

    }
}
