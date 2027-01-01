using System.Collections.Generic;
using Game.Battle.Model.Contests;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Data.Rules;
using Game.Foundation.Random;
using Game.Online;
using Game.Progression;

namespace Game.Flow
{
    /// <summary>대결 전적·성장 보상 반영 (전투 대결·연습 대결 공통, general-growth.md 2.2·2.3).</summary>
    public static class ContestRecords
    {
        /// <summary>
        /// outcome: win / loss / retreat / draw, points = 이기면 받고 지거나 물러나면 잃는 점수 (이미 보상을 받은 점수 아래로는 안 내려감). 새로 받은 성장 보상을 돌려준다 (능력치·특성은 이미 반영).
        /// 숨은 보상으로 이어진 것(맹장)은 여기에 없고 secrets에 담긴다: 처음이면 도감이 열리고, 이미 가진 특성이면 특성서로 보관.
        /// </summary>
        public static List<GrowthReward> Record(DefinitionSet defs, RuleFlags flags, CampaignState state, GeneralState g, string contestId, string outcome, long points, long nowUnixSeconds, List<FoundSecret> secrets) =>
            Record(defs, flags, state, g, contestId, outcome, points, nowUnixSeconds, secrets, out _);

        /// <summary>같은 것 + 실제로 바뀐 점수 (changed, 지면 음수).</summary>
        public static List<GrowthReward> Record(DefinitionSet defs, RuleFlags flags, CampaignState state, GeneralState g, string contestId, string outcome, long points, long nowUnixSeconds, List<FoundSecret> secrets, out long changed)
        {
            changed = GrowthEngine.RecordContest(g.Records, contestId, outcome, points, GrowthEngine.RewardedUpTo(defs.GrowthTracks, Counters.Points(contestId), g.GrantedRewards));
            var rewards = GrowthEngine.Evaluate(defs.GrowthTracks, flags, g.Records, g.GrantedRewards);
            foreach (var r in rewards)
            {
                if (r.Stat != null)
                {
                    g.StatGrowth.TryGetValue(r.Stat, out var v);
                    g.StatGrowth[r.Stat] = v + r.Add;
                }
                if (r.Secret != null) { secrets.Add(SecretEngine.GrantByGrowth(state, g, r, nowUnixSeconds)); continue; }
                if (r.Trait != null && !g.LearnedTraits.Contains(r.Trait)) g.LearnedTraits.Add(r.Trait);
            }
            rewards.RemoveAll(r => r.Secret != null);
            return rewards;
        }

        /// <summary>대결 결과에서 한쪽("A"/"B")의 결과.</summary>
        public static string OutcomeOf(ContestResult c, string side) =>
            c.End == ContestEnds.Retreat ? (c.Retreater == side ? "retreat" : "win")
            : c.Winner == null ? "draw" : (c.Winner == side ? "win" : "loss");
    }

    /// <summary>
    /// 연습 대결 한 판 (화면이 한 라운드씩 진행). 내 선택 → 상대 AI 선택 → 라운드 순서라,
    /// 같은 시드와 선택 기록으로 <see cref="PracticeService.Apply"/>가 똑같이 다시 돌린다 (서버 검증).
    /// </summary>
    public sealed class PracticeMatch
    {
        private readonly IContestChooser _opponent;
        public ContestSession Session { get; }
        public string GeneralId { get; }
        public string ContestId { get; }
        public string OpponentId { get; }
        public ulong Seed { get; }
        public List<string> Choices { get; } = new List<string>();
        public bool IsOver => Session.IsOver;

        internal PracticeMatch(ContestSession session, IContestChooser opponent, string generalId, string contestId, string opponentId, ulong seed)
        {
            Session = session;
            _opponent = opponent;
            GeneralId = generalId;
            ContestId = contestId;
            OpponentId = opponentId;
            Seed = seed;
        }

        /// <summary>내 행동 하나 (고를 수 없으면 false).</summary>
        public bool Play(string myAction)
        {
            if (Session.IsOver || !Session.CanChoose(Session.A, myAction)) return false;
            string theirs = _opponent.Choose(Session, Session.B, Session.A);
            Choices.Add(myAction);
            return Session.Play(myAction, theirs);
        }

        /// <summary>끝난 판을 행동으로 (세이브에 반영·서버 제출). 끝나지 않았으면 중간에 나간 것 = 물러남으로 진다.</summary>
        public PlayerAction ToAction(long nowUnixSeconds) => new PlayerAction
        {
            Kind = ActionKinds.ContestPractice, GeneralId = GeneralId, ContestId = ContestId, OpponentId = OpponentId,
            Seed = Seed, Choices = new List<string>(Choices), Quit = !IsOver, DoneAtUnixSeconds = nowUnixSeconds,
        };
    }

    public sealed class PracticeOutcome
    {
        public ContestResult Result { get; internal set; }
        /// <summary>win / loss / retreat / draw.</summary>
        public string Outcome { get; internal set; }
        /// <summary>바뀐 점수 (이기면 +, 지거나 물러나면 −, 무승부 0).</summary>
        public long Points { get; internal set; }
        /// <summary>이 판으로 연 숨은 보상.</summary>
        public List<FoundSecret> Secrets { get; } = new List<FoundSecret>();
        public List<GrowthReward> Rewards { get; internal set; } = new List<GrowthReward>();
    }

    /// <summary>
    /// 연습 대결 (general-growth.md 2.4, R-59): 장수 키우기에서 AI 상대와 일기토·논쟁.
    /// 이기면 상대마다 정한 점수를 얻고 지거나 물러나면 그만큼 잃는다 → 점수로 성장 보상 (경험치는 없음). 하루 횟수 상한은 데이터(0 = 없음, 서버 연동 후 서버 값).
    /// </summary>
    public sealed class PracticeService
    {
        public const string Ok = "ok";
        public const string NoGeneral = "noGeneral";
        public const string Captured = "captured";
        public const string NoContest = "noContest";
        public const string NoOpponent = "noOpponent";
        public const string DailyLimit = "dailyLimit";
        public const long SecondsPerDay = 86400;

        private readonly DefinitionSet _defs;
        private readonly RuleFlags _flags;

        public PracticeService(DefinitionSet defs)
        {
            _defs = defs;
            _flags = defs.ResolveFlags();
        }

        /// <summary>그 시각의 날 번호 (<see cref="GameDay"/> — 출석 · 교환과 같은 하루).</summary>
        public static long DayOf(DefinitionSet defs, long unixSeconds) => GameDay.Of(defs, unixSeconds);

        /// <summary>오늘 한 연습 횟수.</summary>
        public static int TodayCount(DefinitionSet defs, CampaignState s, long nowUnixSeconds) => s.PracticeDay >= DayOf(defs, nowUnixSeconds) ? s.PracticeCount : 0; // 되돌린 시각도 센 것 그대로

        public string Check(CampaignState state, string generalId, string contestId, string opponentId, long nowUnixSeconds)
        {
            var g = generalId == null ? null : state.FindGeneral(generalId);
            if (g == null) return NoGeneral;
            if (g.Status == GeneralStatus.Captured) return Captured;
            if (contestId == null || !_defs.Contests.ContainsKey(contestId)) return NoContest;
            if (opponentId == null || _defs.Practice.Opponent(opponentId) == null) return NoOpponent;
            int limit = _defs.Practice.DailyLimit;
            if (limit > 0 && TodayCount(_defs, state, nowUnixSeconds) >= limit) return DailyLimit;
            return Ok;
        }

        /// <summary>새 판 (검사를 통과하지 못하면 null).</summary>
        public PracticeMatch Start(CampaignState state, string generalId, string contestId, string opponentId, ulong seed, long nowUnixSeconds)
        {
            if (Check(state, generalId, contestId, opponentId, nowUnixSeconds) != Ok) return null;
            var def = _defs.Contests[contestId];
            var g = state.FindGeneral(generalId);
            var opp = _defs.Practice.Opponent(opponentId);
            var rng = new SeededRandom(seed);
            var me = new ContestFighter(generalId, CorpsValidator.EffectiveStat(_defs, g, def.Stat), _defs.Generals[generalId].Temperament);
            var them = new ContestFighter(opponentId, opp.Stat, opp.Temperament);
            var session = new ContestSession(def, me, them, rng);
            return new PracticeMatch(session, new AiContestChooser(_defs.Ai, rng), generalId, contestId, opponentId, seed);
        }

        /// <summary>
        /// 행동을 세이브에 반영: 같은 시드·선택으로 다시 돌려 (선택이 그 라운드에 고를 수 없거나 모자라거나 남으면 실패. 중간에 나간 판(Quit)은 모자라야 하고 물러남으로 진다),
        /// 전적·점수·성장 보상·오늘 횟수. 실패하면 null이고 세이브는 그대로.
        /// </summary>
        public PracticeOutcome Apply(CampaignState state, PlayerAction a)
        {
            if (a?.Choices == null || a.Choices.Count == 0 && !a.Quit) return null;
            long now = a.DoneAtUnixSeconds;
            var match = Start(state, a.GeneralId, a.ContestId, a.OpponentId, a.Seed, now);
            if (match == null) return null;
            foreach (var c in a.Choices)
                if (match.IsOver || !match.Play(c)) return null;
            if (match.IsOver == a.Quit) return null;

            var g = state.FindGeneral(a.GeneralId);
            var result = match.Session.Result;
            var o = new PracticeOutcome { Result = result, Outcome = a.Quit ? "retreat" : ContestRecords.OutcomeOf(result, "A") };
            long points = _defs.Practice.Opponent(a.OpponentId).Points;
            o.Rewards = ContestRecords.Record(_defs, _flags, state, g, a.ContestId, o.Outcome, points, now, o.Secrets, out var changed);
            o.Points = changed;
            long day = DayOf(_defs, now);
            if (day > state.PracticeDay) { state.PracticeDay = day; state.PracticeCount = 0; } // 날이 앞으로 갈 때만 (2026-12-06 검토 7-2)
            state.PracticeCount++;
            return o;
        }

        /// <summary>장수의 대결 전적 한 줄 (승·패·퇴각·무·연승).</summary>
        public static (long wins, long losses, long retreats, long draws, long streak) RecordOf(GeneralState g, string contestId)
        {
            long V(string k) => g.Records.TryGetValue(k, out var v) ? v : 0;
            return (V(Counters.Wins(contestId)), V(Counters.Losses(contestId)), V(Counters.Retreats(contestId)), V(Counters.Draws(contestId)), V(Counters.Streak(contestId)));
        }

        /// <summary>다음 성장 보상까지 (트랙 → 규칙마다: 카운터 값 / 목표, 보상 설명용 정의). 숨은 보상으로 이어진 것은 빼고, "몇마다"는 지난 보상 뒤로 센 값.</summary>
        public List<(GrowthTrackDef track, GrowthRuleDef rule, long value, long target)> Progress(GeneralState g)
        {
            var list = new List<(GrowthTrackDef, GrowthRuleDef, long, long)>();
            foreach (var t in _defs.GrowthTracks)
            {
                if (t.Flag != null && !_flags.IsEnabled(t.Flag)) continue;
                foreach (var r in t.Rules)
                {
                    if (r.Secret != null) continue;
                    g.Records.TryGetValue(r.Counter, out var value);
                    long target;
                    if (r.Every > 0) { value %= r.Every; target = r.Every; }
                    else if (r.AtLeast.HasValue) { if (value >= r.AtLeast.Value && r.Once) continue; target = r.AtLeast.Value; }
                    else continue;
                    list.Add((t, r, value, target));
                }
            }
            return list;
        }
    }
}

namespace Game.Flow
{
    /// <summary>
    /// 연습 대결을 전투 대결 화면(ContestScreen)으로 보여 주는 어댑터 (R-59): 장수가 마주 서서 라운드마다 움직인다.
    /// 선택은 그대로 <see cref="PracticeMatch"/>에 들어가고, 끝나면 같은 시드·선택을 행동으로 반영한다 (서버도 같은 규칙).
    /// </summary>
    public sealed class PracticeContestPlay : IContestPlay
    {
        private readonly PracticeMatch _match;
        private readonly Game.Data.Defs.DefinitionSet _defs;

        public PracticeContestPlay(Game.Data.Defs.DefinitionSet defs, PracticeMatch match)
        {
            _defs = defs;
            _match = match;
        }

        public PracticeMatch Match => _match;
        public Game.Data.Defs.ContestDef Def => _match.Session.Def;
        public string GeneralA => _match.GeneralId;
        /// <summary>연습 상대 id (장수가 아니다, 이름은 practice.json nameKey).</summary>
        public string GeneralB => _match.OpponentId;
        public ulong Seed => _match.Seed;
        public IReadOnlyList<string> Choices => _match.Choices;
        public bool IsOver => _match.IsOver;
        public Game.Battle.Model.Contests.ContestResult Result => _match.Session.Result;
        public List<Game.Battle.Model.Contests.ContestRound> Rounds() => new List<Game.Battle.Model.Contests.ContestRound>(_match.Session.Rounds);
        public List<string> Available() => IsOver ? new List<string>() : _match.Session.Available(_match.Session.A);
        public bool Choose(string actionId) => _match.Play(actionId);

        public string ChooseRandom(ulong seed)
        {
            var options = Available();
            options.RemoveAll(id => Def.Action(id).Base == Game.Battle.Model.Contests.ContestBase.Retreat); // 못 고른 사이에 물러나 지는 일이 없게
            if (options.Count == 0) return null;
            var rng = new Game.Foundation.Random.SeededRandom(unchecked(seed + (ulong)_match.Choices.Count * 0x9E3779B97F4A7C15UL));
            string pick = options[rng.NextInt(0, options.Count)];
            return Choose(pick) ? pick : null;
        }

        /// <summary>자동: 이번 라운드 내 행동을 AI가 고른다 (물러나지는 않는다). 고른 행동 id, 끝났으면 null. 기록에는 고른 행동으로 남는다.</summary>
        public string ChooseAuto()
        {
            var s = _match.Session;
            if (s.IsOver) return null;
            ulong seed = unchecked((_match.Seed ^ 0xA5A5A5A5UL) + (ulong)_match.Choices.Count * 0x9E3779B97F4A7C15UL); // 라운드마다 따로 — 켰다 꺼도 같은 라운드는 같은 선택
            var ai = new Game.Battle.Model.Contests.AiContestChooser(_defs.Ai, new Game.Foundation.Random.SeededRandom(seed), mayRetreat: false);
            string pick = ai.Choose(s, s.A, s.B);
            return _match.Play(pick) ? pick : ChooseRandom(_match.Seed);
        }
    }
}
