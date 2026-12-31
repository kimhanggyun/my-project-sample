using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    // 전투용 정의 데이터 (Rules/combat.json — 포로 수치만, terrainRules.json, troopCounters.json, temperaments.json, Maps/*.json).
    // 모두 읽기 전용.

    /// <summary>진형 칸 위치 (장수 기준, 칸 단위. x = 오른쪽, y = 앞쪽).</summary>
    public readonly struct SlotOffset
    {
        public readonly Fix X;
        public readonly Fix Y;
        public SlotOffset(Fix x, Fix y) { X = x; Y = y; }
    }

    /// <summary>
    /// 옛 전투 수치 가운데 남긴 것 (combat.json): 포로 (R-66 — 구현 전). 포로 기능을 미뤄 수치만 남겨 둔다 — 지금 읽는 규칙 코드는 없다.
    /// 나머지 옛 전투 수치 (피해 · 사기 · 시야 · 불 · 명령 · 규율 …)는 읽는 곳이 없어 지웠다 (2026-12-06 검토 6-17). 지금 전투 수치는 crowd.json (CrowdRules).
    /// </summary>
    public sealed class CombatRules
    {
        public Fix CaptureCheckEverySec { get; private set; }
        public Fix CaptureEncircleRadius { get; private set; }
        public int CaptureSectors { get; private set; }
        public Fix CaptureSectorRatio { get; private set; }
        public long CaptureAllyTroopsAtOrBelow { get; private set; }
        public Fix CapturePressurePerSecond { get; private set; }
        public Fix CaptureEscapePerMightPoint { get; private set; }
        public Fix NearbyMoraleRadius { get; private set; }
        public Fix NearbyMoraleDrop { get; private set; }
        public Fix DuelCaptureChance { get; private set; }
        /// <summary>태그 → 포위 포로 압력 배율 (combat.json tagEffects). 없으면 1.</summary>
        public IReadOnlyDictionary<string, Fix> TagCapturePressureMultiplier { get; private set; } = new Dictionary<string, Fix>();

        private static Dictionary<string, Fix> TagEffect(JObject o, string key, string c)
        {
            var map = new Dictionary<string, Fix>();
            if (!(o["tagEffects"] is JObject te)) return map;
            foreach (var p in te.Properties())
            {
                if (!(p.Value is JObject e) || e[key] == null) continue;
                var v = JsonUtil.RequireFix(e, key, c + ".tagEffects." + p.Name);
                if (v < Fix.Zero) throw new DataException($"{c}.tagEffects.{p.Name}.{key}는 0 이상.");
                map[p.Name] = v;
            }
            return map;
        }

        public static CombatRules From(JObject o)
        {
            const string c = "combat";
            var cap = JsonUtil.RequireObject(o, "capture", c);
            return new CombatRules
            {
                CaptureCheckEverySec = JsonUtil.RequireFix(cap, "checkEverySec", c + ".capture"),
                CaptureEncircleRadius = JsonUtil.RequireFix(cap, "encircleRadius", c + ".capture"),
                CaptureSectors = (int)JsonUtil.RequireLong(cap, "sectors", c + ".capture"),
                CaptureSectorRatio = JsonUtil.RequireFix(cap, "sectorRatio", c + ".capture"),
                CaptureAllyTroopsAtOrBelow = JsonUtil.RequireLong(cap, "allyTroopsAtOrBelow", c + ".capture"),
                CapturePressurePerSecond = JsonUtil.RequireFix(cap, "pressurePerSecond", c + ".capture"),
                CaptureEscapePerMightPoint = JsonUtil.RequireFix(cap, "escapePerMightPoint", c + ".capture"),
                NearbyMoraleRadius = JsonUtil.RequireFix(cap, "nearbyMoraleRadius", c + ".capture"),
                NearbyMoraleDrop = JsonUtil.RequireFix(cap, "nearbyMoraleDrop", c + ".capture"),
                DuelCaptureChance = JsonUtil.RequireFix(cap, "duelCaptureChance", c + ".capture"),
                TagCapturePressureMultiplier = TagEffect(o, "capturePressureMultiplier", c),
            };
        }
    }

    /// <summary>지형 이동 규칙 하나 (terrainRules.json).</summary>
    public sealed class TerrainRuleDef
    {
        public const string AllTags = "*";

        public string Id { get; internal set; }
        public Fix Cost { get; internal set; }
        /// <summary>태그별 이동 비용. 여러 태그가 맞으면 가장 큰 값.</summary>
        public IReadOnlyDictionary<string, Fix> CostByTag { get; internal set; }
        /// <summary>진입 불가 태그. "*"는 모든 병종.</summary>
        public IReadOnlyList<string> Impassable { get; internal set; }
        public int Height { get; internal set; }
        /// <summary>이 지형과 바로 오갈 수 있는 이웃 지형 id (R-142, 비면 모두 — 예: 성벽 위는 계단 · 성벽 위에서만 오르내림).</summary>
        public IReadOnlyList<string> Connects { get; internal set; } = new List<string>();
        /// <summary>숨는 지형 (안의 부대는 가까이 가야 보이고, 복병을 칠 수 있다).</summary>
        public bool Conceals { get; internal set; }
        /// <summary>불이 붙는 지형 (화계).</summary>
        public bool Flammable { get; internal set; }
        /// <summary>다 타면 바뀌는 지형 id (예: burnt).</summary>
        public string BurnsTo { get; internal set; }
        public Fix BurnSec { get; internal set; }

        public bool BlocksEveryone
        {
            get
            {
                foreach (var t in Impassable) if (t == AllTags) return true;
                return false;
            }
        }

        /// <summary>물 (R-85): 배(naval)와 헤엄치는 병종(swimmer, R-208)만 다니고, 배는 물이 아닌 곳에 못 간다.</summary>
        public bool Water { get; internal set; }
        public const string NavalTag = "naval";
        /// <summary>헤엄치는 병종 (수군병, R-208): 물도 땅도 다닌다.</summary>
        public const string SwimmerTag = "swimmer";

        public bool Blocks(TroopTypeDef troop)
        {
            bool naval = troop.HasTag(NavalTag);
            if (Water) return !naval && !troop.HasTag(SwimmerTag);
            if (naval) return true;
            foreach (var t in Impassable)
                if (t == AllTags || troop.HasTag(t)) return true;
            return false;
        }

    }

    /// <summary>병종 상성 하나 (troopCounters.json): 공격 태그 → 방어 태그 %p.</summary>
    public sealed class TroopCounterRule
    {
        public string AttackerTag { get; internal set; }
        public string DefenderTag { get; internal set; }
        public Fix Pp { get; internal set; }
    }

    /// <summary>성향 (temperaments.json).</summary>
    public sealed class TemperamentDef
    {
        public string Id { get; internal set; }
        /// <summary>사기가 이 값 이하가 되면 퇴각한다.</summary>
        public Fix RetreatMorale { get; internal set; }
    }

    public sealed class SpawnDef
    {
        public Fix X { get; internal set; }
        public Fix Y { get; internal set; }
        /// <summary>"N", "S", "E", "W", "NE" …</summary>
        public string Facing { get; internal set; }
    }

    /// <summary>전장 맵 (Maps/&lt;id&gt;.json). 칸 (x, y): x는 오른쪽, y는 아래쪽(행 번호).</summary>
    public sealed class MapDef
    {
        public static readonly IReadOnlyList<string> Edges = new[] { "north", "south", "east", "west" };

        public string Id { get; internal set; }
        public string BattleType { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        private string[] _cells;
        public IReadOnlyDictionary<string, SpawnDef> Spawns { get; internal set; }
        public IReadOnlyDictionary<string, string> RetreatEdges { get; internal set; }

        public string TerrainAt(int x, int y) => _cells[y * Width + x];

        /// <summary>
        /// 높이 층 (선택, 샘플전투2 맵): 칸마다 0~9 (3 = 언덕 한 단). 없으면 null — 지형 규칙의 height를 쓴다.
        /// 계속 오르는 비탈 · 둔덕처럼 지형 종류와 따로 높이를 정할 때.
        /// </summary>
        private int[] _heights;
        public bool HasHeights => _heights != null;
        public int HeightAt(int x, int y) => _heights != null ? _heights[y * Width + x] : 0;
        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public IEnumerable<string> TerrainIds
        {
            get
            {
                var seen = new HashSet<string>();
                foreach (var c in _cells) if (seen.Add(c)) yield return c;
            }
        }

        public static MapDef Load(IDataSource source, string mapId) =>
            From(JsonUtil.ParseObject(source.ReadText("Maps/" + mapId + ".json")));

        public static MapDef From(JObject doc)
        {
            string id = JsonUtil.RequireString(doc, "id", "map");
            string c = "map." + id;
            var legend = new Dictionary<char, string>();
            foreach (var p in JsonUtil.RequireObject(doc, "legend", c).Properties())
            {
                if (p.Name.Length != 1) throw new DataException($"{c}.legend: 기호는 한 글자여야 합니다 ('{p.Name}').");
                legend[p.Name[0]] = p.Value.Value<string>();
            }
            var rows = JsonUtil.StringList(doc, "rows");
            if (rows.Count == 0) throw new DataException($"{c}.rows: 행이 없습니다.");
            int w = rows[0].Length;
            var cells = new string[w * rows.Count];
            for (int y = 0; y < rows.Count; y++)
            {
                if (rows[y].Length != w) throw new DataException($"{c}.rows[{y}]: 폭이 {w}가 아닙니다.");
                for (int x = 0; x < w; x++)
                {
                    if (!legend.TryGetValue(rows[y][x], out var terrain))
                        throw new DataException($"{c}.rows[{y}][{x}]: 범례에 없는 기호 '{rows[y][x]}'.");
                    cells[y * w + x] = terrain;
                }
            }
            int[] heights = null;
            if (doc["heights"] != null)
            {
                var hr = JsonUtil.StringList(doc, "heights");
                if (hr.Count != rows.Count) throw new DataException($"{c}.heights: 행 수가 rows와 다릅니다.");
                heights = new int[w * rows.Count];
                for (int y = 0; y < hr.Count; y++)
                {
                    if (hr[y].Length != w) throw new DataException($"{c}.heights[{y}]: 폭이 {w}가 아닙니다.");
                    for (int x = 0; x < w; x++)
                    {
                        char ch = hr[y][x];
                        if (ch < '0' || ch > '9') throw new DataException($"{c}.heights[{y}][{x}]: 0~9가 아닙니다 ('{ch}').");
                        heights[y * w + x] = ch - '0';
                    }
                }
            }
            var spawns = new Dictionary<string, SpawnDef>();
            foreach (var p in JsonUtil.RequireObject(doc, "spawns", c).Properties())
            {
                var s = (JObject)p.Value;
                spawns[p.Name] = new SpawnDef
                {
                    X = JsonUtil.RequireFix(s, "x", c + ".spawns." + p.Name),
                    Y = JsonUtil.RequireFix(s, "y", c + ".spawns." + p.Name),
                    Facing = JsonUtil.RequireString(s, "facing", c + ".spawns." + p.Name),
                };
            }
            var edges = new Dictionary<string, string>();
            foreach (var p in JsonUtil.RequireObject(doc, "retreatEdges", c).Properties())
                edges[p.Name] = p.Value.Value<string>();
            return new MapDef
            {
                Id = id,
                BattleType = doc.Value<string>("battleType") ?? "field",
                Width = w,
                Height = rows.Count,
                _cells = cells,
                _heights = heights,
                Spawns = spawns,
                RetreatEdges = edges,
            };
        }
    }
}
