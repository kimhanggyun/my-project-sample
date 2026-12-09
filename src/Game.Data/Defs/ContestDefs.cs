using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    /// <summary>
    /// 대결 정의 (contests.json: 일기토·논쟁 — 지금은 대전연습에서만, battle.md 2.7.7). 행동마다 기본 행동(as)이 있고,
    /// 결과표 outcomes[나의 기본 행동][상대의 기본 행동] = 나에게 일어나는 일 목록.
    /// </summary>
    public sealed class ContestDef
    {
        public const string Special = "special";

        public string Id { get; internal set; }
        public string Flag { get; internal set; }
        public string Stat { get; internal set; }
        public string ResourceKey { get; internal set; }
        public string ChargeKey { get; internal set; }
        public Fix Start { get; internal set; }
        public int MaxRounds { get; internal set; }
        public Fix BaseDamage { get; internal set; }
        public Fix SpecialDamage { get; internal set; }
        public Fix SpecialCharge { get; internal set; }
        public int VariancePct { get; internal set; }
        public Fix CritChance { get; internal set; }
        public Fix CritMultiplier { get; internal set; }
        public Fix StatInfluencePctPerPoint { get; internal set; }
        public Fix StatInfluenceMaxPct { get; internal set; }
        /// <summary>행동 id (화면 순서).</summary>
        public IReadOnlyList<ContestActionDef> Actions { get; internal set; }
        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<SkillPart>>> Outcomes { get; internal set; }

        /// <summary>기운(charge)이 이만큼일 때 고를 수 있는 행동 id (필살은 기운이 가득 찼을 때만).</summary>
        public List<string> AvailableFor(Fix charge)
        {
            var list = new List<string>();
            foreach (var a in Actions)
                if (!a.RequiresFullCharge || charge >= SpecialCharge) list.Add(a.Id);
            return list;
        }

        public ContestActionDef Action(string id)
        {
            foreach (var a in Actions) if (a.Id == id) return a;
            return null;
        }


        internal static List<ContestDef> LoadAll(JObject doc)
        {
            var raw = new Dictionary<string, JObject>();
            var order = new List<string>();
            foreach (JObject c in (JArray)doc["contests"])
            {
                string id = JsonUtil.RequireString(c, "id", "contests");
                if (raw.ContainsKey(id)) throw new DataException($"contests.json: id '{id}'가 중복됩니다.");
                raw[id] = c;
                order.Add(id);
            }
            var list = new List<ContestDef>();
            foreach (var id in order) list.Add(From(raw[id], raw));
            return list;
        }

        private static ContestDef From(JObject o, Dictionary<string, JObject> all)
        {
            string id = JsonUtil.RequireString(o, "id", "contests");
            string c = "contests." + id;
            var actions = new List<ContestActionDef>();
            foreach (JObject a in (JArray)o["actions"])
                actions.Add(new ContestActionDef
                {
                    Id = JsonUtil.RequireString(a, "id", c + ".actions"),
                    NameKey = JsonUtil.RequireString(a, "nameKey", c + ".actions"),
                    Base = a.Value<string>("as") ?? a.Value<string>("id"),
                    RequiresFullCharge = a.Value<bool?>("requiresFullCharge") ?? false,
                });
            JObject outcomesObj = o["outcomes"] as JObject;
            if (outcomesObj == null)
            {
                string from = JsonUtil.RequireString(o, "outcomesFrom", c);
                if (!all.TryGetValue(from, out var src) || !(src["outcomes"] is JObject so))
                    throw new DataException($"{c}.outcomesFrom: 결과표가 있는 대결 '{from}'이 없습니다.");
                outcomesObj = so;
            }
            var outcomes = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<SkillPart>>>();
            foreach (var mine in outcomesObj.Properties())
            {
                var row = new Dictionary<string, IReadOnlyList<SkillPart>>();
                foreach (var theirs in ((JObject)mine.Value).Properties())
                {
                    var parts = new List<SkillPart>();
                    foreach (JObject e in (JArray)theirs.Value)
                        parts.Add(new SkillPart(JsonUtil.RequireString(e, "type", c + ".outcomes"), e, c + ".outcomes." + mine.Name + "." + theirs.Name));
                    row[theirs.Name] = parts;
                }
                outcomes[mine.Name] = row;
            }
            return new ContestDef
            {
                Id = id,
                Flag = JsonUtil.RequireString(o, "flag", c),
                Stat = JsonUtil.RequireString(o, "stat", c),
                ResourceKey = JsonUtil.RequireString(o, "resourceKey", c),
                ChargeKey = JsonUtil.RequireString(o, "chargeKey", c),
                Start = JsonUtil.RequireFix(o, "start", c),
                MaxRounds = (int)JsonUtil.RequireLong(o, "maxRounds", c),
                BaseDamage = JsonUtil.RequireFix(o, "baseDamage", c),
                SpecialDamage = JsonUtil.RequireFix(o, "specialDamage", c),
                SpecialCharge = JsonUtil.RequireFix(o, "specialEnergy", c),
                VariancePct = (int)JsonUtil.RequireLong(o, "variancePct", c),
                CritChance = JsonUtil.RequireFix(o, "critChance", c),
                CritMultiplier = JsonUtil.RequireFix(o, "critMultiplier", c),
                StatInfluencePctPerPoint = JsonUtil.RequireFix(o, "statInfluencePctPerPoint", c),
                StatInfluenceMaxPct = JsonUtil.RequireFix(o, "statInfluenceMaxPct", c),
                Actions = actions,
                Outcomes = outcomes,
            };
        }
    }

    public sealed class ContestActionDef
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        /// <summary>결과표에서 쓰는 기본 행동 (attack, evade, charge, bow, retreat, special).</summary>
        public string Base { get; internal set; }
        /// <summary>기운(통찰)이 가득 찼을 때만 고를 수 있다 (필살·세뇌).</summary>
        public bool RequiresFullCharge { get; internal set; }
    }

    /// <summary>AI 수치 (ai.json): 대결(연습 대결)에서 AI가 행동을 고르는 가중치. 옛 전투 AI의 난이도 · 위임 · 스킬 수치는 읽는 곳이 없어 지웠다 (2026-12-09).</summary>
    public sealed class AiRules
    {
        public IReadOnlyDictionary<string, int> ContestBaseWeights { get; internal set; }
        public int ContestFullChargeSpecialWeight { get; internal set; }
        public Fix ContestLowResourceAtOrBelow { get; internal set; }
        public int ContestLowResourceRetreatBonus { get; internal set; }
        public int ContestLowResourceEvadeBonus { get; internal set; }
        public int ContestOpponentFullChargeBowBonus { get; internal set; }
        public int ContestOpponentFullChargeRetreatBonus { get; internal set; }
        /// <summary>성향 → 기본 행동 → 가중치 가감.</summary>
        public IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> ContestTemperamentBonus { get; internal set; }

        internal static AiRules From(JObject o)
        {
            const string c = "ai";
            var ct = JsonUtil.RequireObject(o, "contest", c);
            var weights = new Dictionary<string, int>();
            foreach (var p in JsonUtil.RequireObject(ct, "baseWeights", c + ".contest").Properties()) weights[p.Name] = p.Value.Value<int>();
            var temp = new Dictionary<string, IReadOnlyDictionary<string, int>>();
            foreach (var p in JsonUtil.RequireObject(ct, "temperamentBonus", c + ".contest").Properties())
            {
                var row = new Dictionary<string, int>();
                foreach (var q in ((JObject)p.Value).Properties()) row[q.Name] = q.Value.Value<int>();
                temp[p.Name] = row;
            }
            return new AiRules
            {
                ContestBaseWeights = weights,
                ContestFullChargeSpecialWeight = (int)JsonUtil.RequireLong(ct, "fullChargeSpecialWeight", c),
                ContestLowResourceAtOrBelow = JsonUtil.RequireFix(ct, "lowResourceAtOrBelow", c),
                ContestLowResourceRetreatBonus = (int)JsonUtil.RequireLong(ct, "lowResourceRetreatBonus", c),
                ContestLowResourceEvadeBonus = (int)JsonUtil.RequireLong(ct, "lowResourceEvadeBonus", c),
                ContestOpponentFullChargeBowBonus = (int)JsonUtil.RequireLong(ct, "opponentFullChargeBowBonus", c),
                ContestOpponentFullChargeRetreatBonus = (int)JsonUtil.RequireLong(ct, "opponentFullChargeRetreatBonus", c),
                ContestTemperamentBonus = temp,
            };
        }
    }
}
