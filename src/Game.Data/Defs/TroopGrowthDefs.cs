using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    /// <summary>병종 승급 하나: from → to, 조건(훈련도)과 비용. 스텝 조건은 없음 (R-170).</summary>
    public sealed class PromotionDef
    {
        public string From { get; internal set; }
        public string To { get; internal set; }
        public Fix Training { get; internal set; }
        public long Gold { get; internal set; }
    }

    /// <summary>부대 관리 화면의 칸 하나 (R-204): 병종 id. 아직 만들지 않은 병종은 Troop이 null이고 이름만 있다 (준비 중).</summary>
    public sealed class TroopSlotDef
    {
        public string Troop { get; internal set; }
        public string NameKey { get; internal set; }
        /// <summary>한 줄 역할 문구 열쇠 (기본 병종은 null).</summary>
        public string RoleKey { get; internal set; }
        /// <summary>기본 병종의 승급 갈래 (보이는 차례).</summary>
        public IReadOnlyList<TroopSlotDef> Branches { get; internal set; } = new List<TroopSlotDef>();

        /// <summary>표에 없는 병종의 칸 (이름만).</summary>
        public static TroopSlotDef Of(DefinitionSet defs, string troop) => new TroopSlotDef { Troop = troop, NameKey = defs.TroopTypes.TryGetValue(troop, out var t) ? t.NameKey : troop };
    }

    /// <summary>
    /// 부대 키우기 데이터 (Rules/troopGrowth.json, verification R-52). 검사: 훈련 값 범위, 승급의 병종이 있고 to의 부모가 from (또는 from과 같은 기본 병종의 다른 갈래, R-207), 같은 승급 두 번 없음.
    /// 파일이 없으면 훈련·승급 없음.
    /// </summary>
    public sealed class TroopGrowthRules
    {
        public const string File = "troopGrowth.json";
        public Fix TrainingStep { get; private set; }
        public Fix TrainingMax { get; private set; }
        public long TrainingGoldPer1000 { get; private set; }
        public IReadOnlyList<PromotionDef> Promotions { get; private set; } = new List<PromotionDef>();
        public bool Enabled { get; private set; }
        /// <summary>부대 관리 화면: 기본 병종 차례 (0명이어도 늘 보임) · 특수병 (R-204).</summary>
        public IReadOnlyList<TroopSlotDef> Basics { get; private set; } = new List<TroopSlotDef>();
        public IReadOnlyList<TroopSlotDef> Specials { get; private set; } = new List<TroopSlotDef>();

        public static readonly TroopGrowthRules None = new TroopGrowthRules();

        public static TroopGrowthRules From(JObject o, IReadOnlyDictionary<string, TroopTypeDef> troops)
        {
            var t = JsonUtil.RequireObject(o, "training", File);
            var r = new TroopGrowthRules
            {
                Enabled = true,
                TrainingStep = JsonUtil.RequireFix(t, "step", File + ".training"),
                TrainingMax = JsonUtil.RequireFix(t, "max", File + ".training"),
                TrainingGoldPer1000 = JsonUtil.RequireLong(t, "goldPer1000", File + ".training"),
            };
            if (r.TrainingStep <= Fix.Zero || r.TrainingMax <= Fix.Zero || r.TrainingMax > Fix.OneValue || r.TrainingGoldPer1000 < 0)
                throw new DataException($"{File}.training: step·max는 0보다 크고 max ≤ 1, 비용은 0 이상.");
            var list = new List<PromotionDef>();
            var seen = new HashSet<string>();
            foreach (JObject p in (JArray)o["promotions"] ?? new JArray())
            {
                var d = new PromotionDef
                {
                    From = JsonUtil.RequireString(p, "from", File),
                    To = JsonUtil.RequireString(p, "to", File),
                    Training = JsonUtil.FixOr(p, "training", Fix.Zero, File),
                    Gold = p.Value<long?>("gold") ?? 0,
                };
                if (!troops.TryGetValue(d.From, out _) || !troops.TryGetValue(d.To, out var to)) throw new DataException($"{File}: 없는 병종 '{d.From}' → '{d.To}'.");
                if (to.Parent != d.From && !Siblings(to.Parent, d.From, troops)) throw new DataException($"{File}: '{d.To}'의 부모는 '{to.Parent}'인데 '{d.From}'에서 승급합니다.");
                if (!seen.Add(d.From + ">" + d.To)) throw new DataException($"{File}: 같은 승급 '{d.From}' → '{d.To}'이 두 번.");
                list.Add(d);
            }
            r.Promotions = list;
            if (o["board"] is JObject board)
            {
                r.Basics = Slots(board["basics"], troops);
                r.Specials = Slots(board["specials"], troops);
                foreach (var b in r.Basics)
                    foreach (var c in b.Branches)
                        if (c.Troop != null && !list.Exists(p => p.From == b.Troop && p.To == c.Troop)) throw new DataException($"{File}.board: '{b.Troop}' → '{c.Troop}' 승급이 없습니다.");
                foreach (var s in r.Specials)
                    if (s.Troop != null && troops[s.Troop].Kind != TroopTypeDef.KindSpecial) throw new DataException($"{File}.board: '{s.Troop}'은 특수병이 아닙니다.");
            }
            foreach (var p in list)
                if (troops[p.From].Kind != null || troops[p.To].Kind != null) throw new DataException($"{File}: 특수병 · 없앤 병종은 승급이 없습니다 ('{p.From}' → '{p.To}').");
            return r;
        }

        /// <summary>같은 기본 병종에서 갈라진 두 갈래 — 3단계는 어느 갈래에서든 승급한다 (R-207, 데이터의 parent는 첫 갈래).</summary>
        private static bool Siblings(string a, string b, IReadOnlyDictionary<string, TroopTypeDef> troops) =>
            a != null && b != null && troops.TryGetValue(a, out var x) && troops.TryGetValue(b, out var y) && x.Parent != null && x.Parent == y.Parent && x.Tier == y.Tier;

        private static List<TroopSlotDef> Slots(JToken a, IReadOnlyDictionary<string, TroopTypeDef> troops)
        {
            var list = new List<TroopSlotDef>();
            foreach (JObject s in a as JArray ?? new JArray())
            {
                string id = s.Value<string>("troop");
                if (id != null && !troops.ContainsKey(id)) throw new DataException($"{File}.board: 없는 병종 '{id}'.");
                list.Add(new TroopSlotDef
                {
                    Troop = id,
                    NameKey = id != null ? troops[id].NameKey : JsonUtil.RequireString(s, "nameKey", File + ".board"),
                    RoleKey = s.Value<string>("roleKey"),
                    Branches = Slots(s["branches"], troops),
                });
            }
            return list;
        }
    }
}
