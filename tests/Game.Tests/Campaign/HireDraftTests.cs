using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>출진 전 고용 고르기 (HireDraft)와 가짜 서버의 고용 시장 (online = fake).</summary>
    public class HireDraftTests
    {
        private static System.Collections.Generic.List<HireListing> Market(LocalOnlineService fake)
        {
            HireListResponse r = null;
            fake.GetListings(null, x => r = x);
            return r.Listings;
        }

        /// <summary>가짜 서버 세이브의 기본 편성을 "닉네임 장수가 기병 1000을 이끄는 군단" 하나로 (편성 저장 행동).</summary>
        internal static void LeadCavalryWithAvatar(LocalOnlineService fake)
        {
            CloudSave save = null;
            fake.LoadSave(x => save = x);
            var corps = new List<CorpsComposition> { new CorpsComposition { GeneralId = AvatarGeneral.GeneralId, Formation = "square", Role = "vanguard", Commander = true, Picks = { new TroopPick { UnitId = "cavalry", Troops = 1000 } } } };
            ActionVerdict v = null;
            fake.SubmitActions(new ActionSubmission { BaseRevision = save.Revision, Actions = { PlayerActionRunner.SaveFormation(null, corps) } }, x => v = x);
            Assert.True(v.Valid, v.Reason);
        }

        [Fact(DisplayName = "가짜 시장 (R-179): 예시 등록 = 장수 + 부대 세트 둘, 부대만 등록은 setOnly, 내 세트를 등록·갱신·해제할 수 있다")]
        public void FakeMarket()
        {
            var fake = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock());
            var market = Market(fake);
            Assert.Equal(2, market.Count);
            Assert.All(market, l => Assert.True(l.IsSet));
            Assert.All(market, l => Assert.Equal(LocalOnlineService.NpcAccount, l.OwnerAccountId));

            HireListingResponse reg = null;
            fake.RegisterHire(new HireListingRequest { Kind = HireKinds.Unit, UnitId = "cavalry", Price = 2, PayWith = "gold" }, x => reg = x);
            Assert.Equal(HireReasons.SetOnly, reg.Reason); // 부대만 등록은 없음 (R-179)
            LeadCavalryWithAvatar(fake);
            fake.RegisterHire(new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 2, PayWith = "gold" }, x => reg = x);
            Assert.True(reg.Ok, reg.Reason);
            Assert.Equal(("cavalry", 1000L), (reg.Listing.TroopType, reg.Listing.Troops));
            fake.RegisterHire(new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 1, PayWith = "gold" }, x => reg = x);
            Assert.Equal(2, reg.Listing.Version); // 같은 장수 → 갱신
            Assert.Equal(3, Market(fake).Count);
            bool? gone = null;
            fake.Unregister(reg.Listing.Id, x => gone = x);
            Assert.True(gone);
            fake.Unregister("npc-1", x => gone = x);
            Assert.False(gone); // 남의 것
        }

        [Fact(DisplayName = "고용 고르기 (R-179): 세트를 고른 군단에 넣으면 그 군단의 장수 · 병종이 통째로 용병 장수 + 그 부대 (등록 인원 그대로), 비용은 세트 한 번")]
        public void DraftBuild()
        {
            var fake = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock());
            var market = Market(fake);
            var set = market.First(l => l.GeneralId == "enemy_general_04");
            var state = Kit.Veteran();
            var draft = new HireDraft(Kit.D);
            draft.Picks.Add(new HirePick { Listing = set, CorpsIndex = 2 });
            var (comps, hired) = draft.Build(state, "field", "local", out var error);
            Assert.Null(error);
            Assert.Equal("enemy_general_04", comps[2].GeneralId);
            var pick = Assert.Single(comps[2].Picks);
            Assert.Equal((HireRules.UnitIdOf(set.Id), 3000L, true), (pick.UnitId, pick.Troops, pick.Hired));
            Assert.Single(hired.Generals);
            Assert.Equal(("cavalry", 3000L), (Assert.Single(hired.Units).TroopType, hired.Units[0].Troops));
            Assert.Equal(set.Price, hired.Costs[set.PayWith]);
            Assert.Single(hired.Uses);
            Assert.Equal("general_c", state.Compositions[2].GeneralId); // 세이브 편성은 그대로

            // 예전 부대만 등록은 고용 해석에서 거절
            var old = new HireListing { Id = "old", Version = 1, Kind = HireKinds.Unit, OwnerAccountId = "x", PayWith = "gold", Troops = 10 };
            var bad = new HireDraft(Kit.D);
            bad.Picks.Add(new HirePick { Listing = old, CorpsIndex = 0, Count = 10 });
            Assert.Null(bad.Build(state, "field", "local", out var e2).compositions);
            Assert.Equal("hire.unitOnly", e2);
        }

    }
}
