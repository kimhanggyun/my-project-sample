using System.Collections.Generic;
using Game.Data.Defs;
using Game.Data.Rules;
using Game.Foundation.Math;

namespace Game.Battle.Model.Simulation
{
    /// <summary>
    /// 전투 입력 (경계 객체). 전투는 이것만 받고 <see cref="BattleResult"/>만 낸다.
    /// 경제·포로·고용 모듈을 모른다. 같은 BattleSetup + 같은 명령 기록이면 같은 결과 (R-29).
    /// </summary>
    public sealed class BattleSetup
    {
        public DefinitionSet Defs { get; set; }
        public MapDef Map { get; set; }
        /// <summary>스텝·규칙 세트 덮어쓰기를 적용한 값.</summary>
        public BalanceData Balance { get; set; }
        public RuleFlags Flags { get; set; }
        public ulong Seed { get; set; }
        /// <summary>시간 제한 (분). 다 되면 남은 병력 비율로 판정.</summary>
        public Fix MaxMinutes { get; set; } = Fix.FromInt(10);
        /// <summary>패배 조건 id 목록 (<see cref="Victory.VictoryConditionIds"/>). 하나라도 만족하면 그 팀 패배.</summary>
        public List<string> DefeatConditions { get; set; } = new List<string> { Victory.VictoryConditionIds.Annihilation };
        public List<CorpsSetup> Corps { get; set; } = new List<CorpsSetup>();
    }

    /// <summary>전투에 들어가는 장수 능력치. 부상·고용 등은 바깥(캠페인)에서 반영한 뒤 넘긴다.</summary>
    public sealed class GeneralSnapshot
    {
        public string Id { get; set; }
        public Fix Leadership { get; set; }
        public Fix Might { get; set; }
        public Fix Intellect { get; set; }
        public string Temperament { get; set; }
        /// <summary>가진 스킬 전부 (기본 스킬 + 배운 스킬). 보유 스킬은 전부 가지고 출진한다.</summary>
        public List<string> Skills { get; set; } = new List<string>();
        /// <summary>가진 특성 (traits.json의 효과가 전투에 들어간다, R-67).</summary>
        public List<string> Traits { get; set; } = new List<string>();
        /// <summary>병종 적성 (R-209): 기본 병종 id들.</summary>
        public List<string> Aptitude { get; set; } = new List<string>();

        /// <summary>통솔·무력·지략 밖의 능력치 (능력치는 확장형, battle.md 2.9).</summary>
        public Dictionary<string, Fix> OtherStats { get; set; } = new Dictionary<string, Fix>();

        /// <summary>능력치 id로 값 (스킬 요구 조건용). 모르는 id는 0.</summary>
        public Fix Stat(string id)
        {
            if (id == "leadership") return Leadership;
            if (id == "might") return Might;
            if (id == "intellect") return Intellect;
            return OtherStats.TryGetValue(id, out var v) ? v : Fix.Zero;
        }

        public static GeneralSnapshot From(GeneralDef def) => new GeneralSnapshot
        {
            Skills = new List<string>(def.InnateSkills),
            Traits = new List<string>(def.Traits ?? new List<string>()),
            Aptitude = new List<string>(def.Aptitude),
            Id = def.Id,
            Leadership = def.Stats.Get("leadership"),
            Might = def.Stats.Get("might"),
            Intellect = def.Stats.Get("intellect"),
            Temperament = def.Temperament,
        };
    }

    public static class Controllers
    {
        public const string Player = "player";
        public const string Ai = "ai";
    }

    public static class CorpsRoles
    {
        public const string Commander = "commander";
    }

    /// <summary>진군 역할 (battle.md 4.3.2): 선봉은 앞장, 측면은 좌우로 벌려 돌아들고, 후위는 뒤에서 따르며 원거리 지원.</summary>
    public static class AdvanceRoles
    {
        public const string Vanguard = "vanguard";
        public const string Flank = "flank";
        public const string Rear = "rear";

        public static bool IsValid(string role) => role == null || role == Vanguard || role == Flank || role == Rear;
    }

    public sealed class UnitSetup
    {
        /// <summary>캠페인 쪽 부대 id (결과를 돌려줄 때 쓴다). 없어도 된다.</summary>
        public string UnitId { get; set; }
        public string Slot { get; set; }
        public string TroopType { get; set; }
        public long Troops { get; set; }
        /// <summary>부대 사기 (R-210): 전투를 시작하는 사기. 없으면(이야기 적) 규칙 moraleStart.</summary>
        public Fix? Morale { get; set; }
        /// <summary>부대 훈련도 (0~1, R-52): 높을수록 더 세게 치고 덜 맞는다 (R-210, crowd.json trainingPp).</summary>
        public Fix Training { get; set; }
        /// <summary>겉모습 (치장, cosmetics.md 7장, R-108): 입은 갑옷 · 말 색 id. **규칙 계산 · 상태 해시는 읽지 않는다** (그림만). 없으면 기본.</summary>
        public string Armor { get; set; }
        public string Horse { get; set; }
    }

    public sealed class CorpsSetup
    {
        public string Id { get; set; }
        public string Team { get; set; }
        /// <summary>"commander"(대장) 등. 대장 군단이 빠지면 패배 조건 commander.</summary>
        public string Role { get; set; }
        /// <summary>진군 역할 (<see cref="AdvanceRoles"/>, 편성에서 고름). 없으면 역할 없이 가장 가까운 적으로.</summary>
        public string AdvanceRole { get; set; }
        /// <summary>"player" 또는 "ai".</summary>
        public string Controller { get; set; } = Controllers.Ai;
        /// <summary>용병 배신 (R-99): 지금 편이 처음 교전하면 이 편으로 돌아선다. 없으면 null.</summary>
        public string BetrayToTeam { get; set; }
        /// <summary>AI 성향 id (<see cref="Ai.AiStanceIds"/>).</summary>
        public string AiStance { get; set; } = Ai.AiStanceIds.Aggressive;
        /// <summary>쓸 수 있는 진형 (AI 상성 대응용). 비면 지금 진형만.</summary>
        public List<string> KnownFormations { get; set; } = new List<string>();
        /// <summary>예비 군단: 증원 이벤트(reinforce)가 올 때까지 전장 밖.</summary>
        public bool Reserve { get; set; }
        /// <summary>플레이어 군단을 처음부터 위임 (전투 중 delegate 명령으로 켜고 끈다).</summary>
        public bool Delegated { get; set; }
        public GeneralSnapshot General { get; set; }
        public string Formation { get; set; }
        /// <summary>가져간 군량.</summary>
        public long Supply { get; set; }
        public List<UnitSetup> Units { get; set; } = new List<UnitSetup>();
        /// <summary>시작 위치. 없으면 맵의 팀 시작 위치에서 팀 안 순서대로 옆으로 벌려 놓는다.</summary>
        public Fix? X { get; set; }
        public Fix? Y { get; set; }
        public string Facing { get; set; }
        /// <summary>포진판 자리 (07, 3×3): 줄 0 앞 · 1 가운데 · 2 뒤, 칸 0 왼 · 1 가운데 · 2 오른. X·Y가 없을 때 팀 시작 위치에서 앞뒤·좌우로 spawnSpacingCells씩.</summary>
        public int? SlotRow { get; set; }
        public int? SlotCol { get; set; }
    }
}
