using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Game.Battle.Model.Crowd;
using Game.Data.Json;
using Xunit;
using Xunit.Abstractions;

namespace Game.Tests.Battle
{
    /// <summary>
    /// R-154 병종 뼈대 비율 (2026-11-26 사용자): 평지 · 스킬 없음 · 서로 진군 정면 대결에서
    /// 상성 쪽 80명 ≈ 상대 100명 (창병 > 기병 > 궁병 > 창병), 기병 90 ≈ 보병 100, 보병 90 ≈ 창병 100 · 궁병 100.
    /// 장수는 승패에 끼지 않게 (뒤에 서는 책사, 쓰러지지 않음) — 병사끼리 퇴각 · 전멸로 끝남.
    /// "≈" = 시드 여러 판에서 적은 쪽 승률이 한쪽으로 쏠리지 않음. 그리고 같은 수(100 대 100)면 상성 쪽이 크게 이김.
    /// </summary>
    public class CrowdTroopRatioTests
    {
        private readonly ITestOutputHelper _out;
        public CrowdTroopRatioTests(ITestOutputHelper o) { _out = o; }

        private const int Seeds = 12;

        /// <summary>a병종 na명 vs b병종 nb명: a의 승리 수 (편을 번갈아 바꿈), a · b 평균 손실.</summary>
        /// <param name="field">맵 id (crowd_…) 또는 한 지형으로 덮은 맵 (지형 id). <paramref name="defend"/>면 a가 깃발을 지킨다.</param>
        internal static (int wins, int games, double aLost, double bLost) Fight(string a, int na, string b, int nb, int seeds = Seeds, string field = "crowd_plain", bool defend = false)
        {
            var defs = TestData.Real();
            var rules = CrowdRules.Load(new FileDataSource(TestData.DataRoot));
            int wins = 0;
            double al = 0, bl = 0;
            var gate = new object();
            // 판마다 지형을 새로 만들어 네 판씩 같이 (지형의 길 · 칸 캐시는 함께 쓸 수 없음)
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
            {
                bool aAlly = !defend && k % 2 == 0;
                var ua = new CrowdUnitSpec { Row = 0, Col = 1, Troop = a, Count = na, Commander = true, General = "strategist" };
                var ub = new CrowdUnitSpec { Row = 0, Col = 1, Troop = b, Count = nb, Commander = true, General = "strategist" };
                var battle = TestField.Battle(rules, new CrowdSetup
                {
                    AllyUnits = new List<CrowdUnitSpec> { aAlly ? ua : ub },
                    EnemyUnits = new List<CrowdUnitSpec> { aAlly ? ub : ua },
                    AllyAdvance = true, EnemyAdvance = true, Seed = (ulong)(101 + k),
                    Terrain = Field(defs, rules, field), FlagBattle = defend,
                }, defs.TroopTypes, defs.TroopCounters);
                // 병사끼리의 비율만 (2026-11-26 사용자 "병사 100명 기준"): 장수는 뒤에 서는 책사 · 쓰러지지 않게 — 승패는 병사 퇴각(5%) · 전멸로
                foreach (var army in battle.Armies) { army.General.MaxHp = 1000000; army.General.Hp = 1000000; }
                if (defend) foreach (var army in battle.Armies) battle.SetDelegated(army.Id, true);
                for (int t = 0; t < 20000 && !battle.IsOver; t++) battle.Step();
                int aTeam = aAlly ? CrowdBattle.Ally : CrowdBattle.Enemy, bTeam = 1 - aTeam;
                lock (gate)
                {
                    if (battle.Winner == aTeam) wins++;
                    al += na - System.Math.Min(na, battle.AliveCount(aTeam));
                    bl += nb - System.Math.Min(nb, battle.AliveCount(bTeam));
                }
            });
            return (wins, seeds, al / seeds, bl / seeds);
        }

        private static CrowdTerrain Field(Game.Data.Defs.DefinitionSet defs, CrowdRules rules, string field)
        {
            if (field.StartsWith("crowd_")) return Game.Flow.CrowdSorties.Terrain(defs, new FileDataSource(TestData.DataRoot), rules, field);
            var map = CrowdTerrainRatioReport.Uniform(field);
            return new CrowdTerrain(map, defs.TerrainRules, defs.TerrainCombat, CrowdTerrain.CellSizeFor(map, rules.MapFieldWidth));
        }

        /// <summary>특수병 (R-208, troops.md 0장): 평원에서는 넷 다 보병보다 약함 (보병 100명과 비기는 인원 120 · 공병 140, 다른 기본병에게도 그만큼).</summary>
        public static readonly (string a, int na, string b)[] Specials =
        {
            ("mountaineer", 120, "infantry"), ("mountaineer", 108, "spearman"), ("mountaineer", 120, "archer"), ("mountaineer", 130, "cavalry"),
            ("marine", 120, "infantry"), ("marine", 108, "spearman"), ("marine", 120, "archer"), ("marine", 130, "cavalry"),
            ("engineer", 140, "infantry"), ("engineer", 126, "spearman"), ("engineer", 130, "archer"), ("engineer", 150, "cavalry"),
            ("wallGuard", 120, "infantry"), ("wallGuard", 108, "spearman"), ("wallGuard", 110, "archer"), ("wallGuard", 130, "cavalry"),
        };

        public static IEnumerable<object[]> SpecialTroops => Specials.Select(p => p.a).Distinct().Select(a => new object[] { a });

        [Theory(DisplayName = "R-208 특수병 평원 비율: 정한 인원으로 기본 병종 100명과 비김 (12판 중 1 ~ 11판)")]
        [MemberData(nameof(SpecialTroops))]
        public void SpecialRatios(string troop)
        {
            var bad = new List<string>();
            foreach (var t in Specials.Where(p => p.a == troop))
            {
                var r = Fight(t.a, t.na, t.b, 100);
                _out.WriteLine($"SPECIAL {t.a} {t.na} vs {t.b} 100: wins {r.wins}/{r.games}, lost {r.aLost:0} / {r.bLost:0}");
                if (r.wins < 1 || r.wins > 11) bad.Add($"{t.a} {t.na} vs {t.b}: {r.wins}");
            }
            Assert.Empty(bad);
        }

        [Theory(DisplayName = "R-208 특수병은 자기 땅에서 적은 수로 보병 100명과 비김 (12판 중 1 ~ 11판)")]
        [InlineData("mountaineer", 75, "mountain", false)]
        [InlineData("mountaineer", 75, "pass", false)]
        [InlineData("mountaineer", 90, "hill", false)]
        [InlineData("mountaineer", 90, "forest", false)]
        [InlineData("marine", 75, "marsh", false)]
        [InlineData("marine", 75, "ford", false)]
        [InlineData("wallGuard", 75, "crowd_plain", true)] // 깃발 수비
        public void SpecialHomeGround(string troop, int count, string field, bool defend)
        {
            var r = Fight(troop, count, "infantry", 100, Seeds, field, defend);
            _out.WriteLine($"HOME {troop} {count} on {field} defend {defend}: wins {r.wins}/{r.games}, lost {r.aLost:0} / {r.bLost:0}");
            Assert.InRange(r.wins, 1, 11);
        }

        public static readonly (string a, int na, string b, int nb, string why)[] Targets =
        {
            ("spearman", 80, "cavalry", 100, "상성 창 > 기병"),
            ("cavalry", 80, "archer", 100, "상성 기병 > 궁병"),
            ("archer", 80, "spearman", 100, "상성 궁병 > 창"),
            ("cavalry", 90, "infantry", 100, "기병이 보병보다 조금 셈"),
            ("infantry", 90, "spearman", 100, "보병이 창병보다 조금 셈"),
            ("infantry", 90, "archer", 100, "보병이 궁병보다 조금 셈"),
        };

        [Fact(DisplayName = "R-154 병종 뼈대 비율 (평원 맵): 상성 80 ≈ 100, 보병 90 ≈ 100 (적은 쪽이 2 ~ 10판 / 12판 이김)")]
        public void BreakEvenRatios()
        {
            var bad = new List<string>();
            foreach (var t in Targets)
            {
                var r = Fight(t.a, t.na, t.b, t.nb);
                _out.WriteLine($"RATIO {t.a} {t.na} vs {t.b} {t.nb}: {t.a} wins {r.wins}/{r.games}, lost {r.aLost:0} / {r.bLost:0} — {t.why}");
                if (r.wins < 2 || r.wins > 10) bad.Add(t.a + " " + t.na + " vs " + t.b + " " + t.nb + ": " + r.wins);
            }
            Assert.Empty(bad);
        }

        /// <summary>승급 병종 (R-207, troops.md 0장 비율): 기본 병종 100명과 비기는 인원. 보병 상대 · 3단계 · 보강형끼리는 임시로 정한 값.</summary>
        public static readonly (string a, int na, string b)[] Promoted =
        {
            ("pikeman", 90, "spearman"), ("pikeman", 65, "cavalry"), ("pikeman", 125, "archer"), ("pikeman", 100, "infantry"),
            ("shieldSpearman", 90, "spearman"), ("shieldSpearman", 80, "cavalry"), ("shieldSpearman", 100, "archer"), ("shieldSpearman", 100, "infantry"),
            ("repeater", 90, "archer"), ("repeater", 65, "spearman"), ("repeater", 125, "cavalry"), ("repeater", 100, "infantry"),
            ("crossbowman", 90, "archer"), ("crossbowman", 80, "spearman"), ("crossbowman", 100, "cavalry"), ("crossbowman", 100, "infantry"),
            ("raider", 90, "cavalry"), ("raider", 65, "archer"), ("raider", 125, "spearman"), ("raider", 80, "infantry"),
            ("heavyCavalry", 90, "cavalry"), ("heavyCavalry", 80, "archer"), ("heavyCavalry", 100, "spearman"), ("heavyCavalry", 80, "infantry"),
            ("greatsword", 90, "infantry"), ("greatsword", 80, "spearman"), ("greatsword", 80, "archer"), ("greatsword", 100, "cavalry"),
            ("shieldbearer", 90, "infantry"), ("shieldbearer", 80, "spearman"), ("shieldbearer", 80, "archer"), ("shieldbearer", 100, "cavalry"),
            ("guard", 80, "infantry"), ("guard", 70, "spearman"), ("guard", 70, "archer"), ("guard", 90, "cavalry"),
            ("pikeWall", 80, "spearman"), ("pikeWall", 65, "cavalry"), ("pikeWall", 100, "archer"), ("pikeWall", 90, "infantry"),
            ("heavyCrossbow", 80, "archer"), ("heavyCrossbow", 65, "spearman"), ("heavyCrossbow", 100, "cavalry"), ("heavyCrossbow", 90, "infantry"),
            ("horseArcher", 80, "cavalry"), ("horseArcher", 65, "archer"), ("horseArcher", 100, "spearman"), ("horseArcher", 80, "infantry"),
            ("shieldSpearman", 100, "heavyCavalry"), ("heavyCavalry", 100, "crossbowman"), ("crossbowman", 100, "shieldSpearman"), ("shieldbearer", 100, "greatsword"),
        };

        public static IEnumerable<object[]> PromotedTroops => Promoted.Select(p => p.a).Distinct().Select(a => new object[] { a });

        [Theory(DisplayName = "R-207 승급 비율 (평원 맵): 정한 인원으로 기본 병종 100명과 비김 (12판 중 1 ~ 11판)")]
        [MemberData(nameof(PromotedTroops))]
        public void PromotedRatios(string troop)
        {
            var bad = new List<string>();
            foreach (var t in Promoted.Where(p => p.a == troop))
            {
                var r = Fight(t.a, t.na, t.b, 100);
                _out.WriteLine($"PROMOTED {t.a} {t.na} vs {t.b} 100: wins {r.wins}/{r.games}, lost {r.aLost:0} / {r.bLost:0}");
                if (r.wins < 1 || r.wins > 11) bad.Add($"{t.a} {t.na} vs {t.b}: {r.wins}");
            }
            Assert.Empty(bad);
        }

        [Fact(DisplayName = "R-207 승급끼리 같은 수: 우위형 대 우위형은 상성 쪽이 이김 (10판 이상 / 12판)")]
        public void AdvantagePromotionsWin()
        {
            foreach (var (a, b) in new[] { ("pikeman", "raider"), ("raider", "repeater"), ("repeater", "pikeman") })
            {
                var r = Fight(a, 100, b, 100);
                _out.WriteLine($"EVEN {a} vs {b}: {r.wins}/{r.games}");
                Assert.True(r.wins >= 10, $"{a} vs {b}: {r.wins}");
            }
        }

        [Fact(DisplayName = "R-154 같은 수(100 대 100)면 상성 쪽이 크게 이김 (10판 이상 / 12판)")]
        public void CountersWinAtEvenOdds()
        {
            var bad = new List<string>();
            foreach (var (a, b) in new[] { ("spearman", "cavalry"), ("cavalry", "archer"), ("archer", "spearman") })
            {
                var r = Fight(a, 100, b, 100);
                _out.WriteLine($"EVEN {a} vs {b}: {a} wins {r.wins}/{r.games}, lost {r.aLost:0} / {r.bLost:0}");
                if (r.wins < 10) bad.Add(a + " vs " + b + ": " + r.wins);
            }
            Assert.Empty(bad);
        }
    }
}
