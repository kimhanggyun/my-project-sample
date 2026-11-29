using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Flow;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>R-75 전체 난이도 설정·어려움(사령관 협공).</summary>
    public class DifficultyTests
    {
        [Fact(DisplayName = "설정은 스텝 난이도를 차례에서 한 칸 옮긴다 (끝을 넘지 않음), 보통은 그대로")]
        public void Shift()
        {
            var ai = Kit.D.Ai;
            Assert.Equal("normal", ai.Shift("normal", "normal"));
            Assert.Equal("hard", ai.Shift("normal", "hard"));
            Assert.Equal("easy", ai.Shift("normal", "easy"));
            Assert.Equal("easy", ai.Shift("easy", "easy"));
            Assert.Equal("hard", ai.Shift("hard", "hard"));
            Assert.Equal("normal", ai.Shift("normal", null));
            Assert.True(ai.Difficulties["hard"].Coordinate);
            Assert.False(ai.Difficulties["normal"].Coordinate);
        }

    }
}
