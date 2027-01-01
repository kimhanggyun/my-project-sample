using System.Collections.Generic;
using Game.Data.Json;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    /// <summary>장수 병종 적성 규칙 (R-209, Rules/aptitude.json): 적성 종류(기본 병종 id, 화면 차례) · 등급마다 개수. 장수마다 가진 것은 GeneralDef.Aptitude.</summary>
    public sealed class AptitudeRules
    {
        public const string File = "aptitude.json";
        public static readonly AptitudeRules None = new AptitudeRules();

        public IReadOnlyList<string> Lines { get; private set; } = new List<string>();
        public IReadOnlyDictionary<string, int> CountByGrade { get; private set; } = new Dictionary<string, int>();

        public static AptitudeRules From(JObject o)
        {
            const string c = "aptitude.json";
            var counts = new Dictionary<string, int>();
            foreach (var p in JsonUtil.RequireObject(o, "countByGrade", c).Properties()) counts[p.Name] = p.Value.Value<int>();
            return new AptitudeRules { Lines = JsonUtil.StringList(o, "lines"), CountByGrade = counts };
        }

        /// <summary>그 병종의 적성 종류 (승급 병종은 맨 위 기본 병종), 적성이 없는 병종(특수병)은 null.</summary>
        public static string LineOf(DefinitionSet defs, string troopType)
        {
            string t = troopType;
            while (t != null && defs.TroopTypes.TryGetValue(t, out var d) && d.Parent != null) t = d.Parent;
            foreach (var l in defs.Aptitudes.Lines) if (l == t) return l;
            return null;
        }

        /// <summary>
        /// 일기토에서 쓰는 무기의 종류 (2027-01-01 사용자: 장수 특성대로, 보이는 것만): 적성 하나 = 그것, 여럿이면 이끄는 부대와 같은 것 (없으면 첫째).
        /// 적성이 없는 장수는 부대의 것, 그것도 없으면 보병.
        /// </summary>
        public static string WeaponLine(DefinitionSet defs, string generalId, string ledTroopType)
        {
            string led = LineOf(defs, ledTroopType);
            if (generalId == null || !defs.Generals.TryGetValue(generalId, out var g) || g.Aptitude.Count == 0) return led ?? "infantry";
            foreach (var a in g.Aptitude) if (a == led) return a;
            return g.Aptitude[0];
        }

        /// <summary>그 장수가 그 병종을 이끌면 적성 가산점을 받나.</summary>
        public static bool Matches(DefinitionSet defs, string generalId, string troopType)
        {
            string line = LineOf(defs, troopType);
            if (line == null || generalId == null || !defs.Generals.TryGetValue(generalId, out var g)) return false;
            foreach (var a in g.Aptitude) if (a == line) return true;
            return false;
        }
    }
}
