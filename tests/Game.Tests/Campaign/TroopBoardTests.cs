using System.Collections.Generic;
using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Flow;
using Game.Foundation.Math;
using Game.Online;
using Game.Territory;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>병종 정리 (troops.md 0장, verification R-204): 기본 4병종 고정 · 승급 두 갈래 · 특수병, 첨병 → 보병.</summary>
    public class TroopBoardTests
    {
        private static UnitState Unit(string type, long troops, long wounded, string training, long cohesion) => new UnitState
        {
            UnitId = type, TroopType = type, Troops = troops, Wounded = wounded, Training = Fix.Parse(training), Cohesion = Fix.FromInt(cohesion),
        };

        [Fact(DisplayName = "R-204 화면 칸: 기본은 보병 · 창병 · 궁병 · 기병 차례, 저마다 승급 두 갈래, 특수병은 산악 · 수군 · 공병 · 수성 (승급 없음)")]
        public void Board()
        {
            var g = Kit.D.TroopGrowth;
            Assert.Equal(new[] { "infantry", "spearman", "archer", "cavalry" }, g.Basics.Select(b => b.Troop));
            Assert.All(g.Basics, b => Assert.Equal(2, b.Branches.Count(c => c.Troop != null))); // 승급병 여덟이 모두 있다 (R-207)
            Assert.Equal(new[] { "troop.mountaineer", "troop.marine", "troop.engineer", "troop.wallGuard" }, g.Specials.Select(s => s.NameKey));
            Assert.All(g.Specials, s => Assert.Equal(TroopTypeDef.KindSpecial, Kit.D.TroopTypes[s.Troop].Kind)); // 넷 다 있다 (R-208)
            Assert.DoesNotContain(g.Promotions, p => p.To == "engineer" || p.From == "engineer" || p.From == "scout");
            Assert.Equal(TroopTypeDef.KindRetired, Kit.D.TroopTypes["scout"].Kind);
            // 사람 병종의 승급 2단계는 모두 어느 칸엔가 있다
            foreach (var b in g.Basics)
                foreach (var p in g.Promotions.Where(p => p.From == b.Troop)) Assert.Contains(b.Branches, c => c.Troop == p.To);
        }

        [Fact(DisplayName = "R-204 첨병은 처음 지급 · 창설에 없다, 승급 병종도 창설할 수 없다")]
        public void NoNewScouts()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            Assert.DoesNotContain(s.Units, u => u.TroopType == "scout");
            var troops = new TroopService(Kit.D);
            Assert.DoesNotContain("scout", troops.CreatableTroopTypes());
            Assert.Null(troops.Create(s, "scout"));
            Assert.Null(troops.Create(s, "shieldbearer"));
        }

        [Fact(DisplayName = "R-208 특수병은 승급 없이 바로 뽑는다: 0명 묶음을 만들고 징병 · 모병으로 채움 (비용은 기본 병종과 같다)")]
        public void SpecialsAreRecruited()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            s.Wallet[Game.Economy.ResourceIds.Supply] = 1_000_000;
            var runner = new PlayerActionRunner(Kit.D);
            foreach (var slot in Kit.D.TroopGrowth.Specials)
            {
                long before = s.Wallet[Game.Economy.ResourceIds.Supply];
                Assert.True(runner.Apply(s, PlayerActionRunner.CreateUnit(slot.Troop)));
                Assert.True(runner.Apply(s, PlayerActionRunner.Conscript(slot.Troop, 500)));
                Assert.Equal(500, s.FindUnit(slot.Troop).Troops);
                Assert.Null(s.FindUnit(slot.Troop).ParentUnitId);
                Assert.Equal(new TroopService(Kit.D).ConscriptCost(500), before - s.Wallet[Game.Economy.ResourceIds.Supply]);
                Assert.Empty(new TroopGrowthService(Kit.D).PromotionsFor(s.FindUnit(slot.Troop)));
            }
        }

        [Fact(DisplayName = "R-204 세이브: 첨병 묶음 → 보병 묶음 (병력 · 부상병 합, 훈련도 · 결속 가중 평균), 장수 부대 · 군단 편성도 보병, 공병은 위 병종이 없다")]
        public void SaveConverts()
        {
            var s = StartingKitService.CreateNewGame(Kit.D);
            s.LordLevel = 21;
            s.Units.Clear();
            s.Units.Add(Unit("infantry", 3000, 0, "0.8", 60));
            s.Units.Add(Unit("scout", 900, 100, "0.4", 20));
            var engineer = Unit("engineer", 200, 0, "0.5", 10);
            engineer.ParentUnitId = "infantry";
            s.Units.Add(engineer);
            s.GeneralUnits = new Dictionary<string, GeneralUnit>
            {
                ["general_a"] = new GeneralUnit { UnitId = "infantry", Troops = 2000, Formation = "square" },
                ["general_b"] = new GeneralUnit { UnitId = "scout", Troops = 700, Formation = "square" },
            };
            CorpsComposition Corps(string g, string unit, long n) => new CorpsComposition { GeneralId = g, Formation = "square", Picks = { new TroopPick { UnitId = unit, Troops = n } } };
            s.Compositions.Clear();
            s.Compositions.Add(Corps("general_a", "infantry", 2000));
            s.Compositions.Add(Corps("general_b", "scout", 700));
            s.CompositionPresets["army2"] = new List<CorpsComposition> { Corps("general_b", "scout", 700) };

            var back = SaveJson.Read(SaveJson.Write(s));
            Assert.Null(back.FindUnit("scout"));
            var inf = back.FindUnit("infantry");
            Assert.Equal((3900L, 100L), (inf.Troops, inf.Wounded));
            Assert.Equal(Fix.Parse("0.7"), inf.Training); // (3000 × 0.8 + 1000 × 0.4) ÷ 4000
            Assert.Equal(Fix.FromInt(85), inf.Morale); // 결속 50 → 사기 70 + 50 × 0.3 (R-210)
            Assert.Null(back.FindUnit("engineer").ParentUnitId);
            Assert.Equal(200L, back.FindUnit("engineer").Troops);
            Assert.Equal(("infantry", 700L), (back.GeneralUnits["general_b"].UnitId, back.GeneralUnits["general_b"].Troops));
            Assert.Equal(("infantry", 2000L), (back.GeneralUnits["general_a"].UnitId, back.GeneralUnits["general_a"].Troops));
            Assert.All(back.Compositions.Concat(back.CompositionPresets.Values.SelectMany(x => x)).SelectMany(c => c.Picks), p => Assert.Equal("infantry", p.UnitId));
            Assert.False(RetiredTroops.Apply(back)); // 두 번째는 할 일이 없다
        }

        [Fact(DisplayName = "R-204 보병 묶음이 없던 세이브: 첨병 묶음이 그대로 보병 묶음이 된다")]
        public void SaveRenames()
        {
            var s = new CampaignState();
            s.Units.Add(Unit("scout", 500, 20, "0.3", 5));
            Assert.True(RetiredTroops.Apply(s));
            var u = Assert.Single(s.Units);
            Assert.Equal(("infantry", "infantry", 500L, 20L), (u.UnitId, u.TroopType, u.Troops, u.Wounded));
        }

        [Fact(DisplayName = "R-207 3단계는 두 갈래 어디서든 승급, 철기는 없애고 가진 철기는 같은 수의 궁기병으로")]
        public void ElitesFromBothBranches()
        {
            var g = Kit.D.TroopGrowth;
            foreach (var b in g.Basics)
            {
                var elite = b.Branches.Select(c => g.Promotions.Single(p => p.From == c.Troop).To).Distinct().ToList();
                Assert.Equal(3, Kit.D.TroopTypes[Assert.Single(elite)].Tier);
            }
            Assert.Equal(TroopTypeDef.KindRetired, Kit.D.TroopTypes["ironCavalry"].Kind);
            Assert.DoesNotContain(g.Promotions, p => p.To == "ironCavalry");
            var s = new CampaignState();
            s.Units.Add(Unit("ironCavalry", 400, 30, "0.9", 40));
            Assert.True(RetiredTroops.Apply(s));
            var u = Assert.Single(s.Units);
            Assert.Equal(("horseArcher", "horseArcher", 400L, 30L), (u.UnitId, u.TroopType, u.Troops, u.Wounded));
        }

        [Fact(DisplayName = "R-207 승급 갈래마다 화면에 보일 이름 · ⓘ 설명 문구가 있다")]
        public void BranchWords()
        {
            var words = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(TestData.DataRoot, "Themes", TestData.Theme, "strings.ko.json")));
            foreach (var p in Kit.D.TroopGrowth.Promotions)
            {
                Assert.False(string.IsNullOrEmpty((string)words["troop.desc." + p.To]), p.To);
                Assert.False(string.IsNullOrEmpty((string)words[Kit.D.TroopTypes[p.To].NameKey]), p.To);
            }
        }

        [Fact(DisplayName = "R-204 깃발의 첨병: 보유 합에 보병으로 세고, 회수하면 보병 묶음 · 장수 부대로 돌아온다")]
        public void FlagScouts()
        {
            var s = Kit.Veteran();
            long before = s.FindUnit("infantry").Troops;
            var g = s.FindGeneral("general_c");
            var corps = new DefenseCorps
            {
                GeneralJson = OnlineJson.Write(g), Formation = "square", FromHome = true,
                Units = { new DefenseUnit { Slot = SlotIds.Vanguard, UnitJson = OnlineJson.Write(Unit("scout", 600, 0, "0.5", 10)) } },
            };
            string key = FlagDefs.KeyPrefix + "1_1";
            var owners = new Dictionary<string, TerritoryOwner> { [key] = new TerritoryOwner { RegionId = key, OwnerAccountId = "me", Defense = new TerritoryDefense { Corps = { corps } } } };
            var sums = TerritoryFlags.TroopsOnFlags(owners, "me");
            Assert.Equal(600L, sums["infantry"]);
            Assert.False(sums.ContainsKey("scout"));

            TerritoryFlags.ComeHome(Kit.D, s, corps);
            Assert.Null(s.FindUnit("scout"));
            Assert.Equal(before + 600, s.FindUnit("infantry").Troops);
            Assert.Equal("infantry", GeneralUnits.Of(s, "general_c").UnitId);
        }
    }
}
