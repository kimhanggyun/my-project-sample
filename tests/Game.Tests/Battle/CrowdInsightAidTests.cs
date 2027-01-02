using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using Game.Campaign;
using Game.Campaign.Troops;
using Game.Campaign.Roster;
using Game.Data.Json;
using Game.Foundation.Math;
using Game.Tests.Campaign;
using Xunit;

namespace Game.Tests.Battle
{
    /// <summary>간파 (R-205) · 응급 치료 (R-206), battle-crowd.md 3.9.</summary>
    public class CrowdInsightAidTests
    {
        private static readonly Game.Data.Defs.DefinitionSet Defs = TestData.Real();
        private static readonly Vec Forest = new Vec(Fix.FromInt(3), Fix.FromInt(50));

        private static CrowdUnitSpec U(int row, int col, bool commander = false, int intellect = 65) =>
            new CrowdUnitSpec { Row = row, Col = col, Commander = commander, Intellect = intellect };

        private static CrowdBattle Make(List<CrowdUnitSpec> ally, List<CrowdUnitSpec> enemy, string mapId, bool flag = false, List<CrowdTrapSpec> traps = null)
        {
            var source = new FileDataSource(TestData.DataRoot);
            var rules = CrowdRules.Load(source);
            var map = Game.Data.Defs.MapDef.Load(source, mapId);
            var b = TestField.Battle(rules, new CrowdSetup
            {
                AllyUnits = ally, EnemyUnits = enemy, AllyAdvance = false, EnemyAdvance = false, Seed = 11, FlagBattle = flag, Traps = traps,
                Terrain = new CrowdTerrain(map, Defs.TerrainRules, Defs.TerrainCombat, CrowdTerrain.CellSizeFor(map, rules.MapFieldWidth)),
            }, Defs.TroopTypes, Defs.TroopCounters);
            b.UseSkillData(Defs.Skills);
            return b;
        }

        private static List<CrowdUnitSpec> One(int intellect = 65) => new List<CrowdUnitSpec> { U(1, 1, true, intellect) };

        private static void Teleport(CrowdArmy a, Vec p)
        {
            int i = 0;
            foreach (var s in a.Soldiers)
            {
                if (!s.Alive) continue;
                s.Pos = s.IsGeneral ? p : p + new Vec(Fix.FromRatio(1, 3) * (i % 8 - 4), Fix.FromRatio(1, 3) * (i / 8 % 8 - 4));
                if (!s.IsGeneral) i++;
            }
        }

        private static void Kill(CrowdBattle b, CrowdArmy a, int n)
        {
            foreach (var s in a.Soldiers.Where(x => x.Alive && !x.IsGeneral).Take(n)) { s.Hp = 0; s.DiedTick = b.Tick; }
        }

        [Fact(DisplayName = "R-205 간파: 닿는 거리(12 + 지력 × 0.1) 안 매복이 기습 없이 드러남, 밖은 그대로 숨음")]
        public void InsightRevealsAmbushWithoutShock()
        {
            foreach (var (distance, found) in new[] { (15, true), (25, false) })
            {
                var b = Make(One(), new List<CrowdUnitSpec> { U(1, 1, true), U(0, 0) }, "crowd_forest");
                var hider = b.Armies.First(a => a.Team == CrowdBattle.Enemy && !a.IsCommander);
                var me = b.Commander(CrowdBattle.Ally);
                Teleport(hider, Forest);
                hider.Ambush = hider.Hidden = true;
                Teleport(me, Forest + new Vec(Fix.FromInt(distance), Fix.Zero));
                Assert.Equal(Fix.FromRatio(37, 2), b.InsightRadius(me));
                int uses = me.SkillUses[CrowdBattle.Insight];
                Assert.True(b.UseSkill(me.Id, CrowdBattle.Insight));
                Assert.Equal(uses - 1, me.SkillUses[CrowdBattle.Insight]); // 못 찾아도 횟수는 씀
                Assert.Equal(!found, hider.Hidden);
                Assert.Equal(found ? 1 : 0, b.SkillEvents.Last().Count);
                Assert.Equal(found ? 1 : 0, b.Notes.Count(n => n.kind == Game.Battle.Model.Events.EventKinds.HiddenFound && n.army == me.Id)); // 장수 기록 (R-217)
                if (!found) continue;
                // 드러난 뒤 다가가도 기습 없음
                for (int t = 0; t < 10; t++) { Teleport(me, Forest + new Vec(Fix.FromInt(6), Fix.Zero)); b.Step(); }
                Assert.False(hider.Hidden);
                Assert.Equal(0, b.AmbushHits);
            }
        }

        [Fact(DisplayName = "R-205 간파로 찾은 구덩이는 밟아도 빠지지 않음, 못 찾으면 빠짐, 마름쇠는 보일 뿐")]
        public void InsightDefusesPit()
        {
            var at = Make(One(), One(), "crowd_plain").Commander(CrowdBattle.Ally).Centroid();
            foreach (bool use in new[] { true, false })
            {
                var b = Make(One(), One(), "crowd_plain", traps: new List<CrowdTrapSpec>
                {
                    new CrowdTrapSpec { Team = CrowdBattle.Enemy, Kind = CrowdTrapKinds.Pit, X = at.X, Y = at.Y },
                    new CrowdTrapSpec { Team = CrowdBattle.Enemy, Kind = CrowdTrapKinds.Slow, X = at.X + Fix.FromInt(8), Y = at.Y },
                });
                var me = b.Commander(CrowdBattle.Ally);
                if (use)
                {
                    Assert.True(b.UseSkill(me.Id, CrowdBattle.Insight));
                    Assert.Equal(2, b.SkillEvents.Last().Count);
                    Assert.All(b.Traps, t => Assert.True(t.Revealed));
                }
                int hp = me.Soldiers.Sum(s => s.Hp);
                for (int t = 0; t < 5; t++) b.Step();
                Assert.Equal(!use, b.Traps[0].Used);
                Assert.Equal(use, me.Soldiers.Sum(s => s.Hp) == hp);
            }
        }

        [Fact(DisplayName = "R-205 · R-206 지력 조건: 19는 간파 없음, 20은 간파만, 40부터 응급 치료도")]
        public void NeedsIntellect()
        {
            (bool, bool) Has(int intellect)
            {
                var a = Make(One(intellect), One(), "crowd_plain").Commander(CrowdBattle.Ally);
                return (a.SkillUses.ContainsKey(CrowdBattle.Insight), a.SkillUses.ContainsKey(CrowdBattle.FirstAid));
            }
            Assert.Equal((false, false), Has(19));
            Assert.Equal((true, false), Has(20));
            Assert.Equal((true, true), Has(40));
        }

        [Fact(DisplayName = "R-205 AI 간파: 깃발전 공격 쪽이 깃발에 닿을 만큼 다가가면 한 번, 멀면 안 씀")]
        public void AiUsesInsightNearFlag()
        {
            foreach (var (distance, used) in new[] { (17, true), (30, false) })
            {
                var b = Make(One(), One(), "crowd_plain", flag: true);
                var me = b.Commander(CrowdBattle.Ally);
                Assert.Equal(CrowdBattle.Enemy, b.FlagDefender);
                b.SetDelegated(me.Id, true);
                for (int t = 0; t < 15; t++) { Teleport(me, b.FlagPos.Value - new Vec(Fix.Zero, Fix.FromInt(distance))); b.Step(); }
                Assert.Equal(used, me.InsightTick >= 0);
            }
        }

        [Fact(DisplayName = "R-206 응급 치료: 전사 20명의 30% = 6명, 병사 수는 그대로 · 맞고 3초 안 · 전사자 없음이면 못 씀")]
        public void FirstAidSavesFallen()
        {
            var b = Make(One(), One(), "crowd_plain");
            var me = b.Commander(CrowdBattle.Ally);
            Assert.Equal(CrowdBattle.NoFallen, b.SkillRefusal(me.Id, CrowdBattle.FirstAid));
            Kill(b, me, 20);
            int alive = me.AliveCount;
            me.LastHitTick = b.Tick;
            Assert.Equal(CrowdBattle.Fighting, b.SkillRefusal(me.Id, CrowdBattle.FirstAid));
            Assert.False(b.UseSkill(me.Id, CrowdBattle.FirstAid));
            me.LastHitTick = -9999;
            var hash = CrowdBridge.StateHash(b);
            Assert.True(b.UseSkill(me.Id, CrowdBattle.FirstAid));
            Assert.Equal((6, 20, alive), (me.Saved, me.Tended, me.AliveCount));
            Assert.Equal(0, b.Savable(me)); // 같은 전사자를 두 번 살리지 않음
            Assert.NotEqual(hash, CrowdBridge.StateHash(b)); // 서버 확인에 들어감
        }

        [Fact(DisplayName = "R-206 살린 병력은 먼저 모두 부상, 나머지 손실은 부상 비율: 손실 1,000 · 살림 300 → 부상 580 · 전사 420")]
        public void SavedBecomeWounded()
        {
            var unit = new UnitState { UnitId = "u", TroopType = "infantry", Troops = 3000 };
            Assert.Equal((580L, 420L), CasualtyService.Apply(Kit.D.Balance, Kit.D.ResolveFlags(), unit, 1000, 300));
            Assert.Equal((2000L, 580L), (unit.Troops, unit.Wounded));
            Assert.Equal((100L, 0L), CasualtySplitter.Split(Kit.D.Balance, 100, true, 500)); // 손실보다 많이 살리지 못함
            Assert.Equal((0L, 100L), CasualtySplitter.Split(Kit.D.Balance, 100, false, 50)); // 부상 회복을 끄면 전과 같음
        }
    }
}
