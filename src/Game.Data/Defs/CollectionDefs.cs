using System.Collections.Generic;
using Game.Data.Json;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    /// <summary>수집 보상 한 단계: 그 등급 장수를 count명 모으면 자원.</summary>
    public sealed class CollectionStep
    {
        public int Count { get; internal set; }
        public string Resource { get; internal set; }
        public long Amount { get; internal set; }
    }

    /// <summary>장수 도감 수집 보상 (Rules/collection.json, R-215): 등급마다 단계. 파일이 없으면 수집 보상 없음.</summary>
    public sealed class CollectionRules
    {
        public const string File = "collection.json";
        public static readonly CollectionRules None = new CollectionRules();

        /// <summary>등급 id (화면 차례) → 단계 (작은 수부터).</summary>
        public IReadOnlyList<(string grade, IReadOnlyList<CollectionStep> steps)> Grades { get; private set; } = new List<(string, IReadOnlyList<CollectionStep>)>();

        public IReadOnlyList<CollectionStep> StepsOf(string grade)
        {
            foreach (var g in Grades) if (g.grade == grade) return g.steps;
            return null;
        }

        public static CollectionRules From(JObject o, GachaRules gacha)
        {
            var list = new List<(string, IReadOnlyList<CollectionStep>)>();
            var seen = new HashSet<string>();
            foreach (var t in o["grades"] as JArray ?? throw new DataException(File + ": grades가 없습니다."))
            {
                var g = (JObject)t;
                string id = JsonUtil.RequireString(g, "grade", File), c = File + "." + id;
                if (gacha.Grade(id) == null) throw new DataException(File + ": 없는 등급 '" + id + "'.");
                if (!seen.Add(id)) throw new DataException(File + ": 등급 '" + id + "'가 두 번.");
                var steps = new List<CollectionStep>();
                foreach (var st in g["steps"] as JArray ?? throw new DataException(c + ": steps가 없습니다."))
                {
                    var so = (JObject)st;
                    var s = new CollectionStep { Count = (int)JsonUtil.RequireLong(so, "count", c), Resource = JsonUtil.RequireString(so, "resource", c), Amount = JsonUtil.RequireLong(so, "amount", c) };
                    if (s.Count <= (steps.Count == 0 ? 0 : steps[steps.Count - 1].Count)) throw new DataException(c + ": count는 커지는 차례로.");
                    if (s.Amount <= 0) throw new DataException(c + ": amount는 1 이상.");
                    steps.Add(s);
                }
                list.Add((id, steps));
            }
            return new CollectionRules { Grades = list };
        }
    }
}
