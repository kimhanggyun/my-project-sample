using System.Linq;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Campaign.Save;
using Game.Flow;
using Game.Foundation.Save;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>군단별 편성 (formation.md 4장, story.md 출진 준비, verification R-35 · R-175: 상황별 → 번호 군단).</summary>
    public class FormationPresetTests
    {
        [Fact(DisplayName = "기본 편성은 지울 수 없고, 빈 편성은 저장되지 않는다")]
        public void Guards()
        {
            var state = Kit.Veteran();
            Assert.False(new FormationEditor(Kit.D, state).RemovePreset());
            var ed = new FormationEditor(Kit.D, state, "army2");
            while (ed.Draft.Count > 0) ed.RemoveCorps(0);
            Assert.False(ed.Apply());
            Assert.False(state.CompositionPresets.ContainsKey("army2"));
        }

        [Fact(DisplayName = "세이브 v4: 군단별 편성이 저장·복원되고, v3 세이브는 빈 군단별 편성으로 불러온다")]
        public void SaveAndMigrate()
        {
            var store = new InMemorySaveStore();
            var saves = new CampaignSaveService(store);
            var state = Kit.Veteran();
            var ed = new FormationEditor(Kit.D, state, "army2");
            ed.RemoveCorps(2);
            Assert.True(ed.Apply());
            saves.Save(state);
            var back = saves.Load();
            Assert.Equal(2, back.CompositionPresets["army2"].Count);
            Assert.Equal(state.CompositionPresets["army2"][0].GeneralId, back.CompositionPresets["army2"][0].GeneralId);

            var old = JObject.Parse(store.Read(CampaignSaveService.DefaultKey));
            old["version"] = 3;
            ((JObject)old["campaign"]).Remove("CompositionPresets");
            store.Write(CampaignSaveService.DefaultKey, old.ToString());
            var migrated = saves.Load();
            Assert.Empty(migrated.CompositionPresets);
            Assert.Equal(state.Compositions.Count, migrated.Compositions.Count);
        }

        [Fact(DisplayName = "상황 목록은 데이터 (campaign.json formationSituations), 이름 문구가 있다")]
        public void SituationsData()
        {
            Assert.Contains("field", Kit.D.Campaign.FormationSituations);
            foreach (var s in Kit.D.Campaign.FormationSituations) Assert.True(Kit.D.Strings.ContainsKey("situation." + s), s);
        }
    }
}
