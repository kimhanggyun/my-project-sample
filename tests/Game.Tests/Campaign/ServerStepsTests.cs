using System.Collections.Generic;
using System.Linq;
using Game.Campaign.Save;
using Game.Flow;
using Game.Online;
using Game.Territory;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>
    /// 참고 서버 · 기기 안 가짜 서버가 같이 쓰는 서버 단계 (ServerSteps · ActionGate, 2026-12-06 검토 7-20g · 7-9).
    /// 두 서버에 따로 적혀 있던 것을 한 곳으로 모은 것이라, 여기서 한 번 확인하면 두 서버에 같이 적용된다.
    /// </summary>
    public class ServerStepsTests
    {
        private const string Here = "37.5665,126.978";
        private const long Now = 1_800_000_000;

        private static PlayerAction Claim(string id, long amount) => new PlayerAction { Kind = ActionKinds.MailClaim, MailId = id, PayWith = "gold", Count = amount };

        [Fact(DisplayName = "행동 묶음의 서버 검사: 개발 행동은 허락된 계정만 (R-86), 우편은 같은 자원 · 양으로 한 번만, 깃발 병력은 장부 검사로")]
        public void Gate()
        {
            var mail = new Mail { Id = "m1", Resource = "gold", Amount = 30 };
            ActionGate Make(bool dev, bool troops = true) => new ActionGate(new ReceiptCheck(false), () => dev, a => troops, id => id == "m1" ? mail : null);

            Assert.False(Make(false).Check(PlayerActionRunner.DevGrant("gold", 10)));
            Assert.True(Make(true).Check(PlayerActionRunner.DevGrant("gold", 10)));

            var gate = Make(false);
            Assert.True(gate.Check(Claim("m1", 30)));
            Assert.False(gate.Check(Claim("m1", 30))); // 한 묶음에서 두 번
            Assert.Equal("m1", Assert.Single(gate.Claimed));
            Assert.False(Make(false).Check(Claim("m1", 31))); // 양이 다름
            Assert.False(Make(false).Check(Claim("nope", 30))); // 내 우편함에 없음

            Assert.True(Make(false).Check(PlayerActionRunner.FlagTroops("k", "general_a", "u", 1)));
            Assert.False(Make(false, troops: false).Check(PlayerActionRunner.FlagTroops("k", "general_a", "u", 1))); // 장부 검사가 거절
            Assert.False(Make(false).Check(PlayerActionRunner.FlagTroops(null, "general_a", "u", 1))); // 깃발 키 없음

            Assert.True(Make(false).Check(PlayerActionRunner.CreateUnit("catapult"))); // 보통 행동은 그대로 통과
        }

        [Fact(DisplayName = "기기 안 가짜 서버: 개발 행동을 기본으로 받고 (개발 · 시험용), AllowDev를 끄면 참고 서버의 보통 계정처럼 거절")]
        public void LocalServerDevActions()
        {
            var online = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock());
            CloudSave save = null;
            online.LoadSave(s => save = s);
            ActionVerdict Send(long revision)
            {
                ActionVerdict v = null;
                online.SubmitActions(new ActionSubmission { BaseRevision = revision, Actions = new List<PlayerAction> { PlayerActionRunner.DevGrant("gold", 10) } }, x => v = x);
                return v;
            }
            var ok = Send(save.Revision);
            Assert.True(ok.Valid);
            online.AllowDev = false;
            var denied = Send(ok.Save.Revision);
            Assert.False(denied.Valid);
            Assert.Equal(ok.Save.Revision, denied.Save.Revision);
        }

        [Fact(DisplayName = "고용 뒤처리: 횟수 기록, 결과가 있을 때만 녹화 (R-120), 등록마다 이력, 등록자 보상 우편 (R-25, 배신한 용병의 등록자는 없음 R-99)")]
        public void HireSettle()
        {
            var hire = new HireRules(Kit.D);
            long reward = hire.OwnerReward(1000);
            Assert.True(reward > 0);
            HiredForces Hired()
            {
                var h = new HiredForces { Replay = new ReplayRecord() };
                h.Uses.Add(new HireUse { ListingId = "L1" });
                h.Uses.Add(new HireUse { ListingId = "L2" });
                h.Charges.Add(new HireCharge { ListingId = "L1", OwnerAccountId = "owner1", Resource = "gold", Cost = 1000 });
                h.Charges.Add(new HireCharge { ListingId = "L2", OwnerAccountId = "owner2", Resource = "gold", Cost = 1000 });
                h.BetrayedOwners.Add("owner2");
                return h;
            }
            var log = new List<HireLogEntry>();
            var mails = new List<(string who, Mail mail)>();
            var records = new List<(string listing, string replay)>();
            var replays = new List<HashSet<string>>();
            void Run(HiredForces h) => ServerSteps.SettleHire(Kit.D, hire, h, "me", Now, Now + 5,
                log.AddRange, id => new HireListing { Id = id, OwnerAccountId = id == "L1" ? "owner1" : "owner2" },
                (json, viewers) => { replays.Add(viewers); return "r1"; },
                (o, replayId) => records.Add((o.ListingId, replayId)), (who, m) => mails.Add((who, m)));

            var hired = Hired();
            hired.Outcomes.Add(new HireOutcome { ListingId = "L1" });
            Run(hired);
            Assert.Equal(new[] { "L1", "L2" }, log.Select(e => e.ListingId));
            Assert.All(log, e => Assert.Equal(Now, e.AtUnixSeconds));
            Assert.Equal(new[] { "me", "owner1" }, Assert.Single(replays).OrderBy(x => x)); // 고용한 사람 + 결과가 있는 등록의 등록자
            Assert.Equal(("L1", "r1"), Assert.Single(records));
            var (who0, mail0) = Assert.Single(mails); // 배신한 owner2는 보상 없음
            Assert.Equal("owner1", who0);
            Assert.Equal(MailKinds.HireReward, mail0.Kind);
            Assert.Equal(("gold", reward, "L1", Now + 5), (mail0.Resource, mail0.Amount, mail0.ListingId, mail0.CreatedAtUnixSeconds));

            // 고용 결과가 없으면 녹화를 남기지 않는다 (횟수 · 보상은 그대로)
            log.Clear(); mails.Clear(); records.Clear(); replays.Clear();
            Run(Hired());
            Assert.Empty(replays);
            Assert.Empty(records);
            Assert.Equal(2, log.Count);
            Assert.Single(mails);

            // 고용이 없는 전투는 아무것도 하지 않는다
            log.Clear(); mails.Clear();
            Run(null);
            Assert.Empty(log);
            Assert.Empty(mails);
        }

        [Fact(DisplayName = "검토 7-9 깃발 병력 옮기기: 검사와 반영 사이에 깃발이 넘어가거나 사라지면 반영하지 않고, 보낸 병사는 집 묶음으로 돌려준다 (데려온 병사는 그대로)")]
        public void TroopsComeBackWhenFlagIsLost()
        {
            var defs = TerritoryDefs.Load(Kit.Source);
            var state = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = TerritoryFlags.Plant(defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = "general_a" }, Now).Flag;
            string key = flag.RegionId;
            var (uid, _, n) = TerritoryFlags.UnitOn(flag, "general_a");
            var runner = new PlayerActionRunner(Kit.D);
            PlayerAction Move(long d) => PlayerActionRunner.FlagTroops(key, "general_a", uid, d);

            // 먼저 10명을 집으로 데려와 보낼 자리를 만든다 (평소처럼 반영)
            var first = new TerritoryFlags.TroopMoves();
            Assert.True(runner.Apply(state, Move(-10)));
            Assert.True(first.Check(defs, Kit.D, owners, "me", Move(-10), Now));
            Assert.True(ServerSteps.ApplyTroopMove(Kit.D, first, owners, key, "me"));
            Assert.Equal(n - 10, TerritoryFlags.UnitOn(flag, "general_a").now);
            Assert.Null(ServerSteps.GiveBackTroops(first, new List<string>(), SaveJson.Write(state))); // 반영했으면 돌려줄 것 없음

            // 4명을 보내는 묶음: 검사는 통과, 세이브에서는 이미 빠짐
            long home = state.FindUnit(uid).Troops;
            var moves = new TerritoryFlags.TroopMoves();
            Assert.True(moves.Check(defs, Kit.D, owners, "me", Move(4), Now));
            Assert.True(runner.Apply(state, Move(4)));
            Assert.Equal(home - 4, state.FindUnit(uid).Troops);

            // 그 사이 깃발이 넘어감: 반영하지 않는다 (남의 수비가 채워지지 않음)
            flag.OwnerAccountId = "rival";
            Assert.False(ServerSteps.ApplyTroopMove(Kit.D, moves, owners, key, "me"));
            Assert.Equal(n - 10, TerritoryFlags.UnitOn(flag, "general_a").now);
            string back = ServerSteps.GiveBackTroops(moves, new List<string> { key }, SaveJson.Write(state));
            Assert.NotNull(back);
            Assert.Equal(home, SaveJson.Read(back).FindUnit(uid).Troops); // 보낸 4명이 집으로

            // 깃발이 사라진 경우도 같다
            owners.Remove(key);
            Assert.False(ServerSteps.ApplyTroopMove(Kit.D, moves, owners, key, "me"));

            // 데려오기만 한 묶음은 되돌리지 않는다 (이미 집 부대에 배치돼 있을 수 있음)
            flag.OwnerAccountId = "me";
            owners[key] = flag;
            var taken = new TerritoryFlags.TroopMoves();
            Assert.True(taken.Check(defs, Kit.D, owners, "me", Move(-3), Now));
            owners.Remove(key);
            Assert.Null(ServerSteps.GiveBackTroops(taken, new List<string> { key }, SaveJson.Write(state)));
        }
    }
}
