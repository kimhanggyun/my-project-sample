namespace Game.Economy
{
    /// <summary>군량 계산 (verification R-8 전리품). 전투 중 소비(R-6) · 출진 지참(R-7)은 없앰 (2026-12-08).</summary>
    public static class SupplyCalculator
    {
        /// <summary>
        /// R-8: 퇴각한 적 군단의 군량. 가져감 = 남은 군량 × 퇴각 시 병력 ÷ 출전 병력 (내림), 나머지 몰수.
        /// 궤멸·포로 군단은 전량 몰수.
        /// </summary>
        public static (long keep, long confiscated) RetreatSplit(long remainingSupply, long troopsAtRetreat, long troopsAtStart, bool destroyedOrCaptured)
        {
            if (remainingSupply <= 0) return (0, 0);
            if (destroyedOrCaptured || troopsAtStart <= 0 || troopsAtRetreat <= 0) return (0, remainingSupply);
            long survivors = System.Math.Min(troopsAtRetreat, troopsAtStart);
            long keep = checked(remainingSupply * survivors) / troopsAtStart;
            return (keep, remainingSupply - keep);
        }
    }
}
