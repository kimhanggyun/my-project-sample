using System.Collections.Generic;
using Game.Campaign.Roster;

namespace Game.Campaign
{
    /// <summary>전투 밖 진행 상태 (세이브의 중심). 이 상태를 바꾸는 것은 Campaign 모듈뿐이다.</summary>
    public sealed class CampaignState
    {
        public List<GeneralState> Generals { get; set; } = new List<GeneralState>();
        /// <summary>보유 병사: 병종마다 한 묶음 (army-v2.md 3장, 보유 부대 id = 병종 id).</summary>
        public List<UnitState> Units { get; set; } = new List<UnitState>();
        /// <summary>계급 = 계정(군주) 레벨 (army-v2.md 2장). 예전 세이브는 1.</summary>
        public int LordLevel { get; set; } = 1;
        /// <summary>기본 편성 (상황별 편성이 없는 전장에서 쓴다).</summary>
        public List<CorpsComposition> Compositions { get; set; } = new List<CorpsComposition>();
        /// <summary>상황별 편성 (formation.md 4장): 상황 id(전장 유형 field·siege·naval …) → 편성. 없거나 비면 기본 편성.</summary>
        public Dictionary<string, List<CorpsComposition>> CompositionPresets { get; set; } = new Dictionary<string, List<CorpsComposition>>();

        /// <summary>그 상황(전장 유형)에 나갈 편성 (verification R-35): 상황별 편성이 있으면 그것, 없으면 기본 편성.</summary>
        public List<CorpsComposition> CompositionsFor(string situation) =>
            situation != null && CompositionPresets.TryGetValue(situation, out var p) && p != null && (p.Count > 0 || ArmyNumber(situation) >= 2) ? p : Compositions;

        /// <summary>그 군단(또는 상황별 편성)이 있나: 1군단은 늘, n군단은 비어 있어도 만들어 두었으면 (R-175 고침, 2026-12-01: [+ 추가]로 만든 군단이 저장 전에 사라지던 것).</summary>
        public bool HasArmy(string key) =>
            key == null || (CompositionPresets.TryGetValue(key, out var p) && p != null && (p.Count > 0 || ArmyNumber(key) >= 2));

        /// <summary>[+ 추가]로 만들 다음 군단 키 (비어 있는 가장 작은 번호).</summary>
        public string NextArmyKey()
        {
            for (int n = 2; ; n++) if (!CompositionPresets.ContainsKey(ArmyKey(n))) return ArmyKey(n);
        }

        // ---- 번호 군단 (R-175, 2026-11-30 사용자: 상황별 편성 대신 1군단 · 2군단 …, 군단마다 전용 지형) ----
        /// <summary>군단 키: 1군단 = null (기본 편성 Compositions), n군단 = "army" + n (CompositionPresets).</summary>
        public const string ArmyPrefix = "army";
        public static string ArmyKey(int n) => n <= 1 ? null : ArmyPrefix + n;
        /// <summary>군단 키 → 번호 (null = 1, 군단 키가 아니면 0).</summary>
        public static int ArmyNumber(string key)
        {
            if (key == null) return 1;
            return key.StartsWith(ArmyPrefix, System.StringComparison.Ordinal) && int.TryParse(key.Substring(ArmyPrefix.Length), out var n) && n >= 2 ? n : 0;
        }
        /// <summary>지금 있는 군단 키 (1군단 먼저, 번호 순).</summary>
        public List<string> ArmyKeys()
        {
            var nums = new List<int>();
            foreach (var kv in CompositionPresets) { int n = ArmyNumber(kv.Key); if (n >= 2 && kv.Value != null) nums.Add(n); } // 빈 군단도 (만들어 둔 것)
            nums.Sort();
            var keys = new List<string> { null };
            foreach (var n in nums) keys.Add(ArmyKey(n));
            return keys;
        }
        /// <summary>군단 전용 지형: "army" + 번호 → 지형 id (field · siege · naval). 없으면 전용 없음.</summary>
        public Dictionary<string, string> ArmyTerrains { get; set; } = new Dictionary<string, string>();
        public string TerrainOf(string armyKey) => ArmyTerrains != null && ArmyTerrains.TryGetValue(ArmyPrefix + ArmyNumber(armyKey), out var t) ? t : null;
        /// <summary>그 지형 전투에 먼저 고를 군단: 그 지형 전용인 첫 군단, 없으면 1군단 (null).</summary>
        public string ArmyFor(string terrain)
        {
            if (terrain == null) return null;
            foreach (var k in ArmyKeys()) if (TerrainOf(k) == terrain && CompositionsFor(k).Count > 0) return k; // 빈 군단은 건너뜀
            return null;
        }
        /// <summary>그 장수가 든 군단 (1군단부터 찾음, 없으면 null).</summary>
        public CorpsComposition FindCorps(string generalId)
        {
            foreach (var k in ArmyKeys())
                foreach (var c in CompositionsFor(k)) if (c.GeneralId == generalId) return c;
            return null;
        }
        public List<string> LearnedFormations { get; set; } = new List<string>();
        /// <summary>진형을 닫을 때 (2027-01-03) 쓰고 있던 진형을 익힌 것으로 옮겨 적었나 (R-218). 예전 세이브는 false → 불러올 때 한 번.</summary>
        public bool FormationsKept { get; set; }
        /// <summary>떠돌이 부대 (R-218): 부대 키 → 이 시각까지 공격할 수 없음 (이김 = 떠나는 시각, 짐 = 다시 공격할 수 있는 시각). 예전 세이브는 빈 것.</summary>
        public Dictionary<string, long> BandWaits { get; set; } = new Dictionary<string, long>();
        /// <summary>장수별 부대 (R-174): 장수 id → 병종 묶음 · 인원 · 진형. 없으면 기본 편성의 그 장수 군단을 쓴다.</summary>
        public Dictionary<string, GeneralUnit> GeneralUnits { get; set; } = new Dictionary<string, GeneralUnit>();
        public Dictionary<string, long> Wallet { get; set; } = new Dictionary<string, long>();
        /// <summary>아군이 가둔 적 장수.</summary>
        public List<PrisonerState> Prisoners { get; set; } = new List<PrisonerState>();
        /// <summary>찾은 숨은 보상 id (도감, secrets.md 3장).</summary>
        public List<string> FoundSecrets { get; set; } = new List<string>();
        /// <summary>숨은 보상을 찾은 기록 (13 도감 자세히): id → 스텝 · 받은 장수 · 시각. 예전 세이브는 빈 것.</summary>
        public Dictionary<string, SecretFind> SecretFinds { get; set; } = new Dictionary<string, SecretFind>();
        /// <summary>보관 중인 스킬북·특성서 (id → 개수). 요구 능력치가 모자라 아직 못 배운 숨은 보상도 여기로.</summary>
        public Dictionary<string, long> SkillBooks { get; set; } = new Dictionary<string, long>();
        public Dictionary<string, long> TraitBooks { get; set; } = new Dictionary<string, long>();
        /// <summary>모집(뽑기) 천장 계산: 모집 id → 천장 등급이 마지막으로 나온 뒤 모집한 수 (R-51).</summary>
        public Dictionary<string, int> GachaPity { get; set; } = new Dictionary<string, int>();
        /// <summary>장수 조각: 이미 가진 장수가 또 나오면 1개 (한계 돌파에 쓴다, 다음 단계).</summary>
        public Dictionary<string, long> GeneralShards { get; set; } = new Dictionary<string, long>();
        /// <summary>연습 대결 횟수를 센 날 (서버 시각 unix 일)과 그날 횟수 (R-59). 예전 세이브는 0.</summary>
        public long PracticeDay { get; set; }
        /// <summary>무료 모집을 센 날 (서버 시각 unix 일)과 그날 모집 id → 쓴 수 (R-100). 예전 세이브는 0 · 빈 것.</summary>
        public long GachaFreeDay { get; set; }
        public Dictionary<string, int> GachaFreeUsed { get; set; } = new Dictionary<string, int>();
        /// <summary>하루 횟수가 있는 모집(엽전)을 센 날과 그날 모집 id → 뽑은 수 (R-213). 예전 세이브는 0 · 빈 것.</summary>
        public long GachaDrawDay { get; set; }
        public Dictionary<string, int> GachaDrawUsed { get; set; } = new Dictionary<string, int>();
        public int PracticeCount { get; set; }
        /// <summary>장수 도감 수집 보상: 등급 id → 받은 단계 수 (R-215). 예전 세이브는 빈 것.</summary>
        public Dictionary<string, int> CollectionClaimed { get; set; } = new Dictionary<string, int>();
        /// <summary>본 처음 안내 id (R-62). 세이브에 남아 서버·다른 기기에서도 다시 나오지 않는다.</summary>
        public List<string> SeenGuides { get; set; } = new List<string>();
        /// <summary>배너 광고 제거 (R-64): 영구 여부, 기간제 끝나는 시각 (unix 초, 0 = 없음).</summary>
        public bool AdFreeForever { get; set; }
        public long AdFreeUntilUnixSeconds { get; set; }
        /// <summary>유지비를 어느 시각(정시)까지 정산했나 (R-176, 0 = 아직 시작 전).</summary>
        public long UpkeepAtUnixSeconds { get; set; }
        /// <summary>곡식이 바닥나 굶기 시작한 시각 (0 = 안 굶음).</summary>
        public long StarveSinceUnixSeconds { get; set; }
        /// <summary>지금까지 떠난 병사 수 · 마지막으로 떠난 시각 (화면 알림용).</summary>
        public long DesertedTroops { get; set; }
        public long DesertedAtUnixSeconds { get; set; }
        /// <summary>치장 (cosmetics.md 4장, R-108): 가진 갑옷 · 말 색 id, 병종 id → 입은 갑옷 · 말 색 ("" = 기본 모습을 고름, R-198). 적히지 않은 병종은 계열(첫 병종 id)의 것을 따른다 — 예전 세이브는 계열 id만. 빈 것 = 기본 모습.</summary>
        public List<string> OwnedCosmetics { get; set; } = new List<string>();
        public Dictionary<string, string> EquippedArmor { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> EquippedHorse { get; set; } = new Dictionary<string, string>();
        /// <summary>교환 한도를 센 날 (economy.json 하루 기준)과 그날 비율(from&gt;to) → 낸 양 (R-112). 예전 세이브는 0 · 빈 것.</summary>
        public long ExchangeDay { get; set; }
        public Dictionary<string, long> ExchangeUsed { get; set; } = new Dictionary<string, long>();
        /// <summary>금괴로 얻기 조건을 해금한 스킬 id (R-112): 습득 최소 조건 없이 배운다. 예전 세이브는 빈 것.</summary>
        public List<string> SkillLearnUnlocks { get; set; } = new List<string>();

        public GeneralState FindGeneral(string id) => Generals.Find(g => g.GeneralId == id);
        public UnitState FindUnit(string id) => Units.Find(u => u.UnitId == id);
        public PrisonerState FindPrisoner(string id) => Prisoners.Find(p => p.GeneralId == id);
    }

    /// <summary>숨은 보상 찾은 기록 하나 (13 도감).</summary>
    public sealed class SecretFind
    {
        public string StepId { get; set; }
        public string GeneralId { get; set; }
        public long AtUnixSeconds { get; set; }
    }
}
