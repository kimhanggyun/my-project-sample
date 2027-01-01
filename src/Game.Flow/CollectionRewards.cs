using System.Collections.Generic;
using Game.Campaign;
using Game.Data.Defs;

namespace Game.Flow
{
    /// <summary>수집 보상 한 줄 (등급 하나).</summary>
    public sealed class CollectionProgress
    {
        public string Grade { get; internal set; }
        /// <summary>그 등급에서 모은 장수 · 전체 장수.</summary>
        public int Owned { get; internal set; }
        public int Total { get; internal set; }
        /// <summary>다음에 받을 단계 (다 받았으면 null).</summary>
        public CollectionStep Next { get; internal set; }
        public bool CanClaim => Next != null && Owned >= Next.Count;
    }

    /// <summary>
    /// 장수 도감 수집 보상 (R-215): 등급마다 정한 수의 장수를 모으면 자원. 단계는 차례로 하나씩 받고, 받은 단계 수는 세이브에 남는다.
    /// 나(닉네임 장수)는 세지 않는다. 행동 codex.collect — 서버도 같은 코드.
    /// </summary>
    public static class CollectionRewards
    {
        public static List<CollectionProgress> Progress(DefinitionSet defs, CampaignState state)
        {
            var owned = new Dictionary<string, int>();
            var total = new Dictionary<string, int>();
            foreach (var g in defs.Generals.Values) if (!AvatarGeneral.IsAvatar(g.Id)) Add(total, g.Grade);
            foreach (var g in state.Generals)
                if (!AvatarGeneral.IsAvatar(g.GeneralId) && defs.Generals.TryGetValue(g.GeneralId, out var d)) Add(owned, d.Grade);
            var list = new List<CollectionProgress>();
            foreach (var (grade, steps) in defs.Collection.Grades)
            {
                int at = state.CollectionClaimed.TryGetValue(grade, out var c) ? c : 0;
                list.Add(new CollectionProgress
                {
                    Grade = grade,
                    Owned = owned.TryGetValue(grade, out var o) ? o : 0,
                    Total = total.TryGetValue(grade, out var t) ? t : 0,
                    Next = at < steps.Count ? steps[at] : null,
                });
            }
            return list;
        }

        /// <summary>그 등급의 다음 단계 하나를 받는다. 모자라거나 다 받았거나 모르는 등급이면 null (아무것도 안 바뀜).</summary>
        public static CollectionStep Claim(DefinitionSet defs, CampaignState state, string grade)
        {
            foreach (var p in Progress(defs, state))
            {
                if (p.Grade != grade) continue;
                if (!p.CanClaim) return null;
                new Game.Economy.Wallet(state.Wallet).Add(p.Next.Resource, p.Next.Amount);
                state.CollectionClaimed[grade] = (state.CollectionClaimed.TryGetValue(grade, out var c) ? c : 0) + 1;
                return p.Next;
            }
            return null;
        }

        public static bool AnyReady(DefinitionSet defs, CampaignState state)
        {
            foreach (var p in Progress(defs, state)) if (p.CanClaim) return true;
            return false;
        }

        private static void Add(Dictionary<string, int> map, string key) => map[key] = (map.TryGetValue(key, out var n) ? n : 0) + 1;
    }
}
