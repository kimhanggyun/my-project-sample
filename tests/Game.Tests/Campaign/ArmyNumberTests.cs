using System.Collections.Generic;
using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Campaign.Save;
using Game.Flow;
using Game.Foundation.Save;
using Game.Online;
using Game.Territory;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>번호 군단 (army-v2.md 14장, verification R-175): 1군단 · 2군단 …, 계급이 군단 개수, 군단마다 전용 지형, 파견 중 장수는 출진 금지.</summary>
    public class ArmyNumberTests
    {
        private static PlayerActionRunner Runner() => new PlayerActionRunner(Kit.D);

        [Fact(DisplayName = "R-175 군단 키: 1군단 = 기본 편성(null), n군단 = armyN, 군단이 아닌 키는 0")]
        public void Keys()
        {
            Assert.Null(CampaignState.ArmyKey(1));
            Assert.Equal("army2", CampaignState.ArmyKey(2));
            Assert.Equal((1, 3, 0, 0), (CampaignState.ArmyNumber(null), CampaignState.ArmyNumber("army3"), CampaignState.ArmyNumber("siege"), CampaignState.ArmyNumber("army1")));
            var s = Kit.Veteran();
            Assert.Equal(new string[] { null }, s.ArmyKeys());
        }

        [Fact(DisplayName = "R-175 계급의 군단 개수까지만 저장된다 (십부장 1, 백부장 2)")]
        public void RankLimitsArmies()
        {
            var s = Kit.Veteran();
            s.LordLevel = 1;
            var draft = new FormationEditor(Kit.D, s).Draft;
            Assert.False(Runner().Apply(s, PlayerActionRunner.SaveFormation("army2", draft)));
            Assert.Equal(new string[] { null }, s.ArmyKeys());

            s.LordLevel = 3; // 백부장: 군단 2
            Assert.True(Runner().Apply(s, PlayerActionRunner.SaveFormation("army2", draft)));
            Assert.Equal(new[] { null, "army2" }, s.ArmyKeys());
            Assert.False(Runner().Apply(s, PlayerActionRunner.SaveFormation("army3", draft)));
        }

        [Fact(DisplayName = "R-175 군단 전용 지형: 있는 군단만 · 지형 목록 안에서, 그 지형 전투는 전용 군단을 먼저 고른다")]
        public void Terrain()
        {
            var s = Kit.Veteran();
            s.LordLevel = 3;
            var r = Runner();
            Assert.True(r.Apply(s, PlayerActionRunner.SaveFormation("army2", new FormationEditor(Kit.D, s).Draft)));
            Assert.False(r.Apply(s, PlayerActionRunner.SetArmyTerrain("army3", "siege"))); // 없는 군단
            Assert.False(r.Apply(s, PlayerActionRunner.SetArmyTerrain("army2", "lava")));  // 없는 지형
            Assert.True(r.Apply(s, PlayerActionRunner.SetArmyTerrain("army2", "siege")));
            Assert.Equal("siege", s.TerrainOf("army2"));
            Assert.Equal("army2", s.ArmyFor("siege"));
            Assert.Null(s.ArmyFor("field")); // 전용 군단이 없으면 1군단
            Assert.Same(s.CompositionPresets["army2"], s.CompositionsFor(s.ArmyFor("siege")));
            Assert.True(r.Apply(s, PlayerActionRunner.SetArmyTerrain("army2", null))); // 전용 없음
            Assert.Null(s.ArmyFor("siege"));
        }

        [Fact(DisplayName = "R-175 세이브: 번호 군단 · 전용 지형은 남고, 예전 상황별 편성(field · siege …)은 불러올 때 지운다")]
        public void SaveDropsOldSituations()
        {
            var store = new InMemorySaveStore();
            var saves = new CampaignSaveService(store);
            var s = Kit.Veteran();
            s.LordLevel = 3;
            var draft = new FormationEditor(Kit.D, s).Draft;
            s.CompositionPresets["army2"] = draft;
            s.CompositionPresets["siege"] = draft;
            s.ArmyTerrains["army2"] = "naval";
            saves.Save(s);
            var back = saves.Load();
            Assert.Equal(new[] { "army2" }, back.CompositionPresets.Keys.ToArray());
            Assert.Equal("army2", back.ArmyFor("naval"));
        }

        [Fact(DisplayName = "R-175 장수가 든 군단은 모든 군단에서 찾는다 (깃발 수비 스냅샷)")]
        public void FindCorpsAcrossArmies()
        {
            var s = Kit.Veteran();
            var only2 = new FormationEditor(Kit.D, s).Draft.Take(1).ToList();
            s.Compositions.RemoveAll(c => c.GeneralId == only2[0].GeneralId);
            s.CompositionPresets["army2"] = only2;
            Assert.Same(only2[0], TerritoryFlags.CorpsOf(s, only2[0].GeneralId));
        }

        [Fact(DisplayName = "R-175 깃발에 나간 장수가 든 출진은 거절 (파견 중 부대는 판에 남지만 출진에서 빠짐)")]
        public void SortieOnFlag()
        {
            var owners = new Dictionary<string, TerritoryOwner>
            {
                ["flag:1"] = new TerritoryOwner { RegionId = FlagDefs.KeyPrefix + "1", OwnerAccountId = "me", GeneralId = "general_a", GeneralIds = new List<string> { "general_a" } },
            };
            var bad = new BattleSubmission { Compositions = new List<ActionCorps> { new ActionCorps { GeneralId = "general_a" }, new ActionCorps { GeneralId = "general_b" } } };
            var ok = new BattleSubmission { Compositions = new List<ActionCorps> { new ActionCorps { GeneralId = "general_b" } } };
            Assert.NotNull(TerritoryFlags.SortieOnFlag(bad, owners, "me"));
            Assert.Null(TerritoryFlags.SortieOnFlag(ok, owners, "me"));
            Assert.Null(TerritoryFlags.SortieOnFlag(bad, owners, "someone")); // 남의 깃발 장수는 상관없음
            // 편성 없이 보낸 깃발전 출진은 거절: 전에는 검사를 건너뛰고 서버가 기본 편성 (깃발에 나간 장수 포함)으로 출진시켰다
            Assert.NotNull(TerritoryFlags.SortieOnFlag(new BattleSubmission(), owners, "me"));
            Assert.NotNull(TerritoryFlags.SortieOnFlag(new BattleSubmission(), new Dictionary<string, TerritoryOwner>(), "me"));
        }
        [Fact(DisplayName = "R-175 군단 만들기(army.add)는 바로 빈 군단으로 남고, 계급 개수까지, 지우면 전용 지형도 지워지고 빈 번호부터 다시 만든다")]
        public void AddKeepRemove()
        {
            var s = Kit.Veteran();
            s.LordLevel = 10; // 교위: 군단 3
            var r = Runner();
            Assert.True(r.Apply(s, PlayerActionRunner.AddArmy()));
            Assert.Equal(new[] { null, "army2" }, s.ArmyKeys());
            Assert.Empty(s.CompositionsFor("army2")); // 빈 군단 (1군단으로 떨어지지 않음)
            Assert.True(new FormationEditor(Kit.D, s, "army2").HasPreset);
            Assert.True(r.Apply(s, PlayerActionRunner.AddArmy()));
            Assert.False(r.Apply(s, PlayerActionRunner.AddArmy())); // 3개까지
            Assert.True(r.Apply(s, PlayerActionRunner.SetArmyTerrain("army2", "siege")));
            Assert.Null(s.ArmyFor("siege")); // 빈 군단은 그 지형 기본으로 안 고름
            Assert.True(r.Apply(s, PlayerActionRunner.RemovePreset("army2")));
            Assert.Null(s.TerrainOf("army2"));
            Assert.Equal(new[] { null, "army3" }, s.ArmyKeys());
            Assert.Equal("army2", s.NextArmyKey());
        }

        [Fact(DisplayName = "R-174 · R-175 군단에서 장수를 바꾸면 병종 · 인원도 그 장수 부대로 (맞바꾼 군단도), 부대 없는 장수는 칸이 빈다")]
        public void SwapFollowsUnit()
        {
            var s = Kit.Veteran();
            var ed = new FormationEditor(Kit.D, s);
            string g0 = ed.Draft[0].GeneralId, g1 = ed.Draft[1].GeneralId;
            var u0 = GeneralUnits.Of(s, g0); var u1 = GeneralUnits.Of(s, g1);
            ed.SetGeneral(0, g1);
            Assert.Equal((u1.UnitId, u1.Troops), (ed.Draft[0].Picks[0].UnitId, ed.Draft[0].Picks[0].Troops));
            Assert.Equal((u0.UnitId, u0.Troops), (ed.Draft[1].Picks[0].UnitId, ed.Draft[1].Picks[0].Troops));
            string free = s.Generals.Select(g => g.GeneralId).First(id => ed.Draft.All(c => c.GeneralId != id));
            s.GeneralUnits[free] = new GeneralUnit { UnitId = null, Troops = 0 };
            Assert.False(ed.HasUnit(free));
            ed.SetGeneral(0, free);
            Assert.Empty(ed.Draft[0].Picks);
        }
    }
}
