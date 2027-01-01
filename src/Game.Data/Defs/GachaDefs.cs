using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    /// <summary>장수 등급 하나와 그 등급의 모집 확률.</summary>
    public sealed class GachaGradeDef
    {
        public string Id { get; internal set; }
        public Fix Rate { get; internal set; }
        /// <summary>등급 순서 (0 = 가장 낮음).</summary>
        public int Rank { get; internal set; }
    }

    /// <summary>모집(뽑기) 하나 (generals.md 5장): 재화·가격, 10회 보장 등급, 천장, 장수 목록.</summary>
    public sealed class GachaBannerDef
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        public string Currency { get; internal set; }
        public long CostOne { get; internal set; }
        public long CostTen { get; internal set; }
        public string TenGuarantee { get; internal set; }
        public string PityGrade { get; internal set; }
        public int PityCount { get; internal set; }
        public IReadOnlyList<string> Pool { get; internal set; }
        /// <summary>이 모집만의 등급 확률 (등급 id → 확률, R-213). 없으면 grades의 기본 확률.</summary>
        public IReadOnlyDictionary<string, Fix> Rates { get; internal set; }
        /// <summary>계열 (R-213): null = 모든 장수, <see cref="GeneralLine.Warrior"/> · <see cref="GeneralLine.Strategist"/> = 그 계열만.</summary>
        public string Line { get; internal set; }
        /// <summary>같은 모집의 다른 계열이면 그 으뜸 모집 id: 천장 · 무료 횟수 · 하루 횟수 · 기간 · 켜고 끄기를 으뜸과 함께 쓴다 (R-213).</summary>
        public string Group { get; internal set; }
        /// <summary>천장 · 무료 · 하루 횟수를 세는 이름 (= 으뜸 모집 id).</summary>
        public string CountKey => Group ?? Id;
        /// <summary>하루에 뽑을 수 있는 수 (R-213, 게임 날). 0 = 제한 없음.</summary>
        public int DailyLimit { get; internal set; }

        public Fix RateOf(GachaGradeDef g) => Rates == null ? g.Rate : Rates.TryGetValue(g.Id, out var r) ? r : Fix.Zero;
        /// <summary>하루 무료 1회 모집 횟수 (R-100, 서버 시각 unix 일). 0 = 없음. 광고는 화면이 (꺼져 있으면 광고 없이).</summary>
        public int FreeDaily { get; internal set; }
        /// <summary>기간 배너 (R-121): 시작 · 끝 시각 (unix 초, 0 = 없음). 끝이 있으면 기간 배너, 둘 다 없으면 상시.</summary>
        public long StartsAtUnixSeconds { get; internal set; }
        public long EndsAtUnixSeconds { get; internal set; }
        public bool Limited => EndsAtUnixSeconds > 0 || StartsAtUnixSeconds > 0;
    }

    /// <summary>장수 계열 (R-213): 무력이 지략보다 10 이상 높으면 무장, 반대면 책사, 그 사이는 어느 쪽도 아님 (화면 차림 GeneralLooks.Preset과 같은 기준).</summary>
    public static class GeneralLine
    {
        public const string Warrior = "warrior";
        public const string Strategist = "strategist";
        public const int Gap = 10;

        public static string Of(GeneralDef g)
        {
            long might = g.Stats.Get("might").FloorToLong(), intellect = g.Stats.Get("intellect").FloorToLong();
            return might >= intellect + Gap ? Warrior : intellect >= might + Gap ? Strategist : null;
        }
    }

    /// <summary>
    /// 모집 데이터 (Rules/gacha.json, verification R-51). 읽을 때 검사: 등급 확률 합 = 1, 목록의 장수가 있고 등급이 데이터에 있음,
    /// 확률이 있는 등급마다 목록에 장수가 하나 이상, 보장·천장 등급이 있음. 파일이 없으면 모집 없음.
    /// </summary>
    public sealed class GachaRules
    {
        public const string File = "gacha.json";
        public IReadOnlyList<GachaGradeDef> Grades { get; private set; } = new List<GachaGradeDef>();
        public IReadOnlyDictionary<string, GachaBannerDef> Banners { get; private set; } = new Dictionary<string, GachaBannerDef>();

        /// <summary>한계 돌파 단계마다 드는 조각 수 (단계 수 = 길이, R-57). 비면 한계 돌파 없음.</summary>
        public IReadOnlyList<long> LimitBreakShards { get; private set; } = new List<long>();
        /// <summary>한계 돌파 한 단계마다 오르는 레벨 상한.</summary>
        public int LevelCapPerStage { get; private set; }
        public int MaxLimitBreak => LimitBreakShards.Count;

        public static readonly GachaRules None = new GachaRules();

        public GachaGradeDef Grade(string id)
        {
            foreach (var g in Grades) if (g.Id == id) return g;
            return null;
        }

        private static List<string> AllPool(IReadOnlyDictionary<string, GeneralDef> generals, List<GachaGradeDef> grades, string line)
        {
            var list = new List<string>();
            foreach (var g in generals.Values)
            {
                if (g.Id == "avatar" || g.Id == "avatar_hired") continue;
                var gr = grades.Find(x => x.Id == g.Grade);
                if (gr != null && gr.Rate > Fix.Zero && (line == null || GeneralLine.Of(g) == line)) list.Add(g.Id);
            }
            list.Sort(string.CompareOrdinal);
            return list;
        }

        /// <summary>모집만의 등급 확률 (합 1, 모르는 등급 금지). 적지 않았으면 null.</summary>
        private static Dictionary<string, Fix> ReadRates(JObject o, GachaRules r, string c)
        {
            if (o == null) return null;
            var rates = new Dictionary<string, Fix>();
            Fix sum = Fix.Zero;
            foreach (var p in o.Properties())
            {
                if (r.Grade(p.Name) == null) throw new DataException($"{c}.rates: 없는 등급 '{p.Name}'.");
                var v = JsonUtil.ToFix(p.Value, c + ".rates." + p.Name);
                if (v < Fix.Zero) throw new DataException($"{c}.rates: 등급 '{p.Name}' 확률은 0 이상.");
                rates[p.Name] = v;
                sum += v;
            }
            if (sum != Fix.OneValue) throw new DataException($"{c}.rates: 확률 합이 1이 아닙니다 ({sum}).");
            return rates;
        }

        /// <summary>목록의 장수 · 등급이 있고, 확률이 있는 등급마다 장수가 하나 이상.</summary>
        private static void CheckPool(GachaBannerDef def, IReadOnlyDictionary<string, GeneralDef> generals, GachaRules r, string c)
        {
            var have = new HashSet<string>();
            foreach (var gid in def.Pool)
            {
                if (!generals.TryGetValue(gid, out var gd)) throw new DataException($"{c}: 없는 장수 '{gid}'.");
                if (r.Grade(gd.Grade) == null) throw new DataException($"{c}: 장수 '{gid}'의 등급 '{gd.Grade}'이 grades에 없습니다.");
                have.Add(gd.Grade);
            }
            foreach (var g in r.Grades)
                if (def.RateOf(g) > Fix.Zero && !have.Contains(g.Id)) throw new DataException($"{c}: 확률이 있는 등급 '{g.Id}'의 장수가 목록에 없습니다.");
        }

        public static GachaRules From(JObject o, IReadOnlyDictionary<string, GeneralDef> generals)
        {
            var grades = new List<GachaGradeDef>();
            Fix sum = Fix.Zero;
            foreach (JObject g in (JArray)o["grades"] ?? new JArray())
            {
                var def = new GachaGradeDef { Id = JsonUtil.RequireString(g, "id", File), Rate = JsonUtil.RequireFix(g, "rate", File), Rank = grades.Count };
                if (def.Rate < Fix.Zero) throw new DataException($"{File}: 등급 '{def.Id}' 확률은 0 이상.");
                sum += def.Rate;
                grades.Add(def);
            }
            if (grades.Count > 0 && sum != Fix.OneValue) throw new DataException($"{File}: 등급 확률 합이 1이 아닙니다 ({sum}).");
            var r = new GachaRules { Grades = grades };
            var banners = new Dictionary<string, GachaBannerDef>();
            foreach (JObject b in (JArray)o["banners"] ?? new JArray())
            {
                string id = JsonUtil.RequireString(b, "id", File);
                string c = File + ".banners." + id;
                // group = 으뜸 모집과 값 · 확률 · 천장이 같고 장수 계열(line)만 다름: 나머지 값은 으뜸에서 (R-213)
                string group = b.Value<string>("group"), line = b.Value<string>("line");
                if (line != null && line != GeneralLine.Warrior && line != GeneralLine.Strategist) throw new DataException($"{c}: 모르는 계열 '{line}'.");
                if (group != null)
                {
                    if (!banners.TryGetValue(group, out var main) || main.Group != null) throw new DataException($"{c}: 으뜸 모집 '{group}'이 앞에 없습니다.");
                    banners[id] = new GachaBannerDef
                    {
                        Id = id, Group = group, Line = line, NameKey = JsonUtil.RequireString(b, "nameKey", c),
                        Currency = main.Currency, CostOne = main.CostOne, CostTen = main.CostTen, TenGuarantee = main.TenGuarantee, PityGrade = main.PityGrade, PityCount = main.PityCount,
                        FreeDaily = main.FreeDaily, DailyLimit = main.DailyLimit, Rates = main.Rates, StartsAtUnixSeconds = main.StartsAtUnixSeconds, EndsAtUnixSeconds = main.EndsAtUnixSeconds,
                        Pool = AllPool(generals, grades, line),
                    };
                    CheckPool(banners[id], generals, r, c);
                    continue;
                }
                var pity = b["pity"] as JObject;
                var def = new GachaBannerDef
                {
                    Id = id,
                    NameKey = JsonUtil.RequireString(b, "nameKey", c),
                    Currency = JsonUtil.RequireString(b, "currency", c),
                    CostOne = JsonUtil.RequireLong(b, "costOne", c),
                    CostTen = JsonUtil.RequireLong(b, "costTen", c),
                    TenGuarantee = b.Value<string>("tenGuarantee"),
                    PityGrade = pity?.Value<string>("grade"),
                    PityCount = pity?.Value<int?>("count") ?? 0,
                    // poolAll = 확률이 있는 등급의 모든 장수 (닉네임 장수 틀 빼고, id 차례) — 장수 1000명을 목록으로 적지 않게 (2026-12-03)
                    Pool = b.Value<bool?>("poolAll") == true ? AllPool(generals, grades, line) : JsonUtil.StringList(b, "pool"),
                    Line = line,
                    Rates = ReadRates(b["rates"] as JObject, r, c),
                    DailyLimit = b.Value<int?>("dailyLimit") ?? 0,
                    FreeDaily = b.Value<int?>("freeDaily") ?? 0,
                    StartsAtUnixSeconds = b.Value<long?>("startsAt") ?? 0,
                    EndsAtUnixSeconds = b.Value<long?>("endsAt") ?? 0,
                };
                if (def.StartsAtUnixSeconds < 0 || def.EndsAtUnixSeconds < 0 || (def.EndsAtUnixSeconds > 0 && def.EndsAtUnixSeconds <= def.StartsAtUnixSeconds))
                    throw new DataException($"{c}: 기간이 잘못되었습니다 (startsAt < endsAt, unix 초, R-121).");
                if (def.DailyLimit < 0) throw new DataException($"{c}: dailyLimit는 0 이상.");
                if (def.FreeDaily < 0) throw new DataException($"{c}: freeDaily는 0 이상.");
                if (def.CostOne < 0 || def.CostTen < 0) throw new DataException($"{c}: 가격은 0 이상.");
                if (def.TenGuarantee != null && r.Grade(def.TenGuarantee) == null) throw new DataException($"{c}: 없는 보장 등급 '{def.TenGuarantee}'.");
                if (def.PityGrade != null && (r.Grade(def.PityGrade) == null || def.PityCount < 1)) throw new DataException($"{c}: 천장 등급·횟수가 잘못되었습니다.");
                CheckPool(def, generals, r, c);
                banners[id] = def;
            }
            r.Banners = banners;
            if (o["limitBreak"] is JObject lb)
            {
                var shards = new List<long>();
                foreach (var t in (JArray)lb["shards"] ?? new JArray())
                {
                    long n = t.Value<long>();
                    if (n < 1) throw new DataException($"{File}.limitBreak: 단계마다 조각은 1개 이상.");
                    shards.Add(n);
                }
                r.LimitBreakShards = shards;
                r.LevelCapPerStage = (int)JsonUtil.RequireLong(lb, "levelCapPerStage", File + ".limitBreak");
                if (r.LevelCapPerStage < 0) throw new DataException($"{File}.limitBreak: levelCapPerStage는 0 이상.");
            }
            return r;
        }
    }
}
