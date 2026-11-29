using Game.Campaign;
using Game.Flow;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>E21 탭 알림 빨간 점: 할 일이 있는 탭.</summary>
    public class TabAlertTests
    {
        [Fact(DisplayName = "부대 돌보기: 부상병이 생기면 점")]
        public void CareWhenWounded()
        {
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var s = StartingKitService.CreateNewGame(Kit.D);
            s.Units[0].Wounded = 100;
            Assert.Contains("care", TabAlerts.Compute(Kit.D, s, flow, 0));
        }
    }
}
