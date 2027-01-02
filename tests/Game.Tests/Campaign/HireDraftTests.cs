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
            return r.Listings.FindAll(l => !Wanderers.IsWanderer(l.Id)); // 떠돌이 용병 (R-212)은 WandererTests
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

        /// <summary>유저가 등록한 용병: 닉네임 장수(레벨 level) + 기병 1000.</summary>
        internal static HireListing PlayerListing(string owner, int level = 15)
        {
            var s = Kit.Veteran();
            var me = s.FindGeneral(AvatarGeneral.GeneralId);
            me.Level = level;
            s.Compositions.Insert(0, new CorpsComposition { GeneralId = AvatarGeneral.GeneralId, Formation = "square", Picks = { new TroopPick { UnitId = "cavalry", Troops = 1000 } } });
            var r = new HireRules(Kit.D).Register(s, new HireListingRequest { Kind = HireKinds.General, GeneralId = AvatarGeneral.GeneralId, Price = 100, PayWith = "gold" }, 0);
            Assert.True(r.Ok, r.Reason);
            r.Listing.Id = "h-" + owner; r.Listing.Version = 1; r.Listing.OwnerAccountId = owner;
            return r.Listing;
        }

        [Fact(DisplayName = "용병 자리 (R-211): 내 부대는 그대로 두고 세운 빈 칸에 용병 군단 하나를 더함 — 장수는 그 용병 (내 닉네임 장수가 아님), 등록자를 알아봄 (배신 R-99)")]
        public void TakesEmptySpot()
        {
            var state = Kit.Veteran();
            var set = PlayerListing("seller");
            var draft = new HireDraft(Kit.D);
            draft.Take(set);
            // 내 닉네임 장수도 같이 나가는 판
            var board = state.Compositions.Select(FormationEditor.Copy).ToList();
            board.Add(new CorpsComposition { GeneralId = AvatarGeneral.GeneralId, Formation = "square", BoardRow = 2, BoardCol = 2, Commander = true, Picks = { new TroopPick { UnitId = "cavalry", Troops = 500 } } });
            draft.MoveTo(1, 1);
            var (comps, hired) = draft.Build(state, "field", "me", out var error, board);
            Assert.Null(error);
            Assert.Equal(board.Count + 1, comps.Count);
            var merc = comps.Single(c => c.Picks[0].Hired);
            Assert.Equal(AvatarGeneral.HiredId, merc.GeneralId);
            Assert.Equal((HireRules.UnitIdOf(set.Id), 1000L), (merc.Picks[0].UnitId, merc.Picks[0].Troops));
            Assert.Equal((1, 1), (merc.BoardRow.Value, merc.BoardCol.Value));
            Assert.Equal(15, hired.Generals.Single(g => g.GeneralId == merc.GeneralId).Level);
            Assert.Equal("seller", hired.GeneralOwners[merc.GeneralId]);
            Assert.Equal(comps.Count, comps.Select(c => (c.BoardRow, c.BoardCol)).Distinct().Count()); // 모두 다른 칸
            Assert.Single(comps, c => c.Commander);
            Assert.False(merc.Commander);
            Assert.Equal(100, hired.Costs["gold"]);
        }

        [Fact(DisplayName = "용병 자리 (R-211): 고용만 하면 판에 서지 않고 나가지도 값을 내지도 않음, 세우면 그 칸, 내리면 다시 안 나감")]
        public void WaitsUntilPlaced()
        {
            var state = Kit.Veteran();
            var board = state.Compositions.Select(FormationEditor.Copy).ToList();
            for (int i = 0; i < 3; i++) { board[i].BoardRow = 0; board[i].BoardCol = i; }
            var draft = new HireDraft(Kit.D);
            draft.Take(PlayerListing("seller"));
            Assert.Null(draft.SeatOn(board, 9));
            var (comps, hired) = draft.Build(state, "field", "me", out var error, board);
            Assert.Null(error);
            Assert.Null(hired); // 값 없음
            Assert.Equal(board.Select(c => c.GeneralId), comps.Select(c => c.GeneralId));
            Assert.False(draft.IsEmpty); // 고용은 남음

            draft.MoveTo(2, 2);
            Assert.Equal((2, 2), draft.SeatOn(board, 9));
            (comps, hired) = draft.Build(state, "field", "me", out _, board);
            Assert.Equal(100, hired.Costs["gold"]);
            Assert.Equal((2, 2), (comps[3].BoardRow.Value, comps[3].BoardCol.Value));
            draft.MoveTo(3, 0); // 판 밖은 무시
            Assert.Equal((2, 2), draft.SeatOn(board, 9));

            draft.Lift();
            Assert.Null(draft.SeatOn(board, 9));
            Assert.Null(draft.Build(state, "field", "me", out _, board).hired);
            Assert.False(draft.IsEmpty);
        }

        [Fact(DisplayName = "용병 진형 (R-211): 처음은 그 병종에 어울리는 진형, 내가 쓸 수 있는 진형이면 바꿔서 나가고 인원은 그대로, 새 용병은 다시 처음부터")]
        public void PicksFormation()
        {
            var state = Kit.Veteran();
            state.LearnedFormations.Add("circle");
            var draft = new HireDraft(Kit.D);
            Assert.Null(draft.FormationOf(state));
            Assert.False(draft.SetFormation(state, "circle"));
            var set = PlayerListing("seller"); // 기병 1000
            draft.Take(set);
            draft.MoveTo(2, 2);
            string first = draft.FormationOf(state);
            Assert.True(GeneralUnits.Suits(Kit.D, "cavalry", first), first);
            CorpsComposition Merc() => draft.Build(state, "field", "me", out _).compositions.Single(c => c.Picks[0].Hired);
            Assert.Equal(first, Merc().Formation);

            Assert.True(draft.SetFormation(state, "circle"));
            Assert.Equal(("circle", 1000L), (Merc().Formation, Merc().Picks[0].Troops));
            Assert.False(draft.SetFormation(state, "nope"));
            Assert.False(draft.SetFormation(state, null));
            Assert.Equal("circle", draft.FormationOf(state)); // 안 되는 것을 골라도 그대로
            draft.Lift(); draft.MoveTo(1, 1);
            Assert.Equal("circle", Merc().Formation); // 내렸다 다시 세워도 남음
            draft.Take(PlayerListing("other"));
            Assert.Equal(first, draft.FormationOf(state));

            // 카드에 보일 장수 · 부대 사본: 닉네임 장수는 용병 장수로, 훈련 · 사기는 등록한 값
            Assert.Equal((AvatarGeneral.HiredId, 15), (HireRules.GeneralOf(set).GeneralId, HireRules.GeneralOf(set).Level));
            Assert.Equal((state.FindUnit("cavalry").Training, state.FindUnit("cavalry").Morale), (HireRules.UnitOf(set).Training, HireRules.UnitOf(set).Morale));
            Assert.Null(HireRules.GeneralOf(null));
            Assert.Null(HireRules.UnitOf(new HireListing { UnitSnapshotJson = "{" }));
        }

        [Fact(DisplayName = "용병 자리 (R-211): 내 부대를 밀어내지 않음 — 세운 칸에 내 부대가 들어오면 첫 빈 칸, 군단 수 한도까지 찼으면 서지 못함")]
        public void NeverReplacesMyUnit()
        {
            var state = Kit.Veteran();
            var board = state.Compositions.Select(FormationEditor.Copy).ToList();
            for (int i = 0; i < 3; i++) { board[i].BoardRow = 0; board[i].BoardCol = i; }
            board[0].Commander = true;
            var draft = new HireDraft(Kit.D);
            draft.Take(PlayerListing("seller"));
            draft.MoveTo(0, 0);
            Assert.Equal((1, 0), draft.SeatOn(board, 9));
            var (comps, hired) = draft.Build(state, "field", "me", out var error, board);
            Assert.Null(error);
            Assert.NotNull(hired);
            Assert.Equal(new[] { "general_a", "general_b", "general_c", AvatarGeneral.HiredId }, comps.Select(c => c.GeneralId));
            Assert.Equal("general_a", comps.Single(c => c.Commander).GeneralId);
            Assert.Null(draft.SeatOn(board, 3)); // 한도 3에 내 부대 셋

            var full = new List<CorpsComposition>();
            for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) full.Add(new CorpsComposition { GeneralId = "g" + r + c, BoardRow = r, BoardCol = c });
            Assert.Null(draft.SeatOn(full, 9));
            // 못 나가는 내 부대가 화면의 판에 있으면 그 칸은 비켜 선다 (보이는 자리 그대로)
            var seen = new List<CorpsComposition> { new CorpsComposition { GeneralId = "out", BoardRow = 0, BoardCol = 0 } };
            Assert.Equal((0, 1), draft.Build(state, "field", "me", out _, new List<CorpsComposition>(), seen).compositions.Select(c => (c.BoardRow.Value, c.BoardCol.Value)).Single());
        }

        [Fact(DisplayName = "용병 하나 (R-211): 다른 용병을 고르면 바뀜, 데려갈 수 없으면 까닭과 함께 내 편성은 그대로 (말없이 다른 편성이 나가지 않음)")]
        public void OneMercenary()
        {
            var state = Kit.Veteran();
            var draft = new HireDraft(Kit.D);
            var a = PlayerListing("a"); var b = PlayerListing("b");
            draft.Take(a);
            draft.MoveTo(2, 2);
            draft.Take(b);
            Assert.False(draft.Has(a.Id));
            Assert.True(draft.Has(b.Id));
            Assert.Null(draft.Pick.Row); // 새 용병은 다시 세워야 함
            var two = new[] { new HireUse { ListingId = a.Id, Version = 1 }, new HireUse { ListingId = b.Id, Version = 1 } };
            Assert.Null(new HireRules(Kit.D).Resolve(two, id => id == a.Id ? a : b, "me", state, out var e2));
            Assert.Equal("hire.oneHired", e2);

            var (comps, hired) = draft.Build(state, "field", "b", out var error); // 내 등록
            Assert.Equal("hire.mine", error);
            Assert.Null(hired);
            Assert.Equal(state.Compositions.Select(c => c.GeneralId), comps.Select(c => c.GeneralId));
            // 예전 부대만 등록
            draft.Take(new HireListing { Id = "old", Version = 1, Kind = HireKinds.Unit, OwnerAccountId = "x", PayWith = "gold", Troops = 10 });
            Assert.Equal(3, draft.Build(state, "field", "me", out var e3).compositions.Count);
            Assert.Equal("hire.unitOnly", e3);
            draft.Clear();
            Assert.True(draft.IsEmpty);
        }
    }

    /// <summary>떠돌이 용병 (R-212).</summary>
    public class WandererTests
    {
        private const long Now = 1_800_000_000;

        [Fact(DisplayName = "R-212 떠돌이 용병: 계정마다 하루 3~5명, 같은 날은 같은 용병 · 한국 자정에 바뀜, 레벨은 내 닉네임 장수 ± 폭, 인원은 통솔 한도 안, 값은 엽전 추천 가격")]
        public void Today()
        {
            var w = Kit.D.Wanderers;
            var state = Kit.Veteran();
            state.FindGeneral(AvatarGeneral.GeneralId).Level = 10;
            var rules = new HireRules(Kit.D);
            var counts = new HashSet<int>();
            for (int i = 0; i < 60; i++)
            {
                long at = Now + i * 86400L;
                var list = Wanderers.Today(Kit.D, state, "acct" + i % 3, at);
                counts.Add(list.Count);
                Assert.Equal(list.Select(l => l.Id), Wanderers.Today(Kit.D, state, "acct" + i % 3, at).Select(l => l.Id));
                Assert.Equal(list.Count, list.Select(l => l.NameKey).Distinct().Count());
                foreach (var l in list)
                {
                    Assert.True(l.IsSet);
                    Assert.InRange(l.Level, 10 - w.LevelSpread, 10 + w.LevelSpread);
                    Assert.Contains(l.TroopType, w.TroopTypes);
                    Assert.Equal("gold", l.PayWith);
                    Assert.Equal(Wanderers.Account, l.OwnerAccountId);
                    Assert.True(Kit.D.Strings.ContainsKey(l.NameKey), l.NameKey);
                    Assert.True(Kit.D.Generals.ContainsKey(l.Face), l.Face);
                    var g = OnlineJson.Read<GeneralState>(l.SnapshotJson);
                    var u = OnlineJson.Read<UnitState>(l.UnitSnapshotJson);
                    Assert.Equal(rules.RecommendedSetPrice(g, u, l.Troops, "gold"), l.Price);
                    Assert.InRange(l.Troops, 1, Game.Campaign.Troops.TroopCapCalculator.Cap(Kit.D.Balance, CorpsValidator.EffectiveStat(Kit.D, g, "leadership")));
                }
            }
            Assert.Equal(new[] { 3, 4, 5 }, counts.OrderBy(x => x));
            long midnight = GameDay.NextAt(Kit.D, Now);
            string First(long at) => Wanderers.Today(Kit.D, state, "me", at)[0].Id;
            Assert.Equal(First(Now), First(midnight - 1));
            Assert.NotEqual(First(Now), First(midnight));
        }

        [Fact(DisplayName = "R-212 서버는 id로 같은 용병을 다시 만듦: 어제 것까지, 지난 것 · 없는 차례 · 너무 높은 레벨 · 다른 표기의 id는 없음, 내 레벨이 올라도 같은 용병")]
        public void Find()
        {
            var state = Kit.Veteran();
            var me = state.FindGeneral(AvatarGeneral.GeneralId);
            me.Level = 10;
            var l = Wanderers.Today(Kit.D, state, "me", Now)[0];
            HireListing F(string id, long at = Now, string who = "me") => Wanderers.Find(Kit.D, state, who, id, at);
            Assert.Equal(OnlineJson.Write(l), OnlineJson.Write(F(l.Id)));
            Assert.NotNull(F(l.Id, Now + 86400));
            Assert.Null(F(l.Id, Now + 2 * 86400));
            me.Level = 14;
            Assert.Equal(OnlineJson.Write(l), OnlineJson.Write(F(l.Id)));
            long day = GameDay.Of(Kit.D, Now);
            Assert.Null(F("wander." + day + ".9.10"));
            Assert.Null(F("wander." + day + ".0." + (14 + Kit.D.Wanderers.LevelSpread + 1)));
            Assert.Null(F("wander." + day + ".00.10"));
            Assert.Null(F("wander." + day + ".0"));
            Assert.Null(F("wander.x.0.1"));
            Assert.Null(F("h-1"));
        }
    }
}
