using System;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Foundation.Math;

namespace Game.Flow
{
    // 디자인 시안(docs/design/mockups 05)이 쓰는 값 — 화면은 이것을 그리기만 한다 (2026-11-14).

    /// <summary>장수 탭 정렬 기준 (시안 05).</summary>
    public static class GeneralSorts
    {
        public const string Grade = "grade";
        public const string Level = "level";
        public const string Ready = "ready";
        public static readonly IReadOnlyList<string> All = new[] { Grade, Level, Ready };
    }

    /// <summary>장수 탭 (시안 05): 정렬, 장수마다 할 일 점.</summary>
    public static class GeneralRoster
    {
        /// <summary>등급 순위 (gacha.json grades 순서, 뒤가 높음). 모르는 등급은 −1.</summary>
        public static int GradeRank(DefinitionSet defs, string generalId)
        {
            if (!defs.Generals.TryGetValue(generalId, out var g)) return -1;
            foreach (var gr in defs.Gacha.Grades) if (gr.Id == g.Grade) return gr.Rank;
            return -1;
        }

        /// <summary>닉네임 장수(나)를 맨 앞으로, 나머지는 차례 그대로 (R-182, 2026-12-03 사용자: 내 부대는 늘 맨 위).</summary>
        public static List<GeneralState> MineFirst(IEnumerable<GeneralState> generals)
        {
            var list = new List<GeneralState>();
            foreach (var g in generals) if (g.GeneralId == AvatarGeneral.GeneralId) list.Add(g);
            foreach (var g in generals) if (g.GeneralId != AvatarGeneral.GeneralId) list.Add(g);
            return list;
        }

        /// <summary>그 등급 장수만 (null · 빈 값 = 전체). 차례는 그대로.</summary>
        public static List<GeneralState> OfGrade(DefinitionSet defs, IEnumerable<GeneralState> generals, string grade)
        {
            var list = new List<GeneralState>();
            foreach (var g in generals)
                if (string.IsNullOrEmpty(grade) || (defs.Generals.TryGetValue(g.GeneralId, out var d) && d.Grade == grade)) list.Add(g);
            return list;
        }

        /// <summary>부대가 편성된 장수만 (has) 또는 부대가 없는 장수만. 깃발에 파견 나간 장수는 부대가 깃발에 있으므로 편성 (2026-12-31).</summary>
        public static List<GeneralState> WithUnit(CampaignState s, IEnumerable<GeneralState> generals, ICollection<string> onFlags, bool has)
        {
            var list = new List<GeneralState>();
            foreach (var g in generals)
            {
                var u = GeneralUnits.Of(s, g.GeneralId);
                bool any = (onFlags != null && onFlags.Contains(g.GeneralId)) || (u?.UnitId != null && u.Troops > 0 && s.FindUnit(u.UnitId) != null);
                if (any == has) list.Add(g);
            }
            return list;
        }

        /// <summary>
        /// 정렬한 사본. 닉네임 장수(나)는 어느 기준이든 맨 앞 (R-182). 그다음 grade = 등급(높은 순) → 레벨(높은 순) → 이름 id. level = 레벨 → 등급 → id.
        /// ready = 출전 가능 먼저 → 등급 → 레벨 → id. 모르는 기준은 grade.
        /// </summary>
        public static List<GeneralState> Sorted(DefinitionSet defs, IEnumerable<GeneralState> generals, string by)
        {
            var list = new List<GeneralState>(generals);
            int Cmp(GeneralState a, GeneralState b)
            {
                bool ma = a.GeneralId == AvatarGeneral.GeneralId, mb = b.GeneralId == AvatarGeneral.GeneralId;
                if (ma != mb) return ma ? -1 : 1;
                int ga = GradeRank(defs, a.GeneralId), gb = GradeRank(defs, b.GeneralId);
                int byGrade = gb.CompareTo(ga), byLevel = b.Level.CompareTo(a.Level);
                int byId = string.CompareOrdinal(a.GeneralId, b.GeneralId);
                switch (by)
                {
                    case GeneralSorts.Level: return byLevel != 0 ? byLevel : byGrade != 0 ? byGrade : byId;
                    case GeneralSorts.Ready:
                        int ra = a.Status == GeneralStatus.Available ? 0 : 1, rb = b.Status == GeneralStatus.Available ? 0 : 1;
                        return ra != rb ? ra.CompareTo(rb) : byGrade != 0 ? byGrade : byLevel != 0 ? byLevel : byId;
                    default: return byGrade != 0 ? byGrade : byLevel != 0 ? byLevel : byId;
                }
            }
            list.Sort(Cmp);
            return list;
        }

        /// <summary>그 장수에게 할 일이 있나 (카드 빨간 점): 가진 스킬북으로 지금 배울 수 있는 스킬, 또는 한계 돌파 가능. 탭 할 일 점(TabAlerts)과 같은 조건.</summary>
        public static bool NeedsAttention(DefinitionSet defs, CampaignState s, string generalId)
        {
            if (new LimitBreakService(defs).Check(s, generalId) == LimitBreakService.Ok) return true;
            var books = new SkillBookService(defs);
            foreach (var kv in s.SkillBooks)
                if (kv.Value > 0 && books.Check(s, generalId, kv.Key) == LearnCheck.Ok) return true;
            return false;
        }
    }
}
