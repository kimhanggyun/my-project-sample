using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Economy;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>고용 (hiring.md, verification R-24~R-27, R-43): 등록 스냅샷·가격, 고용 출진, 서버 재현·등록자 보상 내역.</summary>
    public class HiringTests
    {
        private static HireRules Rules() => new HireRules(Kit.D);

        /// <summary>등록자: 새 게임 + 다른 장수 하나 (고용하는 쪽이 갖지 않은 장수).</summary>
        private static CampaignState Owner()
        {
            var s = Kit.Veteran();
            s.FindGeneral(AvatarGeneral.GeneralId).Level = 3; // 닉네임 장수 (R-98: 용병 장수는 이것뿐)
            // 닉네임 장수가 기병 묶음 전부를 직접 이끄는 군단 (R-110: 부대는 이 군단의 병종 칸만)
            s.Compositions.Add(new CorpsComposition { GeneralId = AvatarGeneral.GeneralId, Formation = "square", Role = "rear", Picks = { new TroopPick { UnitId = "cavalry", Troops = 6000 } } });
            return s;
        }

        private static HireListing Listed(CampaignState owner, HireListingRequest req, string id, string ownerAccount = "owner")
        {
            var r = Rules().Register(owner, req, 0);
            Assert.True(r.Ok, r.Reason);
            r.Listing.Id = id;
            r.Listing.Version = 1;
            r.Listing.OwnerAccountId = ownerAccount;
            return r.Listing;
        }

        [Fact(DisplayName = "R-27 · R-179 등록: 세트 추천 가격(장수 기본 + 레벨당 + 부대 1명당 × 인원) × 상한 배수까지, 내 것·출전 가능한 것만, 닉네임 장수만(R-98), 수 상한, 부대만 등록은 setOnly")]
        public void Register()
        {
            var owner = Owner();
            var rules = Rules();
            var g = owner.FindGeneral(AvatarGeneral.GeneralId);
            Assert.Equal(200 + 50 * 2, rules.RecommendedPrice(g, ResourceIds.Gold));
            Assert.Equal((200 + 50 * 2) * 5, rules.RecommendedPrice(g, ResourceIds.Supply));
            Assert.Equal(1, rules.RecommendedPrice(owner.FindUnit("infantry"), ResourceIds.Gold)); // 1단계, 훈련도 0

            var ok = rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = g.GeneralId, Price = 600, PayWith = ResourceIds.Gold }, 0);
            Assert.True(ok.Ok);
            Assert.Equal((AvatarGeneral.GeneralId, 3, g.GeneralId), (ok.Listing.GeneralId, ok.Listing.Level, ok.Listing.SourceId));
            // R-179: 세트 = 닉네임 장수 + 그 부대 (기병 6000 전부)
            Assert.True(ok.Listing.IsSet);
            Assert.Equal(("cavalry", 6000L), (ok.Listing.TroopType, ok.Listing.Troops));
            long setPrice = rules.RecommendedSetPrice(g, owner.FindUnit("cavalry"), 6000, ResourceIds.Gold);
            Assert.Equal(rules.RecommendedPrice(g, ResourceIds.Gold) + rules.RecommendedPrice(owner.FindUnit("cavalry"), ResourceIds.Gold) * 6000, setPrice);
            Assert.Equal(setPrice, ok.RecommendedPrice);
            Assert.Equal(HireReasons.NotAvatar, rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = "general_a", Price = 100, PayWith = ResourceIds.Gold }, 0).Reason); // 정의 장수는 등록 못 함 (R-98)
            Assert.True(rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = g.GeneralId, Price = setPrice * 2, PayWith = ResourceIds.Gold }, 0).Ok);
            Assert.Equal(HireReasons.BadPrice, rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = g.GeneralId, Price = setPrice * 2 + 1, PayWith = ResourceIds.Gold }, 0).Reason);
            Assert.Equal(HireReasons.TooMany, rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = g.GeneralId, Price = 100, PayWith = ResourceIds.Gold }, 3).Reason);
            Assert.Equal(HireReasons.NotOwned, rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = "enemy_general_01", Price = 1, PayWith = ResourceIds.Gold }, 0).Reason);
            Assert.Equal(HireReasons.BadRequest, rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = g.GeneralId, Price = 1, PayWith = "gem" }, 0).Reason);
            g.Status = GeneralStatus.SeriousInjury;
            Assert.Equal(HireReasons.NotAvailable, rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = g.GeneralId, Price = 1, PayWith = ResourceIds.Gold }, 0).Reason);

            // 부대만 등록은 없음 (R-179)
            Assert.Equal(HireReasons.SetOnly, rules.Register(owner, new HireListingRequest { Kind = HireKinds.Unit, UnitId = "cavalry", Price = 2, PayWith = ResourceIds.Supply }, 0).Reason);
        }

        [Fact(DisplayName = "R-110 · R-179 세트 등록: 부대 = 닉네임 장수 부대, 인원은 그 부대 인원까지 (묶음 병력보다 많지 않게), 부대가 없으면 noAvatarUnit. 닉네임 장수가 영토 깃발에 나가 있으면 거절")]
        public void RegisterLimits()
        {
            var owner = Owner();
            var rules = Rules();
            var avatar = owner.Compositions.Single(c => c.GeneralId == AvatarGeneral.GeneralId);
            avatar.Picks[0].Troops = 2500; // 묶음 6000 중 2500만 이끈다
            var part = rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 1, PayWith = ResourceIds.Gold }, 0);
            Assert.True(part.Ok, part.Reason);
            Assert.Equal(2500L, part.Listing.Troops);
            Assert.Equal(2500L, OnlineJson.Read<Game.Campaign.Roster.UnitState>(part.Listing.UnitSnapshotJson).Troops);
            Assert.Equal(AvatarGeneral.GeneralId, OnlineJson.Read<GeneralState>(part.Listing.SnapshotJson).GeneralId);
            avatar.Picks.Clear(); // 부대가 없으면 세트 등록 불가
            Assert.Equal(HireReasons.NoAvatarUnit, rules.Register(owner, new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 1, PayWith = ResourceIds.Gold }, 0).Reason);

            var flags = new HashSet<string> { AvatarGeneral.GeneralId };
            var owner2 = Owner();
            Assert.Equal(HireReasons.OnFlag, rules.Register(owner2, new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 1, PayWith = ResourceIds.Gold }, 0, flags).Reason);
            Assert.True(rules.Register(owner2, new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 1, PayWith = ResourceIds.Gold }, 0, new HashSet<string> { "general_a" }).Ok); // 다른 장수의 깃발은 상관없음
        }

        /// <summary>고용한 쪽 편성: general_a 군단의 정찰 칸(u05 500명)을 고용 부대 500명으로, general_c 대신 고용 장수(u11만).</summary>
        private static List<CorpsComposition> HiredComps(CampaignState hirer, string unitListing, string general)
        {
            var comps = hirer.Compositions.Select(FormationEditor.Copy).ToList();
            comps[0].Picks.Clear(); // R-159: 고용 부대는 그 군단의 병종을 대신한다
            comps[0].Picks.Add(new TroopPick { UnitId = HireRules.UnitIdOf(unitListing), Troops = 500, Hired = true });
            comps[2] = new CorpsComposition { GeneralId = general, Formation = "square", Role = "rear", Picks = { new TroopPick { UnitId = "infantry", Troops = 3500 } } };
            return comps;
        }

[Fact(DisplayName = "R-120 내 용병이 고용된 전투: 내 등록들의 최근 전투를 늦은 것부터, 남의 등록은 빼고, 녹화 id는 그대로")]
        public void HiredBattles()
        {
            var mine1 = new HireListing { Id = "l1", OwnerAccountId = "me", Recent = { new HireRecent { AtUnixSeconds = 10, ReplayId = "r1" }, new HireRecent { AtUnixSeconds = 30 } } };
            var mine2 = new HireListing { Id = "l2", OwnerAccountId = "me", Recent = { new HireRecent { AtUnixSeconds = 20, ReplayId = "r2" } } };
            var other = new HireListing { Id = "l3", OwnerAccountId = "you", Recent = { new HireRecent { AtUnixSeconds = 40 } } };
            var list = HireBook.HiredBattles(new[] { mine1, mine2, other }, "me");
            Assert.Equal(new long[] { 30, 20, 10 }, list.ConvertAll(x => x.battle.AtUnixSeconds));
            Assert.Equal(new[] { "l1", "l2", "l1" }, list.ConvertAll(x => x.listing.Id));
            Assert.Equal("r2", list[1].battle.ReplayId);
            Assert.Empty(HireBook.HiredBattles(null, "me"));
        }

                [Fact(DisplayName = "우편 받기 행동: 받는 자원·양만큼 지갑에 (서버는 우편이 있는지 먼저 확인)")]
        public void MailClaim()
        {
            var state = Kit.Veteran();
            long gold = new Wallet(state.Wallet).Get(ResourceIds.Gold);
            var a = PlayerActionRunner.ClaimMail(new Mail { Id = "m1", Resource = ResourceIds.Gold, Amount = 70 });
            Assert.True(new PlayerActionRunner(Kit.D).Apply(state, a));
            Assert.Equal(gold + 70, new Wallet(state.Wallet).Get(ResourceIds.Gold));
            Assert.False(new PlayerActionRunner(Kit.D).Apply(state, PlayerActionRunner.ClaimMail(new Mail { Id = "m2", Resource = "wood", Amount = 5 }))); // 모르는 자원 (금괴는 출석 우편으로 받는다, R-112)

            var save = new CloudSave { Revision = 1, Json = SaveJson.Write(Kit.Veteran()) };
            var v = ActionVerifier.Apply(new PlayerActionRunner(Kit.D), save, new ActionSubmission { BaseRevision = 1, Actions = { a } }, 0, out _, out _, x => false);
            Assert.Equal(VerdictReasons.BadAction, v.Reason);
        }
    }
}
