namespace Game.Campaign.Roster
{
    /// <summary>
    /// 대결 점수제 이전 세이브 (R-59, 2027-01-01 사용자 "점수제로"): 그때까지의 1승을 1점으로 옮기고, 이미 받은 100승 보상은 100점 보상으로 적어
    /// 같은 보상을 두 번 받지 않게 한다. 이미 전적으로 맹장을 얻은 장수가 있으면 도감도 연다 (찾은 때는 모름), 없앤 숨은 보상은 도감 기록에서 뺀다 (얻은 특성은 그대로).
    /// 두 번째부터는 아무것도 안 한다 (읽을 때마다 불러도 됨).
    /// </summary>
    public static class ContestPoints
    {
        private const string VictorKey = "duel#1:duelWinLossDiff", Victor = "secret_duel_victor", Retired = "secret_no_archers";
        private static readonly string[] Tracks = { "duel", "debate" };

        public static bool Apply(CampaignState s)
        {
            if (s == null) return false;
            bool changed = false;
            foreach (var g in s.Generals)
                foreach (var t in Tracks)
                {
                    if (g.Records.ContainsKey(t + "Points") || !g.Records.TryGetValue(t + "Wins", out var wins) || wins <= 0) continue;
                    g.Records[t + "Points"] = wins;
                    string old = t + "#0:" + t + "Wins";
                    if (g.GrantedRewards.TryGetValue(old, out var n)) { g.GrantedRewards[t + "#0:" + t + "Points"] = n; g.GrantedRewards.Remove(old); }
                    changed = true;
                }
            foreach (var g in s.Generals)
                if (g.GrantedRewards.ContainsKey(VictorKey) && !s.FoundSecrets.Contains(Victor))
                {
                    s.FoundSecrets.Add(Victor);
                    s.SecretFinds[Victor] = new SecretFind { GeneralId = g.GeneralId };
                    changed = true;
                }
            if (s.FoundSecrets.Remove(Retired)) { s.SecretFinds.Remove(Retired); changed = true; }
            return changed;
        }
    }
}
