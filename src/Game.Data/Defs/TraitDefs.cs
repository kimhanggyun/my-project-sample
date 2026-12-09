using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    public sealed class TraitDef
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        public string DescKey { get; internal set; }
    }

    /// <summary>특성 정의 (Rules/traits.json): 이름 · 설명 키. 읽을 때 검사: id 겹침. 효과 수치(R-67, 지운 규칙)는 적용하는 전투 코드가 없어 지웠다 (2026-12-09) — 지금 특성은 이름표로만 보인다.</summary>
    public sealed class TraitRules
    {
        public const string File = "traits.json";
        public static readonly TraitRules None = new TraitRules();

        public IReadOnlyDictionary<string, TraitDef> Traits { get; private set; } = new Dictionary<string, TraitDef>();

        public static TraitRules From(JObject o)
        {
            const string c = "traits.json";
            var map = new Dictionary<string, TraitDef>();
            if (!(o["traits"] is JArray arr)) throw new DataException(c + ".traits: 배열이 필요합니다.");
            foreach (JObject t in arr)
            {
                string id = JsonUtil.RequireString(t, "id", c);
                if (map.ContainsKey(id)) throw new DataException($"{c}: 특성 id '{id}'가 겹칩니다.");
                map[id] = new TraitDef { Id = id, NameKey = t.Value<string>("nameKey") ?? "trait." + id, DescKey = t.Value<string>("descKey") ?? "trait." + id + ".desc" };
            }
            return new TraitRules { Traits = map };
        }
    }
}
