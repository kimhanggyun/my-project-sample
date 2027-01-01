using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    /// <summary>연습 대결 상대 하나 (대결 능력치 하나로 겨룬다: 일기토는 무력, 논쟁은 지략 자리에).</summary>
    public sealed class PracticeOpponentDef
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        public Fix Stat { get; internal set; }
        public string Temperament { get; internal set; }
        /// <summary>이기면 받는 점수 (1 이상).</summary>
        public long Points { get; internal set; }
        /// <summary>얼굴로 쓸 장수 id (없으면 기본 그림).</summary>
        public string Face { get; internal set; }
    }

    /// <summary>
    /// 연습 대결 (Rules/practice.json, R-59). 읽을 때 검사: 상대 id가 겹치지 않음, 성향이 있음, 점수는 1 이상.
    /// 파일이 없으면 연습 대결 없음.
    /// </summary>
    public sealed class PracticeRules
    {
        public const string File = "practice.json";
        public static readonly PracticeRules None = new PracticeRules();

        /// <summary>하루(서버 시각 기준) 연습 횟수 상한. 0이면 제한 없음.</summary>
        public int DailyLimit { get; private set; }
        public IReadOnlyList<PracticeOpponentDef> Opponents { get; private set; } = new List<PracticeOpponentDef>();
        public bool Enabled => Opponents.Count > 0;

        public PracticeOpponentDef Opponent(string id)
        {
            foreach (var o in Opponents) if (o.Id == id) return o;
            return null;
        }

        public static PracticeRules From(JObject o, IReadOnlyDictionary<string, TemperamentDef> temperaments)
        {
            var r = new PracticeRules { DailyLimit = (int)(o.Value<long?>("dailyLimit") ?? 0) };
            if (r.DailyLimit < 0) throw new DataException(File + ": dailyLimit는 0 이상.");
            var list = new List<PracticeOpponentDef>();
            foreach (JObject x in (JArray)o["opponents"] ?? new JArray())
            {
                var d = new PracticeOpponentDef
                {
                    Id = JsonUtil.RequireString(x, "id", File),
                    NameKey = JsonUtil.RequireString(x, "nameKey", File),
                    Stat = JsonUtil.RequireFix(x, "stat", File),
                    Temperament = JsonUtil.RequireString(x, "temperament", File),
                    Points = JsonUtil.RequireLong(x, "points", File),
                    Face = x.Value<string>("face"),
                };
                if (list.Exists(p => p.Id == d.Id)) throw new DataException($"{File}: 상대 '{d.Id}'가 겹칩니다.");
                if (d.Points < 1) throw new DataException($"{File}: 상대 '{d.Id}'의 points는 1 이상.");
                if (!temperaments.ContainsKey(d.Temperament)) throw new DataException($"{File}: 상대 '{d.Id}'의 성향 '{d.Temperament}'이 없습니다.");
                list.Add(d);
            }
            r.Opponents = list;
            return r;
        }
    }
}
