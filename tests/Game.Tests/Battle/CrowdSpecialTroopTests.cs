using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using Game.Data.Json;
using Game.Foundation.Math;
using Xunit;
using Xunit.Abstractions;

namespace Game.Tests.Battle
{
    /// <summary>특수병 특기 (R-208, troops.md 0장): 산악병 비탈 · 수군병 강 · 공병 성문 · 사다리 · 함정 · 수성병 지키는 자리. 비율은 CrowdTroopRatioTests.</summary>
    public class CrowdSpecialTroopTests
    {
        private readonly ITestOutputHelper _out;
        public CrowdSpecialTroopTests(ITestOutputHelper o) { _out = o; }

        private static readonly Game.Data.Defs.DefinitionSet Defs = TestData.Real();
        private static CrowdRules Rules() => CrowdRules.Load(new FileDataSource(TestData.DataRoot));

        private static CrowdBattle Make(string ally, string enemy, string map, int allyCount = 100, int enemyCount = 60, bool flag = false, List<CrowdTrapSpec> traps = null)
        {
            var rules = Rules();
            CrowdUnitSpec U(string t, int n) => new CrowdUnitSpec { Row = 0, Col = 1, Troop = t, Count = n, Commander = true, General = "strategist" };
            return TestField.Battle(rules, new CrowdSetup
            {
                AllyUnits = new List<CrowdUnitSpec> { U(ally, allyCount) }, EnemyUnits = new List<CrowdUnitSpec> { U(enemy, enemyCount) },
                AllyAdvance = false, EnemyAdvance = false, Seed = 7, FlagBattle = flag, Traps = traps,
                Terrain = Game.Flow.CrowdSorties.Terrain(Defs, new FileDataSource(TestData.DataRoot), rules, map),
            }, Defs.TroopTypes, Defs.TroopCounters);
        }

        /// <summary>성문을 치라고 했을 때 첫 한 방부터 부서질 때까지 틱 (안 부서지면 -1).</summary>
        private static int GateTicks(string troop, string task)
        {
            var b = Make(troop, "infantry", "crowd_siege");
            b.OrderSiege(b.Commander(CrowdBattle.Ally).Id, task);
            int first = -1;
            for (int t = 0; t < 2300 && b.BreachTick < 0 && !b.IsOver; t++)
            {
                b.Step();
                if (first < 0 && b.Gates.Any(g => g.Hp < g.MaxHp)) first = b.Tick;
            }
            return b.BreachTick < 0 ? -1 : b.BreachTick - first;
        }

        [Fact(DisplayName = "R-208 공병: 성문을 보병보다 2배 넘게 빨리 부수고, 위임이면 충차를 고른다")]
        public void EngineersBreakGates()
        {
            int inf = GateTicks("infantry", SiegeTasks.Bash), eng = GateTicks("engineer", SiegeTasks.Bash);
            _out.WriteLine($"gate ticks: infantry {inf}, engineer {eng}");
            Assert.True(inf > 0 && eng > 0 && eng * 2 < inf, $"{inf} / {eng}");
            var b = Make("engineer", "infantry", "crowd_siege");
            Assert.Equal(SiegeTasks.Ram, b.DefaultSiegeTask(b.Commander(CrowdBattle.Ally)));
        }

        [Theory(DisplayName = "R-208 성문 앞에 선 부대는 어느 병종이든 문을 친다 (걸음에 따라 한 뼘 모자라 멈추던 버그)")]
        [InlineData("guard")]
        [InlineData("shieldbearer")]
        [InlineData("greatsword")]
        [InlineData("wallGuard")]
        [InlineData("mountaineer")]
        public void EveryFootTroopReachesTheGate(string troop) => Assert.True(GateTicks(troop, SiegeTasks.Bash) > 0, troop);

        [Fact(DisplayName = "R-208 공병이 있으면 구덩이를 밟기 전에 치우고 마름쇠도 없어진다, 보병은 빠진다")]
        public void EngineersClearTraps()
        {
            (bool cleared, bool used, int lost) Walk(string troop, string kind)
            {
                var probe = Make(troop, "infantry", "crowd_plain");
                var at = probe.Commander(CrowdBattle.Ally).Center + new Vec(Fix.Zero, Fix.FromInt(8));
                var b = Make(troop, "infantry", "crowd_plain", traps: new List<CrowdTrapSpec> { new CrowdTrapSpec { Team = CrowdBattle.Enemy, Kind = kind, X = at.X, Y = at.Y } });
                b.OrderMove(b.Commander(CrowdBattle.Ally).Id, at + new Vec(Fix.Zero, Fix.FromInt(4)));
                for (int t = 0; t < 200; t++) b.Step();
                return (b.Traps[0].Cleared, b.Traps[0].Used, b.Commander(CrowdBattle.Ally).Soldiers.Count(s => s.Hp < s.MaxHp));
            }
            Assert.Equal((true, false, 0), Walk("engineer", CrowdTrapKinds.Pit));
            Assert.True(Walk("engineer", CrowdTrapKinds.Slow).cleared);
            var inf = Walk("infantry", CrowdTrapKinds.Pit);
            Assert.True(!inf.cleared && inf.used && inf.lost > 0);
        }

        [Fact(DisplayName = "R-208 수군병은 강을 헤엄쳐 건너고, 다른 병종은 강에 못 들어간다")]
        public void MarinesSwim()
        {
            (int inRiver, int crossed) Cross(string troop)
            {
                var b = Make(troop, "infantry", "crowd_river");
                var me = b.Commander(CrowdBattle.Ally);
                Fix goal = b.Terrain.Depth * Fix.FromRatio(3, 4);
                b.OrderMove(me.Id, new Vec(me.Center.X, goal));
                int river = 0;
                for (int t = 0; t < 1500; t++)
                {
                    b.Step();
                    river = System.Math.Max(river, me.Soldiers.Count(s => s.Alive && b.Terrain.TerrainAt(s.Pos) == "river"));
                    if (me.Centroid().Y > b.Terrain.Depth * Fix.FromRatio(5, 8)) return (river, b.Tick);
                }
                return (river, 9999);
            }
            var marine = Cross("marine");
            var infantry = Cross("infantry");
            _out.WriteLine($"marine river {marine.inRiver} crossed {marine.crossed}, infantry river {infantry.inRiver} crossed {infantry.crossed}");
            Assert.True(marine.inRiver > 20);
            Assert.Equal(0, infantry.inRiver);
            Assert.True(marine.crossed < infantry.crossed);
        }

        [Fact(DisplayName = "R-208 산악병은 오르막에서 덜 느려진다 (비탈 느려짐의 climberUphillPct%), 내리막은 같다")]
        public void MountaineersClimb()
        {
            var b = Make("mountaineer", "infantry", "crowd_highland");
            CrowdTroop climber = b.Commander(CrowdBattle.Ally).Troop, inf = b.Commander(CrowdBattle.Enemy).Troop;
            var t = b.Terrain;
            int steeper = 0;
            for (int row = 1; row < t.Map.Height - 1; row++)
                for (int col = 1; col < t.Map.Width - 1; col++)
                {
                    var at = t.CellCenter(col, row);
                    var up = new Vec(Fix.Zero, Fix.OneValue);
                    Fix a = b.SlopePct(climber, at, up), o = b.SlopePct(inf, at, up);
                    if (o < Fix.FromInt(100)) { Assert.True(a > o, $"{col},{row}: {a} / {o}"); steeper++; }
                    else Assert.Equal(o, a);
                }
            Assert.True(steeper > 50);
        }

        [Fact(DisplayName = "R-208 수성병: 지키는 깃발 둘레에서만 버티고 (공격 쪽 · 멀리서는 아님), 돌격하지 않는다")]
        public void WallGuardsHoldThePost()
        {
            var b = Make("infantry", "wallGuard", "crowd_plain", flag: true);
            var guard = b.Commander(CrowdBattle.Enemy);
            Assert.True(b.FlagPos.HasValue);
            var s = guard.Soldiers.First(x => !x.IsGeneral);
            s.Pos = b.FlagPos.Value + new Vec(Fix.FromInt(3), Fix.Zero);
            Assert.True(b.AtGuardPost(s));
            s.Pos = b.FlagPos.Value + new Vec(b.Rules.WallGuardRange + Fix.OneValue, Fix.Zero);
            Assert.False(b.AtGuardPost(s));
            var foe = b.Commander(CrowdBattle.Ally).Soldiers.First(x => !x.IsGeneral);
            foe.Pos = b.FlagPos.Value;
            Assert.False(b.AtGuardPost(foe));

            var open = Make("wallGuard", "infantry", "crowd_plain");
            var me = open.Commander(CrowdBattle.Ally);
            open.OrderAttack(me.Id, open.Commander(CrowdBattle.Enemy).Id);
            for (int t = 0; t < 1500 && !open.IsOver; t++) { open.Step(); Assert.False(me.Charging); }
            Assert.Contains(open.Commander(CrowdBattle.Enemy).Soldiers, x => !x.Alive);
        }
    }
}
