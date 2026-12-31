using Game.Data.Rules;

namespace Game.Campaign.Troops
{
    /// <summary>전투 손실 → 부상·사망 (verification R-9). 부상 = 손실 × 부상 비율(내림), 사망 = 나머지. 응급 치료로 살린 병력(saved)은 먼저 모두 부상, 나머지 손실에 비율 (R-206).</summary>
    public static class CasualtySplitter
    {
        public static (long wounded, long dead) Split(BalanceData b, long losses, bool woundedRecoveryEnabled, long saved = 0)
        {
            if (losses <= 0) return (0, 0);
            if (!woundedRecoveryEnabled) return (0, losses);
            saved = System.Math.Max(0, System.Math.Min(saved, losses));
            long wounded = saved + (b.WoundedRatio * (losses - saved)).FloorToLong();
            return (wounded, losses - wounded);
        }
    }
}
