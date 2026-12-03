using System;
using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Foundation.Save;
using Game.Online;

namespace Game.Flow
{
    /// <summary>
    /// 하다 만 전투 (R-55): 앱이 전투 중에 꺼져도 다음 실행에 이어서 한다. 녹화(R-54)와 같은 방식 —
    /// 전투 설정(스텝 규칙 뺀 것) + 지금까지의 명령 기록 + 멈춘 틱, 그리고 결과 반영에 필요한 출진 정보.
    /// 이어 할 때 같은 틱까지 명령을 넣으며 다시 돌리므로, 끝까지 하면 꺼지지 않은 전투와 같은 결과·같은 명령 기록이 된다 (서버 확인도 그대로).
    /// 형식 2 (R-171): 병사 단위 전투 — 명령 기록 = CrowdCommands, 깃발전이면 깃발 맵. 형식 1 (옛 전투)은 이어 할 수 없음.
    /// </summary>
    public sealed class SuspendedBattle
    {
        public const string SaveKey = "battle.suspended";
        public const int CurrentFormat = 2;
        public int Format { get; set; } = CurrentFormat;
        public long SavedAtUnixSeconds { get; set; }
        /// <summary>멈춘 틱 (이 틱의 Step 전).</summary>
        public long Tick { get; set; }
        public string StepId { get; set; }
        public BattleSetup Setup { get; set; }
        /// <summary>병사 단위 전투 명령 기록 (형식 2).</summary>
        public List<CrowdCommand> CrowdCommands { get; set; } = new List<CrowdCommand>();
        /// <summary>깃발전 전장 맵 (깃발전만).</summary>
        public string MapId { get; set; }
        public Dictionary<string, CorpsComposition> PlayerCorps { get; set; } = new Dictionary<string, CorpsComposition>();
        public long SupplyTaken { get; set; }
        public long AutoSupply { get; set; }
        public long PreparedAtUnixSeconds { get; set; }
        public List<CorpsComposition> Compositions { get; set; }
        public string Location { get; set; }
        public TerritoryDefense Defense { get; set; }
        /// <summary>고용 (R-43): 비용은 출진 확정 때 이미 냈다. 결과 제출(고용 목록)과 이력에 쓴다. 없으면 null.</summary>
        public SuspendedHire Hire { get; set; }
    }

    /// <summary><see cref="HiredForces"/>를 저장할 수 있는 모양으로.</summary>
    public sealed class SuspendedHire
    {
        public List<GeneralState> Generals { get; set; } = new List<GeneralState>();
        public List<UnitState> Units { get; set; } = new List<UnitState>();
        public Dictionary<string, long> Costs { get; set; } = new Dictionary<string, long>();
        public List<HireCharge> Charges { get; set; } = new List<HireCharge>();
        public List<HireUse> Uses { get; set; } = new List<HireUse>();
        public string StepId { get; set; }

        public static SuspendedHire From(HiredForces h)
        {
            if (h == null || h.IsEmpty) return null;
            return new SuspendedHire
            {
                Generals = new List<GeneralState>(h.Generals),
                Units = new List<UnitState>(h.Units),
                Costs = new Dictionary<string, long>(h.Costs),
                Charges = new List<HireCharge>(h.Charges),
                Uses = new List<HireUse>(h.Uses),
                StepId = h.StepId,
            };
        }

        public HiredForces ToForces()
        {
            var h = new HiredForces { StepId = StepId };
            h.Generals.AddRange(Generals);
            h.Units.AddRange(Units);
            foreach (var kv in Costs) h.Costs[kv.Key] = kv.Value;
            h.Charges.AddRange(Charges);
            h.Uses.AddRange(Uses);
            return h;
        }
    }

    /// <summary>이어하기 준비물 (<see cref="BattleResume.Prepare"/>): 데이터를 다 읽어 둔 것.</summary>
    public sealed class ResumeWork
    {
        public SortiePlan Plan { get; internal set; }
        public CrowdSetup Setup { get; internal set; }
        public CrowdRules Rules { get; internal set; }
        public Game.Data.Defs.DefinitionSet Defs { get; internal set; }
        public List<CrowdCommand> Commands { get; internal set; }
        public long Tick { get; internal set; }
        public string MapId { get; internal set; }
    }

    public sealed class ResumedBattle
    {
        public SortiePlan Plan { get; internal set; }
        /// <summary>멈춘 틱까지 돌려 둔 병사 단위 전투 (R-171). 이어서 Step하면 된다.</summary>
        public CrowdBattle Crowd { get; internal set; }
        /// <summary>그 전투의 설정 (화면).</summary>
        public CrowdSetup CrowdSetup { get; internal set; }
        /// <summary>깃발전 전장 맵 (깃발전만).</summary>
        public string MapId { get; internal set; }
    }

    public static class BattleResume
    {
        /// <summary>이어 하기를 남길 수 있는 출진인가 (고용 출진 포함).</summary>
        public static bool Supports(SortiePlan plan) => plan?.Setup != null && plan.Step != null;

        /// <summary>지금 병사 단위 전투 상태를 남길 기록으로 (R-171, 전투가 끝났으면 null). mapId = 깃발전 맵.</summary>
        public static SuspendedBattle Capture(SortiePlan plan, CrowdBattle b, long nowUnixSeconds, string mapId = null)
        {
            if (!Supports(plan) || b == null || b.IsOver) return null;
            var s = Of(plan, nowUnixSeconds);
            s.Tick = b.Tick;
            s.CrowdCommands = new List<CrowdCommand>(b.Commands);
            s.MapId = CrowdSorties.IsFlagStep(plan.Step.Id) ? mapId : null;
            return Copy(s);
        }

        private static SuspendedBattle Of(SortiePlan plan, long nowUnixSeconds)
        {
            var s = new SuspendedBattle
            {
                SavedAtUnixSeconds = nowUnixSeconds,
                StepId = plan.Step.Id,
                Setup = ReplayService.BareSetup(plan.Setup),
                PlayerCorps = new Dictionary<string, CorpsComposition>(plan.PlayerCorps),
                SupplyTaken = plan.SupplyTaken,
                AutoSupply = plan.AutoSupply,
                PreparedAtUnixSeconds = plan.PreparedAtUnixSeconds,
                Compositions = plan.Compositions,
                Location = plan.Location,
                Defense = plan.Defense,
                Hire = SuspendedHire.From(plan.Hired),
            };
            return s;
        }

        public static SuspendedBattle Copy(SuspendedBattle s) => ReplayJson.Read<SuspendedBattle>(ReplayJson.Write(s));

        /// <summary>같은 틱까지 다시 돌려 이어 할 전투를 만든다. 스텝이 없거나 형식이 다르거나 명령이 맞지 않으면 null. (= <see cref="Prepare"/> + <see cref="Run"/>)</summary>
        public static ResumedBattle Restore(StoryFlow flow, SuspendedBattle saved)
        {
            try
            {
                var w = Prepare(flow, saved);
                return w == null ? null : Run(w);
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 이어하기 준비 — 데이터를 읽는 부분 (스텝 · 스텝 규칙 · 전투 설정 · 전투 규칙). 기기에서는 화면 스레드에서 부른다.
        /// 다시 돌리기(<see cref="Run"/>)는 데이터를 읽지 않아 다른 스레드에서 돌려도 된다 (2026-12-04 사용자 "이어하기 화면에서 너무 오래 머문다").
        /// </summary>
        public static ResumeWork Prepare(StoryFlow flow, SuspendedBattle saved)
        {
            if (saved?.Setup == null || saved.StepId == null || saved.Format != SuspendedBattle.CurrentFormat) return null;
            var s = Copy(saved);
            var step = flow.LoadStep(s.StepId);
            flow.ApplyStepRules(s.Setup, step);
            var plan = new SortiePlan
            {
                Step = step,
                Setup = s.Setup,
                SupplyTaken = s.SupplyTaken,
                AutoSupply = s.AutoSupply,
                PreparedAtUnixSeconds = s.PreparedAtUnixSeconds,
                Compositions = s.Compositions,
                Location = s.Location,
                Defense = s.Defense,
                Hired = s.Hire?.ToForces(),
            };
            foreach (var kv in s.PlayerCorps) plan.PlayerCorps[kv.Key] = kv.Value;
            // 출진 때처럼 같은 설정으로 전투를 만든다 (전투는 설정을 바꾸지 않는다)
            return new ResumeWork
            {
                Plan = plan,
                Setup = CrowdSorties.Setup(flow.Defs, flow.Source, plan, s.MapId),
                Rules = CrowdRules.Load(flow.Source),
                Defs = flow.Defs,
                Commands = s.CrowdCommands ?? new List<CrowdCommand>(),
                Tick = s.Tick,
                MapId = s.MapId,
            };
        }

        /// <summary>멈춘 틱까지 기록대로 다시 돌린다 (데이터를 읽지 않음). 기록과 다르게 흐르면 null.</summary>
        public static ResumedBattle Run(ResumeWork w)
        {
            int cap = (int)Math.Max(0, Math.Min(int.MaxValue, w.Tick));
            var b = CrowdBattle.Replay(w.Rules, w.Setup, w.Defs.TroopTypes, w.Defs.TroopCounters, w.Defs.Skills, w.Commands, cap);
            foreach (var c in w.Commands) if (c.Tick == b.Tick && b.Tick >= w.Tick) b.Apply(c); // 그 틱 명령까지 내린 상태 (CrowdSorties.RunTo와 같음)
            if (b.IsOver || b.Tick != w.Tick || b.Commands.Count != w.Commands.Count) return null; // 기록과 다르게 흘렀다
            return new ResumedBattle { Plan = w.Plan, Crowd = b, CrowdSetup = w.Setup, MapId = w.MapId };
        }

        public static SuspendedBattle Read(ISaveStore store)
        {
            try { return store.Exists(SuspendedBattle.SaveKey) ? ReplayJson.Read<SuspendedBattle>(store.Read(SuspendedBattle.SaveKey)) : null; }
            catch (Exception) { return null; }
        }

        public static void Write(ISaveStore store, SuspendedBattle s)
        {
            if (s == null) Clear(store);
            else store.Write(SuspendedBattle.SaveKey, ReplayJson.Write(s));
        }

        public static void Clear(ISaveStore store)
        {
            if (store.Exists(SuspendedBattle.SaveKey)) store.Delete(SuspendedBattle.SaveKey);
        }
    }
}
