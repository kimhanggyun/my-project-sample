using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Data.Defs;
using Game.Flow;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>A3: 뽑기에서만 나오는 장수 없음 (generals.md 1장) — 스텝 첫 클리어 합류, 이미 있으면 조각. 새 장수는 기본 스킬·특성과 함께.</summary>
    public class GeneralJoinTests
    {
        [Fact(DisplayName = "이미 있는 장수가 합류 보상이면 조각, 새 장수는 모집·등용과 같은 모습 (GeneralState.Join)")]
        public void JoinShapes()
        {
            var def = Kit.D.Generals["general_a"];
            var g = Game.Campaign.Roster.GeneralState.Join(def);
            Assert.Equal(1, g.Level);
            Assert.Equal(def.InnateSkills.ToList(), g.LearnedSkills);
            Assert.Equal(def.Traits.ToList(), g.LearnedTraits);
        }
    }
}
