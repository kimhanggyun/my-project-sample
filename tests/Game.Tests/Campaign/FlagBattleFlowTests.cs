using System;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using System.Linq;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using Game.Flow;
using Game.Foundation.Geo;
using Game.Foundation.Math;
using Game.Online;
using Game.Territory;
using Xunit;
using Xunit.Abstractions;

namespace Game.Tests.Campaign
{
    /// <summary>영지 깃발전 연결 (R-163 · R-166 · R-167 · R-168): 맵 고르기, 출진 준비 → 깃발전, 서버 다시 돌려 확인, 뺏기 · 없애기, 하루 잃는 상한 · 계급 차, 수비판.</summary>
    public class FlagBattleFlowTests
    {
        private readonly ITestOutputHelper _out;
        public FlagBattleFlowTests(ITestOutputHelper output) { _out = output; }

        private const string Here = "37.5665,126.978";
        private const long Now = 1_800_000_000;
        private static TerritoryDefs Defs => TerritoryDefs.Load(Kit.Source);
        private static FlagDefs Flags => Defs.Flags;

        private static TerritoryOwner Rival(string account = "rival", string at = "37.568,126.978", string general = "general_b", string map = null)
        {
            GeoPoint.TryParse(at, out var p);
            var o = new TerritoryOwner { RegionId = FlagDefs.KeyOf(Flags.CellOf(p)), OwnerAccountId = account, GeneralId = general, GeneralIds = new List<string> { general },
                RadiusM = 3000, SinceUnixSeconds = Now, CollectedUnixSeconds = Now, MapId = map, OwnerRank = Kit.Veteran().LordLevel };
            o.Defense = TerritoryDefenses.SnapshotGeneral(Kit.D, Kit.Veteran(), general, out _);
            o.Defense.Version = 1;
            o.Defense.OwnerAccountId = account;
            return o;
        }

        [Fact(DisplayName = "R-168 지도 목록에도 깃발 맵 · 주인 계급이 온다 (빠지면 기기는 평원, 서버는 깃발 맵으로 다시 돌려 공성전이 늘 거절됨)")]
        public void ViewKeepsFlagMap()
        {
            var o = Rival(map: "crowd_forest");
            o.OwnerRank = 7; o.LossDay = 3; o.LossCount = 2; o.SiegeAttackerId = "me"; o.SiegeStartedAtUnixSeconds = Now;
            var owners = new Dictionary<string, TerritoryOwner> { [o.RegionId] = o };
            var v = TerritoryLedger.View(Defs, owners, "me", Now).Owners.Single();
            Assert.Equal("crowd_forest", v.MapId);
            Assert.Equal("crowd_forest", CrowdSorties.MapOf(Flags, v));
            Assert.Equal(7, v.OwnerRank);
            Assert.Equal(2, v.LossCount);
            Assert.Equal("me", v.SiegeAttackerId);
            // 공격 시간이 지난 공성전 기록은 목록에 없다 (거절 · 그만둔 공격의 기록이 남아 "공격받는 중"이 계속 뜨던 것)
            long later = Now + Flags.SiegePrepSeconds + Flags.SiegeWindowSeconds + 1;
            Assert.Null(TerritoryLedger.View(Defs, owners, "me", later).Owners.Single().SiegeAttackerId);
            Assert.False(TerritoryFlags.SiegeActive(Flags, o, later));
            Assert.True(TerritoryFlags.SiegeActive(Flags, o, Now));
        }

        [Fact(DisplayName = "R-168 꽂을 때 맵: 고른 맵 (flags.json maps), 모르는 맵 · 없으면 첫째 (평원) · 주인 계급 기록")]
        public void PlantPicksMap()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a", MapId = "crowd_forest" }, Now);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal("crowd_forest", r.Flag.MapId);
            Assert.Equal(state.LordLevel, r.Flag.OwnerRank);
            var r2 = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, Target = "37.5705,126.978", GeneralId = "general_b", MapId = "nowhere" }, Now);
            Assert.Equal(Flags.DefaultMap, r2.Flag.MapId);
            Assert.Equal("crowd_plain", Flags.DefaultMap);
            Assert.Equal("crowd_forest", CrowdSorties.MapOf(Flags, r.Flag));
            Assert.Equal("crowd_plain", CrowdSorties.MapOf(Flags, new TerritoryOwner()));
            foreach (var m in Flags.Maps) Assert.True(Kit.Source.Exists("Maps/" + m + ".json"), m);
        }

        private static (StoryFlow flow, SortiePlan plan, TerritoryOwner rival) Plan(TerritoryOwner rival = null, Game.Campaign.CampaignState state = null)
        {
            rival = rival ?? Rival();
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var plan = flow.Prepare(state ?? Kit.Veteran(), new SortieRequest { StepId = TerritoryBattles.StepIdOf(rival.RegionId), Seed = 5, Location = Here, Defense = rival.Defense });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            return (flow, plan, rival);
        }

        [Fact(DisplayName = "R-209 · R-210 출진 준비: 이미 가진 장수도 정의의 병종 적성을 받고, 부대 사기 · 훈련도가 전투까지 감 (깃발 수비 사본도)")]
        public void SortieCarriesAptitudeAndMorale()
        {
            var state = Kit.Veteran();
            foreach (var u in state.Units) { u.Morale = Fix.FromInt(91); u.Training = Fix.Parse("0.6"); }
            var (_, plan, _) = Plan(null, state);
            foreach (var c in plan.Setup.Corps) Assert.Equal(Kit.D.Generals[c.General.Id].Aptitude, c.General.Aptitude);
            var setup = CrowdSorties.Setup(Kit.D, Kit.Source, plan, "crowd_plain");
            Assert.All(setup.AllyUnits, u => Assert.Equal(((Fix?)Fix.FromInt(91), Fix.Parse("0.6")), (u.Morale, u.Training)));
            Assert.All(setup.EnemyUnits, u => Assert.Equal((Fix?)Kit.D.Campaign.MoraleBase, u.Morale)); // 수비 사본 = 꽂을 때 부대 사기
        }

        [Fact(DisplayName = "R-97 깃발 전투 승리 경험치: 틀의 300 × 전투 배율 = 30")]
        public void WinExp() =>
            Assert.Equal(30, Game.Progression.LevelEngine.BattleExp(Kit.D.Levels, TerritoryBattles.StepFor(TerritoryBattles.TryLoad(Kit.Source), Rival().RegionId).RewardExp));

        [Fact(DisplayName = "R-184 출진 군단 한도: 스텝에 maxCorps가 없으면 계급 판 한도(9) — 깃발전에 5군단도 한도 오류 없음")]
        public void CorpsLimitFollowsRank()
        {
            var state = Kit.Veteran();
            var rival = Rival();
            var five = new List<Game.Campaign.Roster.CorpsComposition>();
            for (int i = 0; i < 5; i++) five.Add(Game.Campaign.Roster.FormationEditor.Copy(state.Compositions[i % state.Compositions.Count]));
            var plan = new StoryFlow(Kit.D, Kit.Source, Kit.Clock()).Prepare(state, new SortieRequest { StepId = TerritoryBattles.StepIdOf(rival.RegionId), Seed = 5, Location = Here, Defense = rival.Defense, Compositions = five });
            Assert.DoesNotContain(plan.Errors, e => Game.Foundation.Why.Is(e, "corps.overCap") || Game.Foundation.Why.Is(e, "sortie.tooManyCorps"));
            Assert.Equal(9, Game.Campaign.Roster.Army.Rank(Kit.D, state).Corps);
        }

        [Fact(DisplayName = "R-163 출진 준비 → 깃발전: 군단마다 부대 하나 (병사 = 병력 ÷ troopsPerSoldier), 공격 = 아래 · 수비 = 깃발, 수비판 자리 · 자세 · 매복 · 함정")]
        public void SetupFromSortie()
        {
            var (_, plan, rival) = Plan();
            var rules = CrowdRules.Load(Kit.Source);
            var setup = CrowdSorties.Setup(Kit.D, Kit.Source, plan, "crowd_plain");
            int allyCorps = plan.Setup.Corps.Count(c => c.Team == StoryFlow.PlayerTeam && !c.Reserve);
            Assert.Equal(allyCorps, setup.AllyUnits.Count);
            Assert.Single(setup.EnemyUnits);
            Assert.True(setup.FlagBattle);
            Assert.Equal(CrowdBattle.Enemy, setup.FlagDefender);
            var first = plan.Setup.Corps.First(c => c.Team == StoryFlow.PlayerTeam);
            long troops = first.Units.Sum(u => u.Troops);
            var spec = setup.AllyUnits.First(u => u.Key == first.Id);
            Assert.Equal(CrowdBridge.SoldiersFor(rules, troops), spec.Count);
            Assert.Equal((int)System.Math.Min(rules.GridMaxCount, (troops + rules.TroopsPerSoldier - 1) / rules.TroopsPerSoldier), spec.Count);
            Assert.Single(setup.AllyUnits, u => u.Commander);
            Assert.Equal(CrowdUnitSpec.Behaviors.Delegate, setup.EnemyUnits[0].Behavior); // 지킴 (AI)

            // 수비판: 뒷줄 왼쪽 · 제자리 · 매복, 함정 둘
            rival.Defense.Board = new DefenseBoard
            {
                Places = { new CrowdBoardPlace { GeneralId = "general_b", Row = 2, Col = 0, Stance = CrowdStances.Hold, Ambush = true } },
                Traps = { new BoardTrap { Kind = CrowdTrapKinds.Pit, X = Fix.FromInt(30), Y = Fix.FromInt(60) }, new BoardTrap { Kind = CrowdTrapKinds.Slow, X = Fix.FromInt(20), Y = Fix.FromInt(60) } },
            };
            var (_, plan2, _) = Plan(rival);
            var s2 = CrowdSorties.Setup(Kit.D, Kit.Source, plan2, "crowd_forest");
            var e = Assert.Single(s2.EnemyUnits);
            Assert.Equal((2, 0), (e.Row, e.Col));
            Assert.Equal(CrowdUnitSpec.Behaviors.Hold, e.Behavior);
            Assert.True(e.Ambush);
            Assert.Equal(2, s2.Traps.Count);
            Assert.All(s2.Traps, t => Assert.Equal(CrowdBattle.Enemy, t.Team));
            var b = CrowdSorties.New(Kit.D, Kit.Source, s2);
            Assert.Equal(b.Commander(CrowdBattle.Enemy).General.Pos, b.FlagPos.Value);
            Assert.Equal(2, b.Traps.Count);
        }

        /// <summary>기기에서 한 판: 우리 부대 모두 위임 (AI가 깃발로) + 처음에 명령 몇 개.</summary>
        private static CrowdBattle PlayOnDevice(SortiePlan plan, string map, int maxTicks = 3000)
        {
            var b = CrowdSorties.New(Kit.D, Kit.Source, CrowdSorties.Setup(Kit.D, Kit.Source, plan, map));
            var mine = b.Armies.Where(a => a.Team == CrowdBattle.Ally).ToList();
            for (int t = 0; t < maxTicks && !b.IsOver; t++)
            {
                if (t == 3) foreach (var a in mine) b.SetDelegated(a.Id, true);
                if (t == 30) b.UseSkill(mine[0].Id, CrowdBattle.Rally);
                b.Step();
            }
            return b;
        }

        [Fact(DisplayName = "R-166 서버 확인: 같은 출진 준비 + 명령 기록으로 다시 돌리면 같은 지문 · 틱 → 반영 (병력 손실), 지문이 다르면 mismatch")]
        public void ServerReplaysCrowdBattle()
        {
            var (_, plan, rival) = Plan();
            var device = PlayOnDevice(plan, "crowd_plain");
            _out.WriteLine($"device: tick {device.Tick} winner {device.Winner} {device.EndReason} flag {device.FlagProgress} commands {device.Commands.Count}");
            Assert.True(device.Commands.Count >= 2);
            var s = CrowdSorties.SubmissionOf(plan, device, 1, FlagActions.Remove);
            Assert.Equal(FlagActions.Remove, s.FlagAction);

            // JSON으로 오가도 같게
            var wire = OnlineJson.Read<BattleSubmission>(OnlineJson.Write(s));
            Assert.Equal(s.CrowdCommands.Count, wire.CrowdCommands.Count);

            var server = Kit.Veteran();
            long before = server.Units.Sum(u => u.Troops);
            var verifier = new BattleVerifier(Kit.D, Kit.Source, Kit.Clock());
            var v = verifier.VerifyAndApply(server, wire, null, rival.Defense, "crowd_plain", out var report);
            Assert.True(v.Valid, v.Reason);
            Assert.Equal(s.ClaimedHash, v.Hash);
            Assert.Equal(device.Winner == CrowdBattle.Ally ? StoryFlow.PlayerTeam : device.Winner == CrowdBattle.Enemy ? StoryFlow.EnemyTeam : null, v.Winner);
            // 경험치 (2027-01-01 사용자: 대결 연습에서 깃발 전투로 옮김): 이기면 출진 장수마다 30, 지면 없음
            if (v.Winner == StoryFlow.PlayerTeam)
            {
                Assert.Equal(plan.PlayerCorps.Values.Select(c => c.GeneralId).Distinct().OrderBy(x => x), report.ExpGains.Keys.OrderBy(x => x));
                Assert.All(report.ExpGains.Values, x => Assert.Equal(30, x.gained));
            }
            else Assert.Empty(report.ExpGains);
            long after = server.Units.Sum(u => u.Troops);
            _out.WriteLine($"troops {before} -> {after}");
            Assert.True(after < before, "losses are applied");
            // 수비 남은 병력 (R-193): 수비 부대 "D1_슬롯"마다, 처음보다 많지 않음
            Assert.NotNull(v.DefenseLeft);
            Assert.NotEmpty(v.DefenseLeft);
            Assert.All(v.DefenseLeft.Keys, k => Assert.StartsWith("D1_", k));
            Assert.True(v.DefenseLeft.Values.Sum() <= TerritoryFlags.TroopsOf(Kit.D, rival, "general_b").now);

            // 세이브 시각은 뒤로 가지 않는다 (R-42): 전투 시각이 세이브 시각보다 조금 앞 (시계 차이 허용 안)이어도 새 세이브 시각 = 앞 세이브 시각.
            // 전에는 전투 시각이 그대로 새 세이브 · 고용 기록 시각이 되어, 제출마다 시각을 조금씩 뒤로 물릴 수 있었다
            Assert.True(wire.PlayedAtUnixSeconds > 0);
            long saved = wire.PlayedAtUnixSeconds + 100;
            var cloud = new Game.Online.CloudSave { Revision = 1, Json = SaveJson.Write(Kit.Veteran()), SavedAtUnixSeconds = saved };
            var vs = BattleVerifier.VerifySave(Kit.D, Kit.Source, cloud, OnlineJson.Read<BattleSubmission>(OnlineJson.Write(s)), saved + 10, out _, out long savedAt, out _,
                null, "me", null, _ => rival.Defense, _ => "crowd_plain");
            Assert.True(vs.Valid, vs.Reason);
            Assert.Equal(saved, savedAt);

            // 다른 맵(서버 장부의 맵이 다름) → 다른 전투
            var other = Kit.Veteran();
            var bad = new BattleVerifier(Kit.D, Kit.Source, Kit.Clock()).VerifyAndApply(other, OnlineJson.Read<BattleSubmission>(OnlineJson.Write(s)), null, rival.Defense, "crowd_forest", out _);
            Assert.False(bad.Valid);
            Assert.Equal(VerdictReasons.Mismatch, bad.Reason);
            // 지문을 바꾸면
            var forged = OnlineJson.Read<BattleSubmission>(OnlineJson.Write(s));
            forged.ClaimedHash = "0000000000000000";
            Assert.Equal(VerdictReasons.Mismatch, new BattleVerifier(Kit.D, Kit.Source, Kit.Clock()).VerifyAndApply(Kit.Veteran(), forged, null, rival.Defense, "crowd_plain", out _).Reason);
            // 깃발전 기록을 이야기 스텝으로 보내면 이야기 전투로 다시 돌림 (R-170) → 다른 전투
            var story = OnlineJson.Read<BattleSubmission>(OnlineJson.Write(s));
            story.StepId = "step01";
            Assert.False(new BattleVerifier(Kit.D, Kit.Source, Kit.Clock()).VerifyAndApply(Kit.Veteran(), story, null, rival.Defense, "crowd_plain", out _).Valid);
        }

        [Fact(DisplayName = "R-211 · R-212 용병을 데려간 깃발전: 출진 준비 → 기기 전투 → 서버가 떠돌이 용병을 다시 만들어 같은 결과, 값만 빠지고 이력 · 보상 · 깃발 수비에는 안 남음")]
        public void ServerReplaysWithWanderer()
        {
            var rival = Rival();
            var state = Kit.Veteran();
            state.Wallet["gold"] = 1_000_000;
            var clock = Kit.Clock();
            long now = clock.UtcNow.ToUnixTimeSeconds();
            var cloud = new Game.Online.CloudSave { Revision = 1, Json = SaveJson.Write(state), SavedAtUnixSeconds = now - 100 };
            var merc = Wanderers.Today(Kit.D, state, "me", now)[0];
            var draft = new HireDraft(Kit.D);
            draft.Take(merc);
            draft.MoveTo(2, 1);
            string chosen = state.LearnedFormations.First(f => f != draft.FormationOf(state)); // 처음 진형이 아닌 것
            Assert.True(draft.SetFormation(state, chosen));
            var (comps, hired) = draft.Build(state, "field", "me", out var error);
            Assert.Null(error);
            var flow = new StoryFlow(Kit.D, Kit.Source, clock);
            var plan = flow.TickAndPrepare(state, new SortieRequest { StepId = TerritoryBattles.StepIdOf(rival.RegionId), Seed = 5, Location = Here, Defense = rival.Defense, Compositions = comps, Hired = hired });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            Assert.Equal(4, plan.Setup.Corps.Count(c => c.Team == StoryFlow.PlayerTeam));
            Assert.Single(plan.Setup.Corps, c => c.General.Id == AvatarGeneral.HiredId);
            Assert.Equal(chosen, plan.Compositions.Single(c => c.GeneralId == AvatarGeneral.HiredId).Formation);
            Assert.True(flow.Confirm(state, plan));
            Assert.Equal(1_000_000 - merc.Price, state.Wallet["gold"]);
            var device = PlayOnDevice(plan, "crowd_plain");
            var s = OnlineJson.Read<BattleSubmission>(OnlineJson.Write(CrowdSorties.SubmissionOf(plan, device, 1)));
            var v = BattleVerifier.VerifySave(Kit.D, Kit.Source, cloud, s, now + 10, out var json, out _, out var settled, _ => null, "me", null, _ => rival.Defense, _ => "crowd_plain");
            Assert.True(v.Valid, v.Reason);
            var after = SaveJson.Read(json);
            Assert.True(after.Wallet["gold"] <= 1_000_000);
            Assert.Null(after.FindGeneral(AvatarGeneral.HiredId));
            Assert.DoesNotContain(after.Units, u => HireRules.IsHiredUnit(u.UnitId));
            Assert.NotEqual(AvatarGeneral.HiredId, TerritoryFlags.AttackerGeneral(s, after));
            Assert.NotNull(TerritoryFlags.AttackerGeneral(s, after));
            // 뒤처리: 고용 횟수는 세고, 이력 · 녹화 · 보상 우편은 없음
            var log = new List<HireLogEntry>();
            ServerSteps.SettleHire(Kit.D, new HireRules(Kit.D), settled, "me", now, now, log.AddRange, _ => null, (_, _) => throw new System.Exception("replay"), (_, _) => throw new System.Exception("record"), (_, _) => throw new System.Exception("mail"));
            Assert.Equal(merc.Id, Assert.Single(log).ListingId);
            // 다른 계정의 떠돌이 용병 id는 받지 않음 (없는 차례가 아니면 내용이 달라 다른 전투)
            Assert.False(BattleVerifier.VerifySave(Kit.D, Kit.Source, cloud, s, now + 10, out _, out _, out _, _ => null, "someone", null, _ => rival.Defense, _ => "crowd_plain").Valid);
            // 용병만 나간 공격: 깃발에 남을 내 장수 없음
            s.Compositions.RemoveAll(c => c.GeneralId != AvatarGeneral.HiredId);
            Assert.Null(TerritoryFlags.AttackerGeneral(s, after));
        }

        [Fact(DisplayName = "R-166 서버 확인: 끝나지 않은 전투 기록은 받지 않음 — 0틱 · 중간 틱까지만 낸 기록은 지문 · 틱이 맞아도 거절 (손실 없는 패배로 반영하지 않음)")]
        public void ServerRejectsUnfinishedBattle()
        {
            var (_, plan, rival) = Plan();
            foreach (int ticks in new[] { 0, 40 })
            {
                var device = PlayOnDevice(plan, "crowd_plain", ticks);
                Assert.False(device.IsOver);
                var s = OnlineJson.Read<BattleSubmission>(OnlineJson.Write(CrowdSorties.SubmissionOf(plan, device, 1)));
                Assert.Equal(ticks, s.ClaimedTicks);
                var server = Kit.Veteran();
                string before = SaveJson.Write(server);
                var v = new BattleVerifier(Kit.D, Kit.Source, Kit.Clock()).VerifyAndApply(server, s, null, rival.Defense, "crowd_plain", out var report);
                Assert.False(v.Valid);
                Assert.Equal(VerdictReasons.Mismatch, v.Reason);
                Assert.Null(report);
                Assert.Equal(before, SaveJson.Write(server)); // 세이브 그대로 (출진 확정 · 결과 반영 없음)
            }
        }

        [Fact(DisplayName = "R-163 이긴 뒤: 뺏기 = 내 깃발 (맵 그대로), 없애기 = 깃발이 사라짐, 창고는 둘 다 이긴 사람 것 (R-216)")]
        public void TakeOrRemove()
        {
            var me = Kit.Veteran();
            var rival = Rival(map: "crowd_pass");
            rival.CollectedUnixSeconds = Now - 3600;
            var owners = new Dictionary<string, TerritoryOwner> { [rival.RegionId] = rival };
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, rival.RegionId, true, "me", me, "general_a", Now, (w, m) => { });
            Assert.Equal("me", owners[rival.RegionId].OwnerAccountId);
            Assert.Equal("crowd_pass", owners[rival.RegionId].MapId);

            var rival2 = Rival(at: "37.569,126.979");
            rival2.CollectedUnixSeconds = Now - 3600;
            owners[rival2.RegionId] = rival2;
            var mails = new List<(string who, Mail m)>();
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, rival2.RegionId, true, "me", me, "general_a", Now, (w, m) => mails.Add((w, m)), null, remove: true);
            Assert.False(owners.ContainsKey(rival2.RegionId));
            Assert.Contains(mails, x => x.who == "me" && x.m.Kind == MailKinds.TerritoryLoot && x.m.Resource == "supply");
            Assert.Equal(MailKinds.FlagLost, Assert.Single(mails, x => x.who == "rival").m.Kind);
        }

        [Fact(DisplayName = "R-168 하루 잃는 상한: 주인이 그날 dailyLossCap개를 잃으면 남은 깃발은 다음 날(UTC)까지 못 침 · 새로 꽂은 깃발도 같음")]
        public void DailyLossCap()
        {
            var me = Kit.Veteran();
            int cap = Flags.DailyLossCap;
            Assert.True(cap >= 1);
            var owners = new Dictionary<string, TerritoryOwner>();
            var mine = Rival("me", Here); owners[mine.RegionId] = mine; // 겹친 내 깃발 (R-172)
            var lats = new[] { "37.568", "37.570", "37.572", "37.574", "37.576", "37.578" };
            var flags = new List<TerritoryOwner>();
            for (int i = 0; i <= cap; i++) { var f = Rival(at: lats[i] + ",126.978"); owners[f.RegionId] = f; flags.Add(f); }
            for (int i = 0; i < cap; i++)
            {
                Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, flags[i].RegionId, Now));
                TerritoryFlags.AfterSiege(Defs, Kit.D, owners, flags[i].RegionId, true, "me", me, "general_a", Now + i, (w, m) => { }, null, remove: true);
            }
            var last = flags[cap];
            Assert.Equal(cap, last.LossCount);
            Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, last.RegionId, Now + 100));
            // 다음 날은 다시
            long tomorrow = GameDay.NextAt(Kit.D, Now) + 10;
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, last.RegionId, tomorrow));
        }

        [Fact(DisplayName = "R-168 계급 차: 공격자 계급 − 주인 계급 > rankGapMax면 못 침 (예전 깃발 = 계급 0은 봄 안 함)")]
        public void RankGap()
        {
            var me = Kit.Veteran();
            var rival = Rival();
            var mine = Rival("me", Here);
            var owners = new Dictionary<string, TerritoryOwner> { [rival.RegionId] = rival, [mine.RegionId] = mine }; // 겹친 내 깃발 (R-172)
            rival.OwnerRank = me.LordLevel - Flags.RankGapMax;
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, rival.RegionId, Now));
            // R-214: 같은 연합원의 깃발은 못 친다
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, rival.RegionId, Now, who => who == "me" ? "x1" : "x2"));
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, rival.RegionId, Now, who => null));
            Assert.Contains("siege.ally", TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, rival.RegionId, Now, who => "x1"));
            rival.OwnerRank = me.LordLevel - Flags.RankGapMax - 1;
            if (rival.OwnerRank > 0) Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, rival.RegionId, Now));
            me.LordLevel = rival.OwnerRank + Flags.RankGapMax + 5;
            rival.OwnerRank = 1;
            Assert.NotNull(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, rival.RegionId, Now));
            rival.OwnerRank = 0;
            Assert.Null(TerritoryFlags.CheckSiege(Defs, Kit.D, me, "me", owners, rival.RegionId, Now));
        }

        [Fact(DisplayName = "R-167 수비판 저장: 내 깃발 장수만 · 칸 겹침 없음 · 아는 자세 · 함정 수 상한, 되면 판 + 1, 장수를 더하거나 회수해도 남음")]
        public void SaveBoard()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralIds = new List<string> { "general_a", "general_b" } }, Now).Flag;
            DefenseBoard Board(params CrowdBoardPlace[] p) => new DefenseBoard { Places = p.ToList() };
            FlagBoardRequest R(DefenseBoard b) => new FlagBoardRequest { FlagKey = flag.RegionId, Board = b };
            var ok = Board(new CrowdBoardPlace { GeneralId = "general_a", Row = 0, Col = 1, Stance = CrowdStances.Guard }, new CrowdBoardPlace { GeneralId = "general_b", Row = 2, Col = 2, Stance = CrowdStances.Advance, Ambush = true });
            Assert.Equal(PlantReasons.NotMine, TerritoryFlags.SetBoard(Defs, "other", owners, R(ok), Now).Reason);
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(new CrowdBoardPlace { GeneralId = "general_c", Row = 0, Col = 0 })), Now).Reason);
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(new CrowdBoardPlace { GeneralId = "general_a", Row = 0, Col = 0 }, new CrowdBoardPlace { GeneralId = "general_b", Row = 0, Col = 0 })), Now).Reason);
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(new CrowdBoardPlace { GeneralId = "general_a", Row = 3, Col = 0 })), Now).Reason);
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(new CrowdBoardPlace { GeneralId = "general_a", Row = 0, Col = 0, Stance = "dance" })), Now).Reason);
            var many = Board();
            for (int i = 0; i <= Flags.BoardTrapsMax; i++) many.Traps.Add(new BoardTrap { Kind = CrowdTrapKinds.Pit, X = Fix.FromInt(10 + i), Y = Fix.FromInt(50) });
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(many), Now).Reason);
            ok.Traps.Add(new BoardTrap { Kind = CrowdTrapKinds.Slow, X = Fix.FromInt(30), Y = Fix.FromInt(70) });
            var r = TerritoryFlags.SetBoard(Defs, "me", owners, R(ok), Now);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal(2, flag.Defense.Version);
            Assert.Equal(2, flag.Defense.Board.Places.Count);
            // 장수 회수 → 남은 장수 자리만, 함정은 그대로
            var rec = TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { "general_b" } }, Now + 10, (w, m) => { });
            Assert.True(rec.Ok);
            Assert.Single(flag.Defense.Board.Places);
            Assert.Single(flag.Defense.Board.Traps);
            // 공격받는 중엔 못 바꿈
            flag.SiegeAttackerId = "x"; flag.SiegeStartedAtUnixSeconds = Now; // 지금 살아 있는 공성전
            Assert.Equal(PlantReasons.UnderSiege, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board()), Now).Reason);
            // 회수도 못 함 (검토 7-8) — 깃발 · 세이브 그대로. 공성전 시간이 지나면 다시 됨
            int placesBefore = flag.Defense.Board.Places.Count;
            Assert.Equal(RecallReasons.UnderSiege, TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId }, Now + 20, (w, m) => { }).Reason);
            Assert.True(owners.ContainsKey(flag.RegionId));
            Assert.Equal(placesBefore, flag.Defense.Board.Places.Count);
            long over = Now + Flags.SiegePrepSeconds + Flags.SiegeWindowSeconds + 1;
            Assert.True(TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId }, over, (w, m) => { }).Ok);
        }

        [Fact(DisplayName = "R-188 매복 지점: boardAmbushMax개까지 · 자리 범위, 자리의 번호는 지점 수 안 · 지점 하나에 한 부대, 회수해도 남음")]
        public void SaveAmbushPoints()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralIds = new List<string> { "general_a", "general_b" } }, Now).Flag;
            BoardPoint P(int x, int y) => new BoardPoint { X = Fix.FromInt(x), Y = Fix.FromInt(y) };
            DefenseBoard Board(int a, int b, params BoardPoint[] pts) => new DefenseBoard
            {
                Places = { new CrowdBoardPlace { GeneralId = "general_a", Row = 0, Col = 1, AmbushPoint = a, Ambush = a > 0 }, new CrowdBoardPlace { GeneralId = "general_b", Row = 1, Col = 1, AmbushPoint = b, Ambush = b > 0 } },
                AmbushPoints = pts.ToList(),
            };
            FlagBoardRequest R(DefenseBoard b) => new FlagBoardRequest { FlagKey = flag.RegionId, Board = b };
            Assert.Equal(3, Flags.BoardAmbushMax);
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(1, 1, P(10, 80), P(20, 80))), Now).Reason); // 한 지점에 둘
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(3, 0, P(10, 80), P(20, 80))), Now).Reason); // 없는 지점
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(0, 0, P(10, 80), P(20, 80), P(30, 80), P(40, 80))), Now).Reason); // 너무 많음
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(0, 0, P(10, 300))), Now).Reason); // 자리 밖
            var r = TerritoryFlags.SetBoard(Defs, "me", owners, R(Board(2, 0, P(10, 80), P(20, 80))), Now);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal(2, flag.Defense.Board.AmbushPoints.Count);
            Assert.Equal(2, flag.Defense.Board.Places.Single(p => p.GeneralId == "general_a").AmbushPoint);
            var rec = TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { "general_b" } }, Now + 10, (w, m) => { });
            Assert.True(rec.Ok);
            Assert.Equal(2, flag.Defense.Board.AmbushPoints.Count);
        }

        [Fact(DisplayName = "R-187 맵 바꾸기: 아는 맵 · mapChangeHours마다 한 번 (공짜), 바꾸면 함정 · 매복 지점 · 매복이 지워짐, 같은 맵이면 그냥 판 저장")]
        public void ChangeFlagMap()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a" }, Now).Flag;
            Assert.Equal(Flags.DefaultMap, flag.MapId);
            Assert.Equal(24 * 3600, Flags.MapChangeSeconds);
            DefenseBoard Full() => new DefenseBoard
            {
                Places = { new CrowdBoardPlace { GeneralId = "general_a", Row = 0, Col = 1, Stance = CrowdStances.Advance, AmbushPoint = 1, Ambush = true } },
                Traps = { new BoardTrap { Kind = CrowdTrapKinds.Pit, X = Fix.FromInt(30), Y = Fix.FromInt(70) } },
                AmbushPoints = { new BoardPoint { X = Fix.FromInt(10), Y = Fix.FromInt(80) } },
            };
            FlagBoardRequest R(string map, long _ = 0) => new FlagBoardRequest { FlagKey = flag.RegionId, Board = Full(), MapId = map };
            // 같은 맵 = 바꾸기 아님 (판 그대로 저장)
            var same = TerritoryFlags.SetBoard(Defs, "me", owners, R(Flags.DefaultMap), Now);
            Assert.True(same.Ok, same.Reason);
            Assert.Single(flag.Defense.Board.Traps);
            Assert.Equal(0, flag.MapChangedAtUnixSeconds);
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R("no_such_map"), Now).Reason);
            var r = TerritoryFlags.SetBoard(Defs, "me", owners, R("crowd_forest"), Now + 5);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal("crowd_forest", flag.MapId);
            Assert.Equal(Now + 5, flag.MapChangedAtUnixSeconds);
            Assert.Empty(flag.Defense.Board.Traps);
            Assert.Empty(flag.Defense.Board.AmbushPoints);
            var p = Assert.Single(flag.Defense.Board.Places);
            Assert.Equal((0, false, CrowdStances.Advance), (p.AmbushPoint, p.Ambush, p.Stance)); // 자세 · 자리는 남음
            Assert.Equal(PlantReasons.MapCooldown, TerritoryFlags.SetBoard(Defs, "me", owners, R("crowd_gorge"), Now + 3600).Reason);
            Assert.True(TerritoryFlags.SetBoard(Defs, "me", owners, R("crowd_gorge"), Now + 5 + Flags.MapChangeSeconds).Ok);
            Assert.Equal("crowd_gorge", flag.MapId);
            // 공격받는 중엔 못 바꿈
            flag.SiegeAttackerId = "x"; flag.SiegeStartedAtUnixSeconds = Now + 5 + Flags.MapChangeSeconds * 3;
            Assert.Equal(PlantReasons.UnderSiege, TerritoryFlags.SetBoard(Defs, "me", owners, R("crowd_plain"), flag.SiegeStartedAtUnixSeconds + 1).Reason);
        }

        [Fact(DisplayName = "R-191 파견 장수 진형 바꾸기: 그 깃발 장수 · 쓸 수 있는 진형만, 수비 사본의 그 장수 진형만 바뀜 (판 · 병력 그대로), 판 없이 진형만 보내도 됨")]
        public void ChangeFlagFormation()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralIds = new List<string> { "general_a", "general_b" } }, Now).Flag;
            var board = new DefenseBoard { Places = { new CrowdBoardPlace { GeneralId = "general_a", Row = 0, Col = 1, Stance = CrowdStances.Hold } } };
            Assert.True(TerritoryFlags.SetBoard(Defs, "me", owners, new FlagBoardRequest { FlagKey = flag.RegionId, Board = board }, Now).Ok);
            var known = FormationAccess.Known(Kit.D, state);
            Func<string, bool> knows = f => FormationAccess.Knows(Kit.D, state, f);
            string FormOf(string gid) => flag.Defense.Corps.Single(c => Game.Online.OnlineJson.Read<GeneralState>(c.GeneralJson).GeneralId == gid).Formation;
            string before = FormOf("general_b");
            string to = known.First(f => f != FormOf("general_a"));
            long troops = flag.Defense.Corps.Sum(c => c.Units.Count);
            FlagBoardRequest R(string gid, string f) => new FlagBoardRequest { FlagKey = flag.RegionId, Formations = new Dictionary<string, string> { [gid] = f } };
            Assert.Equal(PlantReasons.NotMine, TerritoryFlags.SetBoard(Defs, "other", owners, R("general_a", to), Now, knows).Reason);
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R("general_c", to), Now, knows).Reason); // 이 깃발 장수 아님
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, R("general_a", "no_such_formation"), Now, knows).Reason); // 못 쓰는 진형
            var r = TerritoryFlags.SetBoard(Defs, "me", owners, R("general_a", to), Now + 5, knows);
            Assert.True(r.Ok, r.Reason);
            Assert.Equal(to, FormOf("general_a"));
            Assert.Equal(before, FormOf("general_b")); // 다른 장수는 그대로
            Assert.Equal(3, flag.Defense.Version); // 꽂기 1 · 판 2 · 진형 3
            Assert.Equal(CrowdStances.Hold, Assert.Single(flag.Defense.Board.Places).Stance); // 판은 그대로
            Assert.Equal(troops, flag.Defense.Corps.Sum(c => c.Units.Count));
            // 판과 함께 보내도 됨
            string back = known.First(f => f != to);
            Assert.True(TerritoryFlags.SetBoard(Defs, "me", owners, new FlagBoardRequest { FlagKey = flag.RegionId, Board = board, Formations = new Dictionary<string, string> { ["general_a"] = back } }, Now + 6, knows).Ok);
            Assert.Equal(back, FormOf("general_a"));
            // 공격받는 중엔 못 바꿈
            flag.SiegeAttackerId = "x"; flag.SiegeStartedAtUnixSeconds = Now + 10;
            Assert.Equal(PlantReasons.UnderSiege, TerritoryFlags.SetBoard(Defs, "me", owners, R("general_a", to), Now + 11, knows).Reason);
        }

        [Fact(DisplayName = "R-192 수비 총대장: 판에서 고른 그 깃발 장수 (아니면 badBoard), 깃발전 총대장 = 그 장수, 없으면 첫 장수, 총대장을 회수하면 첫 장수로")]
        public void DefenseCommander()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralIds = new List<string> { "general_a", "general_b" } }, Now).Flag;
            DefenseBoard Board(string chief) => new DefenseBoard
            {
                Places = { new CrowdBoardPlace { GeneralId = "general_a", Row = 0, Col = 1 }, new CrowdBoardPlace { GeneralId = "general_b", Row = 1, Col = 1 } },
                Commander = chief,
            };
            Assert.Equal(PlantReasons.BadBoard, TerritoryFlags.SetBoard(Defs, "me", owners, new FlagBoardRequest { FlagKey = flag.RegionId, Board = Board("general_c") }, Now).Reason);
            Assert.True(TerritoryFlags.SetBoard(Defs, "me", owners, new FlagBoardRequest { FlagKey = flag.RegionId, Board = Board("general_b") }, Now).Ok);
            Assert.Equal("general_b", flag.Defense.Board.Commander);
            // 깃발전: 총대장 = general_b (첫 장수 general_a가 아님)
            var rival = Rival();
            rival.GeneralIds = new List<string> { "general_a", "general_b" };
            rival.Defense = TerritoryDefenses.SnapshotGenerals(Kit.D, Kit.Veteran(), rival.GeneralIds, out _);
            rival.Defense.Version = 1; rival.Defense.OwnerAccountId = "rival";
            string ChiefOf(TerritoryOwner o)
            {
                var (_, plan, _) = Plan(o);
                var c = plan.Setup.Corps.Single(x => x.Team != StoryFlow.PlayerTeam && x.Role == Game.Battle.Model.Simulation.CorpsRoles.Commander);
                return c.General.Id;
            }
            Assert.Equal("general_a", ChiefOf(rival)); // 고르지 않으면 첫 장수
            rival.Defense.Board = Board("general_b");
            Assert.Equal("general_b", ChiefOf(rival));
            rival.Defense.Board.Commander = "general_x"; // 사본에 없는 장수 = 첫 장수
            Assert.Equal("general_a", ChiefOf(rival));
            // 총대장 회수 → 판의 총대장 지움 (첫 장수로)
            var rec = TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { "general_b" } }, Now + 10, (w, m) => { });
            Assert.True(rec.Ok);
            Assert.Null(flag.Defense.Board.Commander);
        }

        [Fact(DisplayName = "R-193 수비 손실: 수비가 이기면 남은 병력으로 깃발만 줄고 (판 + 1, 가득 = 통솔 한도 그대로), 늘리는 값은 무시")]
        public void DefenseLoss()
        {
            var flag = Rival("me", general: "general_a");
            var owners = new Dictionary<string, TerritoryOwner> { [flag.RegionId] = flag };
            long cap = GeneralUnits.Cap(Kit.D, Kit.Veteran(), "general_a");
            var (now0, full0) = TerritoryFlags.TroopsOf(Kit.D, flag, "general_a");
            Assert.True(now0 > 0);
            Assert.Equal(Math.Max(now0, cap), full0); // 가득 = 통솔 한도 (2026-12-06 사용자)
            var left = new Dictionary<string, long>();
            long lost = 0;
            foreach (var du in flag.Defense.Corps[0].Units)
            {
                long t = OnlineJson.Read<UnitState>(du.UnitJson).Troops;
                left["D1_" + du.Slot] = t / 2;
                lost += t - t / 2;
            }
            long ver = flag.Defense.Version;
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, flag.RegionId, false, "rival", Kit.Veteran(), "general_b", Now + 10, (w, m) => { }, null, false, left);
            Assert.Equal(ver + 1, flag.Defense.Version);
            Assert.Equal((now0 - lost, full0), TerritoryFlags.TroopsOf(Kit.D, flag, "general_a"));
            Assert.False(TerritoryFlags.ApplyLosses(flag, left.ToDictionary(kv => kv.Key, kv => kv.Value * 10)));
        }

        [Fact(DisplayName = "R-195 파견 = 집을 떠남: 꽂으면 그 장수 병사가 집 병력에서 빠지고 장수 부대는 빔 · 추가 파견은 원래 군단 그대로 · 수비 손실은 깃발만 · 회수하면 남은 병사가 돌아옴")]
        public void DispatchLeavesHome()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var gu = GeneralUnits.Of(state, "general_a");
            string uid = gu.UnitId;
            long troops = gu.Troops, home0 = state.FindUnit(uid).Troops;
            Assert.True(troops > 0);
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a" }, Now).Flag;
            Assert.True(flag.Defense.Corps[0].FromHome);
            Assert.Equal(home0 - troops, state.FindUnit(uid).Troops);
            Assert.Equal(0, GeneralUnits.Of(state, "general_a").Troops);
            Assert.Null(TerritoryFlags.CorpsOf(state, "general_a")?.Picks.Find(p => p.Troops > 0));
            Assert.Equal((uid, troops), (TerritoryFlags.UnitOn(flag, "general_a").unitId, TerritoryFlags.UnitOn(flag, "general_a").now));
            // 추가 파견: general_a 군단은 그대로 (다시 찍지 않음), general_b 병사도 집을 떠남
            var a1 = flag.Defense.Corps[0];
            var gb = GeneralUnits.Of(state, "general_b");
            long homeB = state.FindUnit(gb.UnitId).Troops;
            Assert.True(TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { FlagKey = flag.RegionId, GeneralId = "general_b" }, Now + 5).Ok);
            Assert.Same(a1, flag.Defense.Corps[0]);
            Assert.True(flag.Defense.Corps[1].FromHome);
            Assert.Equal(homeB - gb.Troops, state.FindUnit(gb.UnitId).Troops);
            long homeAfter = state.FindUnit(uid).Troops;
            // 수비전 손실: 깃발만 (집은 그대로)
            var left = new Dictionary<string, long>();
            foreach (var du in a1.Units) left["D1_" + du.Slot] = OnlineJson.Read<UnitState>(du.UnitJson).Troops / 2;
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, flag.RegionId, false, "rival", Kit.Veteran(), "general_c", Now + 10, (w, m) => { }, null, false, left);
            long n1 = TerritoryFlags.UnitOn(flag, "general_a").now;
            Assert.True(n1 < troops);
            Assert.Equal(homeAfter, state.FindUnit(uid).Troops);
            // general_a 회수: 남은 n1명이 집으로, 장수 부대 = n1 (같은 묶음), 깃발에는 general_b 군단만 (그대로)
            var b1 = flag.Defense.Corps[1];
            var rec = TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { "general_a" } }, Now + 20, (w, m) => { });
            Assert.True(rec.Ok);
            Assert.Same(b1, Assert.Single(flag.Defense.Corps));
            Assert.Equal(homeAfter + n1, state.FindUnit(uid).Troops);
            Assert.Equal((uid, n1), (GeneralUnits.Of(state, "general_a").UnitId, GeneralUnits.Of(state, "general_a").Troops));
            // 예전 사본 군단(FromHome 아님)은 회수해도 집 병력이 그대로
            b1.FromHome = false;
            long homeB2 = state.FindUnit(gb.UnitId).Troops;
            Assert.Null(TerritoryFlags.Recall(Defs, Kit.D, state, "me", owners, new RecallRequest { FlagKey = flag.RegionId }, Now + 30, (w, m) => { }).Flag);
            Assert.Equal(homeB2, state.FindUnit(gb.UnitId).Troops);
        }

        [Fact(DisplayName = "R-109 보낼 수 있나 (기기가 고르는 판에서 미리 흐리게): 군단이 있어도 집에 남은 병력이 0이면 못 보냄 — 꽂기 거절 (notInFormation)과 같은 답")]
        public void CanSendMatchesPlant()
        {
            var state = Kit.Veteran();
            Assert.True(TerritoryDefenses.CanSend(Kit.D, state, new[] { "general_a" }));
            Assert.False(TerritoryDefenses.CanSend(Kit.D, state, new string[0]));
            Assert.False(TerritoryDefenses.CanSend(Kit.D, state, new[] { "no_such_general" }));
            // 그 군단의 병종 묶음이 비면 (모두 깃발에 나갔거나 잃음) 군단은 남아 있어도 못 보낸다
            foreach (var p in TerritoryFlags.CorpsOf(state, "general_a").Picks) state.FindUnit(p.UnitId).Troops = 0;
            Assert.False(TerritoryDefenses.CanSend(Kit.D, state, new[] { "general_a" }));
            var no = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, new Dictionary<string, TerritoryOwner>(), new PlantRequest { Location = Here, GeneralId = "general_a" }, Now);
            Assert.False(no.Ok);
            Assert.Equal(PlantReasons.NotInFormation, no.Reason);
        }

        [Fact(DisplayName = "R-194 전군 충원 나누기: 모두 채움 = 한도까지 · 같은 묶음 예비가 모자라면 모자란 만큼에 비례 (나머지는 앞 장수부터) · 전체 막대 = 같은 비율 (합 = 고른 수) · 한 줄의 여유 = 한도와 남은 예비 가운데 작은 쪽")]
        public void RefillAllSplit()
        {
            var rows = new List<TerritoryFlags.RefillRow>
            {
                new TerritoryFlags.RefillRow { GeneralId = "a", UnitId = "pike", TroopType = "pikeman", Now = 12300, Cap = 15454, Pool = 6212 },
                new TerritoryFlags.RefillRow { GeneralId = "b", UnitId = "pike", TroopType = "pikeman", Now = 4000, Cap = 9000, Pool = 6212 },
                new TerritoryFlags.RefillRow { GeneralId = "c", UnitId = "inf", TroopType = "infantry", Now = 10000, Cap = 13257, Pool = 6643 },
            };
            // 장창병: 모자란 3,154 + 5,000 = 8,154 > 예비 6,212 → 비례 (2,402 · 3,809) + 나머지 1명은 앞 장수, 보병: 예비가 넉넉 → 한도까지
            var full = TerritoryFlags.RefillFull(rows);
            Assert.Equal(new long[] { 2403, 3809, 3257 }, full);
            Assert.Equal(6212, full[0] + full[1]);
            // 전체 막대: 0 = 아무것도, 모두 = full, 가운데 = 같은 비율 · 합은 고른 수 그대로
            Assert.Equal(new long[] { 0, 0, 0 }, TerritoryFlags.RefillSplit(full, 0));
            Assert.Equal(full, TerritoryFlags.RefillSplit(full, 99999));
            var half = TerritoryFlags.RefillSplit(full, 4735);
            Assert.Equal(4735, half[0] + half[1] + half[2]);
            for (int i = 0; i < 3; i++) Assert.InRange(half[i], full[i] / 2 - 1, full[i] / 2 + 2);
            // 한 줄을 손으로: b가 3,809명을 쓰고 있으면 a는 예비 6,212 − 3,809 = 2,403까지, b를 비우면 한도(3,154)까지
            Assert.Equal(2403, TerritoryFlags.RefillRoom(rows, full, 0));
            Assert.Equal(3154, TerritoryFlags.RefillRoom(rows, new long[] { 0, 0, 0 }, 0));
            Assert.Equal(3257, TerritoryFlags.RefillRoom(rows, full, 2));
            // 깃발에서: 한도까지 찬 장수는 줄에 없고, 예전 사본 군단도 없다
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a" }, Now).Flag;
            var (uid, _, n) = TerritoryFlags.UnitOn(flag, "general_a");
            var live = TerritoryFlags.RefillRows(Kit.D, state, flag);
            long cap = GeneralUnits.Cap(Kit.D, state, "general_a");
            if (n < cap)
            {
                var row = Assert.Single(live);
                Assert.Equal((uid, n, cap, GeneralUnits.Left(state, "general_a", uid)), (row.UnitId, row.Now, row.Cap, row.Pool));
            }
            else Assert.Empty(live);
            flag.Defense.Corps[0].FromHome = false;
            Assert.Empty(TerritoryFlags.RefillRows(Kit.D, state, flag));
        }

        [Fact(DisplayName = "R-195 깃발에 나간 병사 세기: 내 깃발의 집을 떠난 군단만, 집 병종 묶음별로 (병력 화면의 \"깃발 N\")")]
        public void TroopsOnFlagsCount()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            Assert.Empty(TerritoryFlags.TroopsOnFlags(owners, "me"));
            Assert.Empty(TerritoryFlags.TroopsOnFlags(null, "me"));
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a" }, Now).Flag;
            var (uid, _, n) = TerritoryFlags.UnitOn(flag, "general_a");
            Assert.True(n > 0);
            var mine = TerritoryFlags.TroopsOnFlags(owners, "me");
            Assert.Equal(n, mine[uid]);
            Assert.Single(mine);
            Assert.Empty(TerritoryFlags.TroopsOnFlags(owners, "rival")); // 남의 깃발은 세지 않음
            flag.Defense.Corps[0].FromHome = false; // 예전 사본 군단: 집 병력이 줄지 않았으므로 세지 않음
            Assert.Empty(TerritoryFlags.TroopsOnFlags(owners, "me"));
        }

        [Fact(DisplayName = "R-194 · R-195 깃발 병력 옮기기 (flag.troops): + = 집 예비에서 (곡식 없음, 남는 예비까지), − = 집으로, 서버 = 내 깃발 · FromHome · 같은 묶음 · 1 ≤ 결과 ≤ 통솔 한도, 반영하면 판 + 1")]
        public void FlagTroopsMove()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a" }, Now).Flag;
            string key = flag.RegionId;
            var (uid, _, n) = TerritoryFlags.UnitOn(flag, "general_a");
            long cap = GeneralUnits.CapOf(Kit.D, state.FindGeneral("general_a"));
            long reserve = GeneralUnits.Left(state, "general_a", uid);
            long supply = state.Wallet[Game.Economy.ResourceIds.Supply];
            var runner = new PlayerActionRunner(Kit.D);
            PlayerAction Move(long d, string unit = null, string gid = "general_a") => PlayerActionRunner.FlagTroops(key, gid, unit ?? uid, d);
            // [충원] 계획 = min(한도 − 지금, 집 예비)
            long expect = Math.Min(cap - n, reserve);
            var plan = TerritoryFlags.RefillPlan(Kit.D, state, flag);
            if (expect > 0) Assert.Equal(("general_a", uid, expect), Assert.Single(plan)); else Assert.Empty(plan);
            // 기기: − = 집으로, + = 남는 예비까지 (곡식 없음)
            Assert.True(runner.Apply(state, Move(-10)));
            Assert.Equal(reserve + 10, GeneralUnits.Left(state, "general_a", uid));
            Assert.False(runner.Apply(state, Move(reserve + 11)));
            Assert.True(runner.Apply(state, Move(4)));
            Assert.Equal(reserve + 6, GeneralUnits.Left(state, "general_a", uid));
            Assert.Equal(supply, state.Wallet[Game.Economy.ResourceIds.Supply]);
            // 서버 검사
            Assert.False(new TerritoryFlags.TroopMoves().Check(Defs, Kit.D, owners, "rival", Move(-10), Now)); // 남의 깃발
            Assert.False(new TerritoryFlags.TroopMoves().Check(Defs, Kit.D, owners, "me", Move(-10, "nope"), Now)); // 다른 묶음
            Assert.False(new TerritoryFlags.TroopMoves().Check(Defs, Kit.D, owners, "me", Move(-n), Now)); // 0명
            Assert.False(new TerritoryFlags.TroopMoves().Check(Defs, Kit.D, owners, "me", Move(cap - n + 1), Now)); // 한도 넘음
            var moves = new TerritoryFlags.TroopMoves();
            Assert.True(moves.Check(Defs, Kit.D, owners, "me", Move(-10), Now));
            Assert.True(moves.Check(Defs, Kit.D, owners, "me", Move(4), Now));
            Assert.False(moves.Check(Defs, Kit.D, owners, "me", Move(-(n - 6)), Now)); // 앞 행동을 이어서 봄: 0명
            long ver = flag.Defense.Version;
            Assert.False(moves.Apply(Kit.D, owners, key, "other")); // 그 사이 주인이 바뀌었으면 반영하지 않는다 (검토 7-9)
            Assert.True(moves.Apply(Kit.D, owners, key, "me"));
            Assert.Equal(n - 6, TerritoryFlags.UnitOn(flag, "general_a").now);
            Assert.Equal(ver + 1, flag.Defense.Version);
            // 예전 사본 군단은 바꿀 수 없음
            flag.Defense.Corps[0].FromHome = false;
            Assert.False(new TerritoryFlags.TroopMoves().Check(Defs, Kit.D, owners, "me", Move(-1), Now));
        }

        [Fact(DisplayName = "R-167 · R-188 수비진형 → 깃발전: 위임 = AI(깃발 지킴) · 수비 = 제자리 · 요격 = 가까운 적 찾아감, 매복 지점 = 그 자리에서 숨어 시작")]
        public void BoardStancesAndAmbushPointToBattle()
        {
            var (_, _, rival) = Plan();
            foreach (var (stance, behavior) in new[] { (CrowdStances.Guard, CrowdUnitSpec.Behaviors.Delegate), (CrowdStances.Hold, CrowdUnitSpec.Behaviors.Hold), (CrowdStances.Advance, CrowdUnitSpec.Behaviors.Intercept) })
            {
                rival.Defense.Board = new DefenseBoard { Places = { new CrowdBoardPlace { GeneralId = "general_b", Row = 0, Col = 1, Stance = stance } } };
                var (_, plan, _) = Plan(rival);
                Assert.Equal(behavior, Assert.Single(CrowdSorties.Setup(Kit.D, Kit.Source, plan, "crowd_plain").EnemyUnits).Behavior);
            }
            // 매복 지점: 숲 맵 수비 쪽 숲 칸에서 숨어 시작
            var terrain = CrowdSorties.Terrain(Kit.D, Kit.Source, CrowdRules.Load(Kit.Source), "crowd_forest");
            var rules = CrowdRules.Load(Kit.Source);
            Vec? cover = null;
            for (int y = 95; y > 55 && cover == null; y--)
                for (int x = 4; x < 56 && cover == null; x++)
                {
                    var v = new Vec(Fix.FromInt(x), Fix.FromInt(y));
                    if (v.Y < terrain.Depth && rules.CoverTerrains.Contains(terrain.TerrainAt(v))
                        && rules.CoverTerrains.Contains(terrain.TerrainAt(v + new Vec(Fix.FromInt(3), Fix.Zero))) && rules.CoverTerrains.Contains(terrain.TerrainAt(v - new Vec(Fix.FromInt(3), Fix.Zero)))) cover = v;
                }
            Assert.True(cover.HasValue, "forest map has cover on the defender half");
            rival.Defense.Board = new DefenseBoard
            {
                Places = { new CrowdBoardPlace { GeneralId = "general_b", Row = 0, Col = 1, Stance = CrowdStances.Guard, AmbushPoint = 1, Ambush = true } },
                AmbushPoints = { new BoardPoint { X = cover.Value.X, Y = cover.Value.Y } },
            };
            var (_, plan2, _) = Plan(rival);
            var s2 = CrowdSorties.Setup(Kit.D, Kit.Source, plan2, "crowd_forest");
            var e = Assert.Single(s2.EnemyUnits);
            Assert.Equal(cover, e.StartAt);
            Assert.True(e.Ambush);
            var b = CrowdSorties.New(Kit.D, Kit.Source, s2);
            var army = b.Commander(CrowdBattle.Enemy);
            Assert.True((army.Center - cover.Value).Length < Fix.FromInt(2), $"starts at the point ({army.Center} vs {cover})");
            Assert.True(army.Hidden);
            Assert.True((b.FlagPos.Value - cover.Value).Length > Fix.FromInt(5), "flag stays at the commander cell, not the ambush point");
        }

        [Fact(DisplayName = "R-169 적 깃발 놓기: 내 깃발마다 그 원과 겹치는 bot 깃발 하나 (다시 눌러도 더 안 생김), 수비 = 그 깃발 장수 사본, 내 깃발이 없으면 둘레 세 곳")]
        public void DevSeedOnePerMyFlag()
        {
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            Game.Foundation.Geo.GeoPoint.TryParse(Here, out var at);
            // 내 깃발이 없으면 둘레 세 곳 (예전 방식)
            var none = TerritoryFlags.DevSeed(Defs, Kit.D, state, new Dictionary<string, TerritoryOwner>(), "me", at, Now);
            Assert.Equal(3, none.Count);
            var a = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a" }, Now).Flag;
            var b = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, Target = "37.5705,126.978", GeneralId = "general_b" }, Now).Flag;
            Assert.NotNull(a); Assert.NotNull(b);
            var made = TerritoryFlags.DevSeed(Defs, Kit.D, state, owners, "me", at, Now);
            Assert.NotEmpty(made);
            foreach (var mine in new[] { a, b })
            {
                FlagDefs.TryParseKey(mine.RegionId, out var mc);
                var near = made.Where(o => { FlagDefs.TryParseKey(o.RegionId, out var oc); return Flags.Within(mc, oc, mine.RadiusM + o.RadiusM); }).ToList();
                Assert.NotEmpty(near);
                Assert.StartsWith("bot-", near[0].OwnerAccountId);
                Assert.NotEmpty(near[0].Defense.Corps);
            }
            Assert.All(made, o => Assert.NotEmpty(o.GeneralIds));
            // 다시 눌러도 겹친 bot 깃발이 있으면 더 안 생김
            Assert.Empty(TerritoryFlags.DevSeed(Defs, Kit.D, state, owners, "me", at, Now));
        }
    }
}
