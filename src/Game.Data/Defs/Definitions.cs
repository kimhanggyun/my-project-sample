using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;

namespace Game.Data.Defs
{
    // 데이터 파일에서 읽은 정의. 모두 읽기 전용 (실행 중 바뀌는 값은 각 모듈의 상태 객체가 가진다).

    public sealed class StatDefinition
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        public Fix Min { get; internal set; }
        public Fix Max { get; internal set; }
        public Fix Default { get; internal set; }
    }

    /// <summary>이름-값 능력치 묶음. 없는 항목은 정의의 기본값.</summary>
    public sealed class StatBlock
    {
        private readonly IReadOnlyDictionary<string, Fix> _values;
        private readonly IReadOnlyDictionary<string, StatDefinition> _defs;

        internal StatBlock(IReadOnlyDictionary<string, Fix> values, IReadOnlyDictionary<string, StatDefinition> defs)
        {
            _values = values;
            _defs = defs;
        }

        public Fix Get(string statId)
        {
            if (_values.TryGetValue(statId, out var v)) return v;
            if (_defs.TryGetValue(statId, out var d)) return d.Default;
            throw new Json.DataException($"알 수 없는 능력치 '{statId}'.");
        }

        public IEnumerable<KeyValuePair<string, Fix>> Explicit => _values;
    }

    public sealed class TroopTypeDef
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        public int Tier { get; internal set; }
        public string Parent { get; internal set; }
        /// <summary>special 특수병 (승급 없음, 상위 병종은 몸 · 적성 계열로만 씀) · retired 없앤 병종 (예전 녹화용, R-204). 보통 병종은 null.</summary>
        public string Kind { get; internal set; }
        public const string KindSpecial = "special";
        public const string KindRetired = "retired";
        public IReadOnlyList<string> Tags { get; internal set; }
        public long SupplyPerDay { get; internal set; }
        public Fix AttackRange { get; internal set; }
        public StatBlock Stats { get; internal set; }
        public bool HasTag(string tag)
        {
            foreach (var t in Tags) if (t == tag) return true;
            return false;
        }
    }

    public sealed class FormationDef
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        /// <summary>"core"(상성 순환 6종) 또는 "situational".</summary>
        public string Group { get; internal set; }
        public string Tier { get; internal set; }
        /// <summary>새 전투(군중 전투) 진형 id (R-160): 편성 진형을 새 전투에서 쓸 때 · 편성 판 아이콘. 없으면 line.</summary>
        public string Crowd { get; internal set; } = "line";
        /// <summary>어울리는 병종 (R-174 부대 자동 편성 · 진형 줄 ★). 병종 id 또는 계열 맨 위 병종 id.</summary>
        public IReadOnlyList<string> Suits { get; internal set; } = new List<string>();
        /// <summary>칸 id → 장수 기준 위치.</summary>
        public IReadOnlyDictionary<string, SlotOffset> Slots { get; internal set; }
    }

    public sealed class GeneralDef
    {
        public string Id { get; internal set; }
        public string NameKey { get; internal set; }
        public string Grade { get; internal set; }
        public string Temperament { get; internal set; }
        public IReadOnlyList<string> Traits { get; internal set; }
        /// <summary>병종 적성 (R-209): 기본 병종 id들 (aptitude.json lines). 그 계열 병종을 이끌면 전투에서 가산점.</summary>
        public IReadOnlyList<string> Aptitude { get; internal set; } = new List<string>();
        public IReadOnlyList<string> InnateSkills { get; internal set; }
        public bool Recruitable { get; internal set; }
        public StatBlock Stats { get; internal set; }
        /// <summary>타는 것을 정해 둔 경우 (horse·palanquin, R-90). 없으면 능력치로 정한다 (<see cref="MountRules"/>).</summary>
        public string Mount { get; internal set; }
        /// <summary>성장률: 레벨업 1번에 오르는 능력치 (무작위 없음).</summary>
        public IReadOnlyDictionary<string, Fix> GrowthRates { get; internal set; }
    }

    public sealed class StartingUnitDef
    {
        public string Id { get; internal set; }
        public string TroopType { get; internal set; }
        public long Troops { get; internal set; }
    }

    public sealed class StartingCompositionDef
    {
        public string General { get; internal set; }
        public string Formation { get; internal set; }
        public string Role { get; internal set; }
        /// <summary>슬롯 id → 부대 id.</summary>
        public IReadOnlyDictionary<string, string> Slots { get; internal set; }
    }

    public sealed class StartingKitDef
    {
        public IReadOnlyList<string> Generals { get; internal set; }
        public IReadOnlyList<StartingUnitDef> Units { get; internal set; }
        public IReadOnlyList<StartingCompositionDef> Compositions { get; internal set; }
        public IReadOnlyDictionary<string, long> Wallet { get; internal set; }
        public IReadOnlyList<string> Formations { get; internal set; }
    }

    public sealed class ProductDef
    {
        public string Id { get; internal set; }
        public string Kind { get; internal set; }
        /// <summary>편의 기능(광고 제거 등)은 결제로만 얻어도 된다.</summary>
        public bool Convenience { get; internal set; }
        public IReadOnlyList<string> PlayPaths { get; internal set; }
        /// <summary>원화 가격 (지금은 임시 테스트 값). 없으면 상점에 나오지 않는다.</summary>
        public long? PriceKrw { get; internal set; }
        /// <summary>받는 자원 (자원 id → 양).</summary>
        public IReadOnlyDictionary<string, long> Grants { get; internal set; } = new Dictionary<string, long>();
        /// <summary>배너 광고 제거 기간 (일, 0 = 영구). 광고 제거 상품이 아니면 null.</summary>
        public int? AdFreeDays { get; internal set; }
        /// <summary>치장 상품 (kind cosmetic, R-111): 결제하면 이 치장을 얻는다. 이미 가졌으면 엽전 (cosmetics.json duplicateGold).</summary>
        public string CosmeticId { get; internal set; }
        /// <summary>데이터 기본 끔 (R-123): 관리자 [상점 상품]에서 표출을 켜야 상점에 나온다. 새로 등록하는 상품은 기본 끔.</summary>
        public bool DefaultOff { get; internal set; }
        public const string KindCosmetic = "cosmetic";
        /// <summary>플레이 경로 없이 팔 수 있다 (R-30): 편의 기능이거나 치장 (economy.md 0장, cosmetics.md 9장 1 — 치장은 결제 전용 허용).</summary>
        public bool PlayPathExempt => Convenience || Kind == KindCosmetic;
        /// <summary>영구 상품 (R-116): 광고 영구 제거 · 결제 치장. 결제 복원 대상이고 스토어에서 소모하지 않는다. 나머지(꾸러미 · 기간제)는 소모성.</summary>
        public bool Permanent => AdFreeDays == 0 || Kind == KindCosmetic;
    }

    public static class SlotIds
    {
        public const string Vanguard = "vanguard";
        public const string Center = "center";
        public const string LeftWing = "leftWing";
        public const string RightWing = "rightWing";
        public const string LeftGuard = "leftGuard";
        public const string RightGuard = "rightGuard";

        public static readonly IReadOnlyList<string> All = new[] { Vanguard, Center, LeftWing, RightWing, LeftGuard, RightGuard };

        public static bool IsValid(string id)
        {
            foreach (var s in All) if (s == id) return true;
            return false;
        }
    }

    /// <summary>
    /// 장수가 타는 것 (R-90, 보기만): 장수 정의의 mount, 없으면 지력 ≥ 무력 + palanquinIntellectOverMight 이면 가마, 아니면 말.
    /// 능력치는 지금 능력치(성장·부상 반영)를 넘긴다.
    /// </summary>
    public sealed class MountRules
    {
        public const string Horse = "horse";
        public const string Palanquin = "palanquin";

        public IReadOnlyList<string> Kinds { get; internal set; } = new[] { Horse, Palanquin };
        public Fix PalanquinIntellectOverMight { get; internal set; } = Fix.FromInt(10);

        public string Resolve(string fixedMount, Fix might, Fix intellect) =>
            !string.IsNullOrEmpty(fixedMount) ? fixedMount : intellect >= might + PalanquinIntellectOverMight ? Palanquin : Horse;

        /// <summary>장수 id로 (정의의 mount 우선).</summary>
        public string Resolve(DefinitionSet defs, string generalId, Fix might, Fix intellect) =>
            Resolve(generalId != null && defs.Generals.TryGetValue(generalId, out var g) ? g.Mount : null, might, intellect);

        public static MountRules From(Newtonsoft.Json.Linq.JObject o)
        {
            var r = new MountRules();
            if (o == null) return r;
            var kinds = Game.Data.Json.JsonUtil.StringList(o, "kinds");
            if (kinds.Count > 0) r.Kinds = kinds;
            r.PalanquinIntellectOverMight = Game.Data.Json.JsonUtil.FixOr(o, "palanquinIntellectOverMight", r.PalanquinIntellectOverMight, "stats.mounts");
            return r;
        }
    }
}
