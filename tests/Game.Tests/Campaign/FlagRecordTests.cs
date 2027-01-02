using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Events;
using Game.Campaign;
using Game.Flow;
using Game.Online;
using Game.Territory;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>장수 전적 (R-217): 전투 중 일 · 공격 전적 · 수비 전적 · 깃발 (빼앗음 · 잃음 · 지킨 시간).</summary>
    public class FlagRecordTests
    {
        private const string Here = "37.5665,126.978";
        private const long Now = 1_800_000_000, Hour = 3600;
        private static TerritoryDefs Defs => TerritoryDefs.Load(Kit.Source);

        private static TerritoryOwner Plant(CampaignState state, Dictionary<string, TerritoryOwner> owners, string general, long now)
        {
            var r = TerritoryFlags.Plant(Defs, Kit.D, state, "me", null, owners, new PlantRequest { Location = Here, GeneralId = general }, now);
            Assert.True(r.Ok, r.Reason);
            return r.Flag;
        }

        private static FlagRecordBook Book(List<FlagDeed> deeds, string who, FlagRecordBook book = null)
        {
            book = book ?? new FlagRecordBook();
            FlagRecords.Apply(book, deeds, who);
            return book;
        }

        private static (long, long, long, long, long, long) Of(FlagRecord r) => (r.DefenseWins, r.DefenseLosses, r.Taken, r.Lost, r.HeldSeconds, r.LongestSeconds);

        [Fact(DisplayName = "R-217 지켜 냄 = 수비 1승 (시간은 아직), 잃음 = 수비 1패 · 잃음 1 · 지킨 시간, 빼앗은 장수 = 빼앗음 1")]
        public void DefendThenLose()
        {
            var me = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = Plant(me, owners, "general_a", Now);
            var deeds = new List<FlagDeed>();
            void Siege(bool attackerWon, long at, bool remove = false) =>
                TerritoryFlags.AfterSiege(Defs, Kit.D, owners, flag.RegionId, attackerWon, "rival", Kit.Veteran(), "general_b", at, (w, m) => { }, null, remove, null, null, deeds);
            Siege(false, Now + Hour);
            Assert.Equal((1, 0, 0, 0, 0, 0), Of(Book(deeds, "me").Generals["general_a"]));
            Siege(true, Now + 5 * Hour);
            Assert.Equal(new[] { "me", "rival" }, FlagRecords.Accounts(deeds).OrderBy(x => x));
            Assert.Equal((1, 1, 0, 1, 5 * Hour, 5 * Hour), Of(Book(deeds, "me").Generals["general_a"]));
            var rival = Book(deeds, "rival");
            Assert.Equal((0, 0, 1, 0, 0, 0), Of(rival.Generals["general_b"]));
            // 빼앗은 깃발은 그때부터 지킨다
            Assert.Equal(Now + 5 * Hour, FlagRecords.View(rival, owners, "rival", Now + 6 * Hour).OnFlagSince["general_b"]);
        }

        [Fact(DisplayName = "R-217 깃발을 뽑는 공격: 진 쪽은 잃음, 이긴 쪽은 빼앗음이 아님")]
        public void RemoveIsNotTaken()
        {
            var me = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = Plant(me, owners, "general_a", Now);
            var deeds = new List<FlagDeed>();
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, flag.RegionId, true, "rival", Kit.Veteran(), "general_b", Now + Hour, (w, m) => { }, null, true, null, null, deeds);
            Assert.Equal(1, Book(deeds, "me").Generals["general_a"].Lost);
            Assert.Empty(Book(deeds, "rival").Generals);
        }

        [Fact(DisplayName = "R-217 지킨 시간은 장수마다 파견된 때부터, 직접 회수하면 잃음 없이 시간만, 최장은 가장 긴 파견")]
        public void HeldTimePerGeneral()
        {
            var me = Kit.Veteran();
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = Plant(me, owners, "general_a", Now);
            var add = TerritoryFlags.Plant(Defs, Kit.D, me, "me", null, owners, new PlantRequest { FlagKey = flag.RegionId, GeneralId = "general_b" }, Now + 2 * Hour);
            Assert.True(add.Ok, add.Reason);
            var on = FlagRecords.View(null, owners, "me", Now).OnFlagSince;
            Assert.Equal((Now, Now + 2 * Hour), (on["general_a"], on["general_b"]));
            Assert.Empty(FlagRecords.View(null, owners, "rival", Now).OnFlagSince);

            var deeds = new List<FlagDeed>();
            RecallResponse Recall(string id, long at) => TerritoryFlags.Recall(Defs, Kit.D, me, "me", owners, new RecallRequest { FlagKey = flag.RegionId, GeneralIds = new List<string> { id } }, at, (w, m) => { }, deeds);
            Assert.True(Recall("general_b", Now + 3 * Hour).Ok);
            Assert.True(Recall("general_a", Now + 6 * Hour).Ok);
            var book = Book(deeds, "me");
            Assert.Equal((0, 0, 0, 0, 6 * Hour, 6 * Hour), Of(book.Generals["general_a"]));
            Assert.Equal((0, 0, 0, 0, Hour, Hour), Of(book.Generals["general_b"]));
            Assert.Empty(owners);

            // 두 번째 파견이 더 짧으면 합은 늘고 최장은 그대로
            deeds.Clear();
            flag = Plant(me, owners, "general_a", Now + 10 * Hour);
            Assert.True(Recall("general_a", Now + 11 * Hour).Ok);
            Assert.Equal((0, 0, 0, 0, 7 * Hour, 6 * Hour), Of(Book(deeds, "me", book).Generals["general_a"]));
        }

        [Fact(DisplayName = "R-217 파견 시각이 없는 예전 깃발은 차지한 시각부터, 개발용 가짜 주인은 기록하지 않음")]
        public void OldFlagsAndBots()
        {
            var o = new TerritoryOwner { RegionId = "flag:1:1", OwnerAccountId = "bot-1", GeneralId = "general_a", SinceUnixSeconds = Now };
            Assert.Equal(Now, FlagRecords.SinceOf(o, "general_a"));
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = Plant(Kit.Veteran(), owners, "general_a", Now);
            flag.OwnerAccountId = "bot-1";
            var deeds = new List<FlagDeed>();
            TerritoryFlags.AfterSiege(Defs, Kit.D, owners, flag.RegionId, false, "me", Kit.Veteran(), "general_b", Now + Hour, (w, m) => { }, null, false, null, null, deeds);
            Assert.Single(deeds);
            Assert.Empty(FlagRecords.Accounts(deeds));
        }

        [Fact(DisplayName = "R-217 공격 전적: 나간 내 장수마다 1전, 같은 장수는 한 번, 내 장수가 아니면(용병) 없음")]
        public void Attack()
        {
            var me = Kit.Veteran();
            Game.Campaign.Roster.CorpsComposition C(string id) => new Game.Campaign.Roster.CorpsComposition { GeneralId = id };
            FlagRecords.RecordAttack(me, new[] { C("general_a"), C("general_a"), C("nobody") }, true);
            FlagRecords.RecordAttack(me, new[] { C("general_a"), C("general_b") }, false);
            Assert.Equal((1L, 1L), FlagRecords.AttackOf(me.FindGeneral("general_a")));
            Assert.Equal((0L, 1L), FlagRecords.AttackOf(me.FindGeneral("general_b")));
        }

        [Fact(DisplayName = "R-217 깃발전 결과에 일이 담겨 장수 기록으로: 쓴 스킬 수 = battle.skillUsed, 공격 1전")]
        public void BattleReachesTheGeneral()
        {
            var flow = new StoryFlow(Kit.D, Kit.Source, Kit.Clock());
            var owners = new Dictionary<string, TerritoryOwner>();
            var flag = Plant(Kit.Veteran(), owners, "general_b", Now);
            var me = Kit.Veteran();
            var plan = flow.Prepare(me, new SortieRequest { StepId = TerritoryBattles.StepIdOf(flag.RegionId), Seed = 5, Location = Here, Defense = flag.Defense, Delegate = true });
            Assert.True(plan.Ok, string.Join("\n", plan.Errors));
            var b = CrowdSorties.New(Kit.D, Kit.Source, CrowdSorties.Setup(Kit.D, Kit.Source, plan, "crowd_plain"));
            while (!b.IsOver) b.Step();
            var result = CrowdSorties.Result(b, plan);
            Assert.Equal(b.Notes.Count, result.Events.Count);
            Assert.Contains(result.Events, e => e.Kind == EventKinds.SkillUsed && plan.PlayerCorps.ContainsKey(e.CorpsId));
            var report = flow.ApplyResult(me, plan, result);
            foreach (var kv in plan.PlayerCorps)
            {
                var g = me.FindGeneral(kv.Value.GeneralId);
                g.Records.TryGetValue("battle.skillUsed", out var used);
                Assert.Equal(result.Events.Count(e => e.CorpsId == kv.Key && e.Kind == EventKinds.SkillUsed), used);
                Assert.Equal(report.Won ? (1L, 0L) : (0L, 1L), FlagRecords.AttackOf(g));
            }
        }
    }
}
