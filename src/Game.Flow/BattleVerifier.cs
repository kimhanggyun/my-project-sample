using System.Collections.Generic;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Foundation.Time;
using Game.Online;

namespace Game.Flow
{
    /// <summary>
    /// 서버 쪽 전투 검증·반영 (verification R-40): 서버가 가진 진행 상태에서 같은 출진 요청으로 출진 준비를 하고,
    /// 같은 시드·대결 선택·명령 기록으로 전투를 다시 돌려 기기가 낸 상태 지문·틱 수와 비교한다. 같으면 출진 확정 + 결과 반영.
    /// 전투가 결정적이라(R-29) 기기와 서버가 같은 답을 낸다. 백엔드 종류와 무관한 순수 C#.
    /// </summary>
    public sealed class BattleVerifier
    {
        private readonly StoryFlow _flow;
        private readonly IDataSource _source;
        private readonly DefinitionSet _defs;

        public BattleVerifier(DefinitionSet defs, IDataSource source, ITimeProvider time)
        {
            _flow = new StoryFlow(defs, source, time);
            _source = source;
            _defs = defs;
        }

        /// <summary>
        /// 서버 쪽 한 번에: 기록 시각 검사(R-42) → 그 시각으로 검증·반영(R-40). 맞으면 json = 새 세이브, at = 기록 시각 (새 세이브 시각).
        /// Revision 검사는 부르는 쪽 (저장소).
        /// </summary>
        /// <param name="findListing">고용 등록 찾기 (등록 id → 등록, 없으면 null). 고용이 있는 제출에 필요 (R-43).</param>
        /// <param name="accountId">제출한 계정 (내 등록은 고용할 수 없다).</param>
        /// <param name="hired">맞으면 고용 내역 (서버가 등록자 보상을 만든다). 고용이 없으면 null.</param>
        /// <summary>제출 하나의 크기 상한 (검토 보고서 7-18): 명령 기록 수 · 명령 하나의 길 점 수 · 편성 · 고용 · 위임 목록 길이. 넘으면 다시 돌려 보지 않고 거절.</summary>
        public const int MaxCommands = 5000;
        public const int MaxCommandPoints = 64;
        public const int MaxListed = 100;

        public static bool TooLarge(BattleSubmission s)
        {
            if (s == null) return false;
            if ((s.Compositions?.Count ?? 0) > MaxListed || (s.Hires?.Count ?? 0) > MaxListed || (s.DelegateGenerals?.Count ?? 0) > MaxListed) return true;
            if (s.CrowdCommands == null) return false;
            if (s.CrowdCommands.Count > MaxCommands) return true;
            foreach (var c in s.CrowdCommands) if (c?.Points != null && c.Points.Count > MaxCommandPoints) return true;
            return false;
        }

        public static BattleVerdict VerifySave(DefinitionSet defs, IDataSource source, CloudSave save, BattleSubmission s, long nowUnixSeconds, out string json, out long at,
            out HiredForces hired, System.Func<string, HireListing> findListing = null, string accountId = null, IReadOnlyList<HireLogEntry> hireLog = null,
            System.Func<string, TerritoryDefense> findDefense = null, System.Func<string, string> findMap = null)
        {
            json = null;
            hired = null;
            at = RecordTime.Resolve(s?.PlayedAtUnixSeconds ?? 0, nowUnixSeconds);
            if (s == null || !RecordTime.Allowed(save.SavedAtUnixSeconds, at, nowUnixSeconds))
                return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadTime };
            var state = SaveJson.Read(save.Json);
            if (state == null || TooLarge(s)) return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie };
            if (s.Hires != null && s.Hires.Count > 0)
            {
                if (findListing == null || s.Compositions == null) return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie };
                // 떠돌이 용병은 저장되지 않는다: id로 그 전투 시각의 것을 다시 만든다 (R-212)
                long playedAt = at;
                hired = new HireRules(defs).Resolve(s.Hires, id => Wanderers.IsWanderer(id) ? Wanderers.Find(defs, state, accountId, id, playedAt) : findListing(id), accountId, state, out var error);
                if (hired == null) return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie };
                if (HireBook.CheckLimits(defs.Balance, hireLog, s.Hires, at) != null) { hired = null; return new BattleVerdict { Valid = false, Reason = VerdictReasons.HireLimit }; }
            }
            // 영토: 서버의 지금 수비 편성과 같은 판이어야 같은 전투 (R-48)
            TerritoryDefense defense = null;
            bool band = Bands.IsStep(s.StepId); // 떠돌이 부대 (R-218): 장부에 없다 — 적 · 전장은 키에서
            if (TerritoryBattles.IsTerritoryStep(s.StepId) && !band)
            {
                defense = findDefense?.Invoke(TerritoryBattles.RegionOf(s.StepId));
                if ((defense?.Version ?? 0) != s.DefenseVersion) { hired = null; return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie }; }
            }
            var clock = new ManualTimeProvider(System.DateTimeOffset.FromUnixTimeSeconds(at));
            string mapId = s.CrowdCommands != null && CrowdSorties.IsFlagStep(s.StepId)
                ? band ? Bands.MapOf(TerritoryBattles.TryLoad(source), TerritoryBattles.RegionOf(s.StepId)) : findMap?.Invoke(TerritoryBattles.RegionOf(s.StepId)) : null; // 깃발전 전장은 서버 장부의 깃발 맵 (R-168)
            var v = new BattleVerifier(defs, source, clock).VerifyAndApply(state, s, hired, defense, mapId, out _);
            if (!v.Valid) hired = null;
            if (v.Valid) json = SaveJson.Write(state);
            // 새 세이브 시각 (= 고용 기록 시각): 지금까지, 그리고 앞 세이브 시각보다 뒤로 가지 않게 — 전투 시각은 시계 차이만큼 앞이어도 받지만 (RecordTime.Allowed)
            // 그 시각을 그대로 적으면 제출마다 세이브 시각을 뒤로 물릴 수 있었다 (2026-12-06 검토 7-6). 행동 쪽 (ActionVerifier)은 처음부터 이렇게 한다
            at = System.Math.Max(save.SavedAtUnixSeconds, System.Math.Min(at, nowUnixSeconds));
            return v;
        }

        public static SortieRequest RequestOf(BattleSubmission s, HiredForces hired = null, TerritoryDefense defense = null) => new SortieRequest
        {
            Defense = defense,
            Compositions = s.Compositions == null ? null : PlayerActionRunner.FromActionCorps(s.Compositions),
            Location = s.Location,
            Hired = hired,
            StepId = s.StepId,
            Seed = s.Seed,
            Delegate = s.Delegate,
            DelegateGenerals = new List<string>(s.DelegateGenerals ?? new List<string>()),
            ContestChoices = s.ContestChoices == null ? new Dictionary<string, List<string>>() : new Dictionary<string, List<string>>(s.ContestChoices),
        };

        /// <summary>
        /// 검증하고 맞으면 state에 반영한다 (출진 확정 → 결과 반영). 틀리면 state는 그대로.
        /// </summary>
        public BattleVerdict VerifyAndApply(CampaignState state, BattleSubmission s, out BattleReport report) => VerifyAndApply(state, s, null, null, out report);

        public BattleVerdict VerifyAndApply(CampaignState state, BattleSubmission s, HiredForces hired, out BattleReport report) => VerifyAndApply(state, s, hired, null, out report);

        public BattleVerdict VerifyAndApply(CampaignState state, BattleSubmission s, HiredForces hired, TerritoryDefense defense, out BattleReport report) =>
            VerifyAndApply(state, s, hired, defense, null, out report);

        public BattleVerdict VerifyAndApply(CampaignState state, BattleSubmission s, HiredForces hired, TerritoryDefense defense, string mapId, out BattleReport report)
        {
            report = null;
            // 출진 시각(시계) 기준 시간 경과: 기기도 출진 직전에 같은 처리를 한다 (부상 회복·부상병 자연 회복, R-61)
            _flow.Tick(state);
            SortiePlan plan;
            try { plan = _flow.Prepare(state, RequestOf(s, hired, defense)); }
            catch (System.Exception) { return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie }; }
            if (!plan.Ok) return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie };

            BattleResult result;
            if (s.CrowdCommands != null)
            {
                // 병사 단위 전투 (R-166 깃발전 · R-170 이야기): 같은 설정 · 명령 기록으로 다시 돌린다. 깃발전 전장 = 서버의 깃발 맵, 이야기 = 스텝의 맵
                Game.Battle.Model.Crowd.CrowdBattle crowd;
                try { crowd = CrowdSorties.Replay(_defs, _source, CrowdSorties.Setup(_defs, _source, plan, mapId), s.CrowdCommands, s.ClaimedTicks); }
                catch (System.Exception) { return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie }; }
                // 끝난 전투만 받는다: 0틱 · 중간 틱까지만 낸 기록도 지문 · 틱은 맞아서, 전에는 손실 없는 "패배"로 반영됐다 (깃발전이면 대상 깃발에 보호 시간까지 — 2026-12-06 검토 7-5).
                // 기기는 끝난 뒤에만 올린다 ([물러나기]도 후퇴 명령을 내리고 끝까지 돌린다)
                if (!crowd.IsOver) return new BattleVerdict { Valid = false, Reason = VerdictReasons.Mismatch, Ticks = crowd.Tick };
                result = CrowdSorties.Result(crowd, plan);
            }
            else return new BattleVerdict { Valid = false, Reason = VerdictReasons.BadSortie }; // 옛 전투 기록은 받지 않음 (병사 단위 전투만)
            var verdict = new BattleVerdict { Hash = result.StateHash.ToString("x16"), Ticks = result.Ticks, Winner = result.Winner };
            if (verdict.Hash != s.ClaimedHash || verdict.Ticks != s.ClaimedTicks)
            {
                verdict.Reason = VerdictReasons.Mismatch;
                return verdict;
            }
            if (!_flow.Confirm(state, plan))
            {
                verdict.Reason = VerdictReasons.BadSortie;
                return verdict;
            }
            report = _flow.ApplyResult(state, plan, result);
            // 깃발전 수비 남은 병력 (R-193): 수비 부대 "D1_슬롯" → 남은 인원 (수비가 이기면 깃발 사본에 반영)
            if (defense != null && CrowdSorties.IsFlagStep(s.StepId) && result.Corps != null)
            {
                verdict.DefenseLeft = new Dictionary<string, long>();
                foreach (var c in result.Corps)
                    if (c.Team != StoryFlow.PlayerTeam && c.Units != null)
                        foreach (var u in c.Units) if (u.UnitId != null) verdict.DefenseLeft[u.UnitId] = u.RemainingTroops;
            }
            if (hired != null)
            {
                hired.StepId = s.StepId;
                hired.Outcomes.Clear();
                hired.Outcomes.AddRange(HireBook.Outcomes(plan, result, hired));
                hired.Replay = hired.Outcomes.Count > 0 ? ReplayService.Capture(plan, result, 0, mapId) : null; // 내 용병이 고용된 전투 녹화 (R-120)
            }
            verdict.Valid = true;
            verdict.Reason = VerdictReasons.Ok;
            return verdict;
        }
    }
}
