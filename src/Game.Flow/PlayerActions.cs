using System;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Online;

namespace Game.Flow
{
    /// <summary>행동 하나를 세이브에 적용하는 처리기. 새 행동은 이것을 구현해 <see cref="PlayerActionRunner.Register"/>로 더한다.</summary>
    public interface IPlayerActionHandler
    {
        string Kind { get; }
        /// <summary>규칙대로 적용하면 true. 적용할 수 없으면 false (세이브는 그대로).</summary>
        bool Apply(CampaignState state, PlayerAction action);
    }

    /// <summary>
    /// 기기 행동 (verification R-41): 기기와 서버가 같은 처리기로 같은 행동을 적용한다.
    /// 기기는 화면에서 행동을 만들어 적용·저장하고 서버로 보낸다. 서버는 세이브를 통째로 믿지 않고 자기 세이브에 다시 적용한다.
    /// </summary>
    public sealed class PlayerActionRunner
    {
        /// <summary>한 번에 받는 행동 수 상한 (서버 부하·악용 방지).</summary>
        public const int MaxPerSubmission = 200;

        /// <summary>운영 켜고 끄기 (R-122): 서버는 저장소 값, 기기는 받아 둔 값. 없으면 데이터 그대로.</summary>
        public Func<ContentToggles> Toggles { get; set; }

        private readonly Dictionary<string, IPlayerActionHandler> _handlers = new Dictionary<string, IPlayerActionHandler>(StringComparer.Ordinal);

        private readonly DefinitionSet _defs;
        private readonly Game.Data.Rules.RuleFlags _flags;

        public PlayerActionRunner(DefinitionSet defs)
        {
            _defs = defs;
            _flags = defs.ResolveFlags();
            var troops = new TroopService(defs);
            var books = new SkillBookService(defs);
            Register(new Handler(ActionKinds.FormationSave, (s, a) =>
            {
                if (a.Corps == null) return false;
                int army = CampaignState.ArmyNumber(a.Situation);
                if (army > Army.Rank(defs, s).Armies) return false; // 계급의 군단 개수까지 (R-175)
                var ed = new FormationEditor(defs, s, a.Situation);
                ed.Draft.Clear();
                ed.Draft.AddRange(FromActionCorps(a.Corps));
                return ed.Apply();
            }));
            Register(new Handler(ActionKinds.FormationRemovePreset, (s, a) =>
            {
                bool ok = new FormationEditor(defs, s, a.Situation).RemovePreset();
                if (ok && CampaignState.ArmyNumber(a.Situation) >= 2) s.ArmyTerrains.Remove(a.Situation); // 군단을 지우면 전용 지형도
                return ok;
            }));
            // 군단 만들기 (R-175 고침, 2026-12-01 사용자: [+ 추가]로 만든 군단이 다른 군단에 갔다 오면 사라지던 것) — 바로 빈 군단으로 저장
            Register(new Handler(ActionKinds.ArmyAdd, (s, a) =>
            {
                if (s.ArmyKeys().Count >= Army.Rank(defs, s).Armies) return false;
                s.CompositionPresets[s.NextArmyKey()] = new List<CorpsComposition>();
                return true;
            }));
            // 장수 부대 (R-174): 장수 하나 = 부대 하나, 정하면 그 장수가 든 군단 편성도 같이
            Register(new Handler(ActionKinds.UnitAssign, (s, a) => GeneralUnits.Set(defs, s, a.GeneralId, a.UnitId, a.Count, a.Formation)));
            Register(new Handler(ActionKinds.UnitFormation, (s, a) => GeneralUnits.SetFormation(defs, s, a.GeneralId, a.Formation)));
            Register(new Handler(ActionKinds.UnitAuto, (s, a) => GeneralUnits.Auto(defs, s, a.GeneralId)));
            // 군단 전용 지형 (R-175): 있는 군단만, 지형은 편성 상황 목록(field · siege · naval) 중 하나 또는 없음
            Register(new Handler(ActionKinds.ArmyTerrain, (s, a) =>
            {
                int n = CampaignState.ArmyNumber(a.Situation);
                if (n < 1 || !s.ArmyKeys().Contains(a.Situation)) return false;
                string key = CampaignState.ArmyPrefix + n;
                if (string.IsNullOrEmpty(a.Terrain)) return s.ArmyTerrains.Remove(key) || true;
                if (!System.Linq.Enumerable.Contains(defs.Campaign.FormationSituations, a.Terrain)) return false;
                s.ArmyTerrains[key] = a.Terrain;
                return true;
            }));
            Register(new Handler(ActionKinds.SkillBookBuy, (s, a) => books.Buy(s, a.SkillId)));
            Register(new Handler(ActionKinds.SkillLearn, (s, a) => books.Learn(s, a.GeneralId, a.SkillId) == LearnCheck.Ok));
            Register(new Handler(ActionKinds.UnitConscript, (s, a) => troops.Conscript(s, a.UnitId, a.Count) > 0));
            Register(new Handler(ActionKinds.UnitRecruit, (s, a) => troops.Recruit(s, a.UnitId, a.Count) > 0));
            Register(new Handler(ActionKinds.UnitHeal, (s, a) =>
                (a.PayWith == Economy.ResourceIds.Supply || a.PayWith == Economy.ResourceIds.Gold) && troops.Heal(s, a.UnitId, a.Count, a.PayWith) > 0));
            // 장수 바로 치료 (R-189, 2026-12-06 사용자 "중상 치료는 불가한가?"): 남은 시간은 행동 시각 기준 — 기기 · 서버 같은 비용
            Register(new Handler(ActionKinds.GeneralHeal, (s, a) => a.GeneralId != null && a.DoneAtUnixSeconds > 0
                && new InjuryService(defs, defs.ResolveFlags(), new Game.Foundation.Time.ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds(a.DoneAtUnixSeconds))).HealNow(s, a.GeneralId, Economy.ResourceIds.Gold)));
            // 깃발 병력 옮기기 (R-194 · R-195, 2026-12-06 사용자 "보충은 내 병력내에서, 줄이면 집 예비로"): 곡식 없음. 기기 = 집 병종 묶음만 (+ = 남는 예비에서 뺌, − = 더함).
            // 깃발 쪽(내 깃발 · FromHome · 한도)은 서버 검사 · 반영 (ActionVerifier serverCheck)
            Register(new Handler(ActionKinds.FlagTroops, (s, a) =>
            {
                if (a.FlagKey == null || a.GeneralId == null || a.Count == 0) return false;
                var home = s.FindUnit(a.UnitId);
                if (home == null) return false;
                if (a.Count > 0)
                {
                    if (Game.Campaign.Roster.GeneralUnits.Left(s, a.GeneralId, a.UnitId) < a.Count) return false;
                    home.Troops -= a.Count;
                }
                else home.Troops += -a.Count;
                return true;
            }));
            Register(new Handler(ActionKinds.UnitCreate, (s, a) => troops.Create(s, a.TroopType) != null));
            Register(new Handler(ActionKinds.UnitDisband, (s, a) => troops.Disband(s, a.UnitId)));
            Register(new Handler(ActionKinds.UnitDismiss, (s, a) => troops.Dismiss(s, a.UnitId, a.Count))); // 병사 해산 (R-177)
            var growth = new TroopGrowthService(defs);
            Register(new Handler(ActionKinds.UnitTrain, (s, a) => growth.Train(s, a.UnitId)));
            Register(new Handler(ActionKinds.UnitPromote, (s, a) => growth.Promote(s, a.UnitId, a.TroopType, a.Count)));
            var gacha = new GachaService(defs);
            Register(new Handler(ActionKinds.GachaDraw, (s, a) => { gacha.Toggles = Toggles?.Invoke(); return gacha.Draw(s, a.BannerId, (int)a.Count, a.Seed, a.DoneAtUnixSeconds).Ok; }));
            Register(new Handler(ActionKinds.GachaFree, (s, a) => { gacha.Toggles = Toggles?.Invoke(); return gacha.DrawFree(s, a.BannerId, a.Seed, a.DoneAtUnixSeconds).Ok; }));
            var practice = new PracticeService(defs);
            Register(new Handler(ActionKinds.ContestPractice, (s, a) => practice.Apply(s, a) != null));
            // 포로 (R-66): 시각은 행동 시각(서버 시각 기준), 무작위는 행동의 시드 — 서버도 같은 결과
            Game.Campaign.Captivity.CaptivityService Captivity(PlayerAction a) => new Game.Campaign.Captivity.CaptivityService(defs, defs.ResolveFlags(),
                new Game.Foundation.Time.ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, a.DoneAtUnixSeconds))));
            // 시각 없는 등용(0)은 받지 않는다: 실패 시각이 0으로 적혀 다시 시도 대기가 걸리지 않았다 (2026-12-06 검토 7-3). 기기 · 서버는 늘 시각을 단다
            Register(new Handler(ActionKinds.PrisonerRecruit, (s, a) =>
                a.GeneralId != null && a.DoneAtUnixSeconds > 0 && Captivity(a).TryRecruit(s, a.GeneralId, new Game.Foundation.Random.SeededRandom(a.Seed)) != Game.Campaign.Captivity.RecruitOutcome.NotAllowed));
            Register(new Handler(ActionKinds.PrisonerRelease, (s, a) =>
            {
                if (a.GeneralId == null || s.FindPrisoner(a.GeneralId) == null) return false;
                Captivity(a).Release(s, a.GeneralId);
                return true;
            }));
            var shop = new PurchaseService(defs);
            Register(new Handler(ActionKinds.StorePurchase, (s, a) => { shop.Toggles = Toggles?.Invoke(); return shop.Apply(s, a); }));
            Register(new Handler(ActionKinds.StoreRestore, (s, a) => shop.Restore(s, a)));
            var cosmetics = new CosmeticService(defs);
            Register(new Handler(ActionKinds.CosmeticBuy, (s, a) => { cosmetics.Toggles = Toggles?.Invoke(); return cosmetics.Buy(s, a.CosmeticId); }));
            Register(new Handler(ActionKinds.CosmeticEquip, (s, a) => cosmetics.Equip(s, a.TroopType, a.Situation, a.CosmeticId)));
            var guides = new GuideService(defs);
            Register(new Handler(ActionKinds.GuideSeen, (s, a) => guides.MarkSeen(s, a.GuideId)));
            Register(new Handler(ActionKinds.GuideReset, (s, a) => guides.Reset(s)));
            var limitBreak = new LimitBreakService(defs);
            Register(new Handler(ActionKinds.GeneralLimitBreak, (s, a) => limitBreak.Apply(s, a.GeneralId)));
            // 우편 받기: 서버는 우편이 있는지·양이 맞는지 먼저 본다 (ActionVerifier의 serverCheck)
            Register(new Handler(ActionKinds.MailClaim, (s, a) =>
            {
                if (a.MailId == null || a.Count <= 0 || (a.PayWith != Economy.ResourceIds.Gold && a.PayWith != Economy.ResourceIds.Supply && a.PayWith != Economy.ResourceIds.Gem)) return false; // 금괴는 출석 우편 (R-112)
                new Economy.Wallet(s.Wallet).Add(a.PayWith, a.Count);
                return true;
            }));
            // 받을 것 없는 우편 지우기 (R-214): 세이브는 그대로, 우편함은 서버가 지운다 (ActionGate)
            Register(new Handler(ActionKinds.MailRead, (s, a) => a.MailId != null));
            Register(new Handler(ActionKinds.CollectionClaim, (s, a) => CollectionRewards.Claim(defs, s, a.Grade) != null)); // 수집 보상 (R-215)
            // 교환 · 금괴 해금 (R-112): 하루 한도는 행동 시각의 날 (시각 없는 교환은 거절: 0과 지금을 섞어 한도를 비우지 못하게)
            var daily = new DailyEconomy(defs);
            Register(new Handler(ActionKinds.Exchange, (s, a) => a.DoneAtUnixSeconds > 0 && daily.Exchange(s, a.PayWith, a.Situation, a.Count, a.DoneAtUnixSeconds) > 0));
            Register(new Handler(ActionKinds.SkillUnlockLearn, (s, a) => daily.UnlockLearn(s, a.SkillId)));
            // 개발 행동 (R-86): 서버는 마스터 계정의 것만 받는다 (StrategyGameModule). 기기는 개발 빌드·마스터일 때만 화면에 둔다.
            Register(new Handler(ActionKinds.DevGrant, (s, a) =>
            {
                if (a.Count == 0 || a.Count > DevGrantMax || a.Count < -DevGrantMax) return false;
                if (a.PayWith != Economy.ResourceIds.Supply && a.PayWith != Economy.ResourceIds.Gold && a.PayWith != Economy.ResourceIds.Gem) return false;
                var wallet = new Economy.Wallet(s.Wallet);
                if (a.Count > 0) { wallet.Add(a.PayWith, a.Count); return true; }
                // 빼기 (2026-12-13 사용자 "자원도 줄이는 게 있는 게 좋겠지"): 가진 만큼만, 0에서 멈춘다. 이미 0이면 바뀐 것 없음
                long take = System.Math.Min(wallet.Get(a.PayWith), -a.Count);
                return take > 0 && wallet.TrySpend(a.PayWith, take);
            }));
            Register(new Handler(ActionKinds.DevLordLevel, (s, a) =>
            {
                int max = System.Math.Max(1, defs.Campaign.LordMaxLevel);
                long to = System.Math.Max(1, System.Math.Min(max, s.LordLevel + a.Count));
                if (a.Count == 0 || to == s.LordLevel) return false;
                s.LordLevel = (int)to;
                return true;
            }));
            Register(new Handler(ActionKinds.AvatarCreate, (s, a) =>
            {
                if (s.FindGeneral(AvatarGeneral.GeneralId) != null || !defs.Generals.TryGetValue(AvatarGeneral.GeneralId, out var ad)) return false;
                s.Generals.Add(GeneralState.Join(ad));
                return true;
            }));
            Register(new Handler(ActionKinds.DevGiveGeneral, (s, a) =>
            {
                if (a.GeneralId == null) return false;
                var ids = new List<string>();
                if (a.GeneralId == "*") { foreach (var gid in defs.Generals.Keys) if (!AvatarGeneral.IsAvatar(gid)) ids.Add(gid); }
                else
                {
                    // 여러 명 = 쉼표로 이은 id (2026-12-13 사용자 "선택된 장수도 받을 수 있어야"): 모르는 id는 건너뛴다
                    foreach (var one in a.GeneralId.Split(','))
                    {
                        string gid = one.Trim();
                        if (gid.Length > 0 && defs.Generals.ContainsKey(gid) && !ids.Contains(gid)) ids.Add(gid);
                    }
                }
                ids.Sort(StringComparer.Ordinal);
                bool any = false;
                foreach (var id in ids)
                    if (s.FindGeneral(id) == null && s.FindPrisoner(id) == null) { s.Generals.Add(GeneralState.Join(defs.Generals[id])); any = true; }
                return any;
            }));
        }

        /// <summary>dev.grant 한 번 상한.</summary>
        public const long DevGrantMax = 1_000_000_000;

        public static PlayerAction DevGrant(string resource, long amount) => new PlayerAction { Kind = ActionKinds.DevGrant, PayWith = resource, Count = amount };
        public static PlayerAction DevLordLevel(long delta) => new PlayerAction { Kind = ActionKinds.DevLordLevel, Count = delta };
        public static PlayerAction AvatarCreate() => new PlayerAction { Kind = ActionKinds.AvatarCreate };
        public static PlayerAction DevGiveGeneral(string generalId) => new PlayerAction { Kind = ActionKinds.DevGiveGeneral, GeneralId = generalId };
        /// <summary>고른 장수 여럿 받기 (dev.giveGeneral, id를 쉼표로 이음).</summary>
        public static PlayerAction DevGiveGenerals(IEnumerable<string> generalIds) => DevGiveGeneral(string.Join(",", generalIds));

        public static List<ActionCorps> ToActionCorps(IEnumerable<CorpsComposition> comps)
        {
            var list = new List<ActionCorps>();
            foreach (var c in comps)
            {
                var ac = new ActionCorps { GeneralId = c.GeneralId, Formation = c.Formation, Role = c.Role, BoardRow = c.BoardRow, BoardCol = c.BoardCol, Commander = c.Commander };
                foreach (var p in c.Picks) ac.Picks.Add(new ActionPick { UnitId = p.UnitId, Troops = p.Troops, Hired = p.Hired });
                list.Add(ac);
            }
            return list;
        }

        public static List<CorpsComposition> FromActionCorps(IEnumerable<ActionCorps> corps)
        {
            var list = new List<CorpsComposition>();
            foreach (var c in corps)
            {
                var cc = new CorpsComposition { GeneralId = c?.GeneralId, Formation = c?.Formation, Role = c?.Role, BoardRow = c?.BoardRow, BoardCol = c?.BoardCol, Commander = c?.Commander ?? false };
                if (c?.Picks != null) foreach (var p in c.Picks) if (p != null) cc.Picks.Add(new TroopPick { UnitId = p.UnitId, Troops = p.Troops, Hired = p.Hired });
                list.Add(cc);
            }
            return list;
        }

        /// <summary>처리기를 더한다 (같은 종류가 있으면 바꾼다).</summary>
        public PlayerActionRunner Register(IPlayerActionHandler handler)
        {
            _handlers[handler.Kind] = handler;
            return this;
        }

        public bool Knows(string kind) => kind != null && _handlers.ContainsKey(kind);

        /// <summary>행동 하나. 모르는 종류이거나 규칙상 안 되면 false.</summary>
        public bool Apply(CampaignState state, PlayerAction action)
        {
            if (state == null || action?.Kind == null || !_handlers.TryGetValue(action.Kind, out var h)) return false;
            long upkeepWas = state.UpkeepAtUnixSeconds;
            if (action.DoneAtUnixSeconds > 0) CatchUp(state, action.DoneAtUnixSeconds);
            if (h.Apply(state, action)) return true;
            // 실패한 행동이 유지비 정산을 시작시키지 않게 (2026-12-06 검토 5-8): 기기는 실패한 행동을 기록에 넣지 않으니 서버는 그 시각에 시작하지 않는다.
            // 시작 전이었으면 CatchUp은 시작 시각만 찍었다 (곡식은 그대로). 나머지 시간 경과(회복 · 석방)는 화면을 열 때와 같은 것이라 둔다
            if (upkeepWas <= 0) state.UpkeepAtUnixSeconds = 0;
            return false;
        }

        /// <summary>
        /// 시각 at까지의 시간 경과를 먼저 (R-42): 유지비 (R-176) · 장수 부상 회복 · 부상병 회복 · 석방. 행동은 그 행동 시각에 기기 · 서버가 같이,
        /// 서버가 세이브를 보고 검사하는 요청(깃발 꽂기 · 추가 파견 · 회수 등)은 서버 시각에 — 기기 화면 Tick만 회복하면 서버와 어긋난다
        /// (2026-12-07: 부상이 끝난 장수를 서버가 아직 부상으로 보고 추가 파견을 거절하던 것).
        /// </summary>
        public void CatchUp(CampaignState state, long at)
        {
            if (state == null || at <= 0) return;
            Upkeep.Settle(_defs, state, at, start: true);
            StoryFlow.CatchUp(_defs, _flags, state, at);
        }

        // ---- 화면이 행동을 만드는 곳 ----

        public static PlayerAction SaveFormation(string situation, IEnumerable<CorpsComposition> draft) =>
            new PlayerAction { Kind = ActionKinds.FormationSave, Situation = situation, Corps = ToActionCorps(draft) };

        public static PlayerAction TrainUnit(string unitId) => new PlayerAction { Kind = ActionKinds.UnitTrain, UnitId = unitId };
        public static PlayerAction AssignUnit(string generalId, string unitId, long troops, string formation = null) => new PlayerAction { Kind = ActionKinds.UnitAssign, GeneralId = generalId, UnitId = unitId, Count = troops, Formation = formation };
        public static PlayerAction SetUnitFormation(string generalId, string formation) => new PlayerAction { Kind = ActionKinds.UnitFormation, GeneralId = generalId, Formation = formation };
        public static PlayerAction AutoUnit(string generalId) => new PlayerAction { Kind = ActionKinds.UnitAuto, GeneralId = generalId };
        public static PlayerAction AddArmy() => new PlayerAction { Kind = ActionKinds.ArmyAdd };
        public static PlayerAction SetArmyTerrain(string armyKey, string terrain) => new PlayerAction { Kind = ActionKinds.ArmyTerrain, Situation = armyKey, Terrain = terrain };
        public static PlayerAction LimitBreak(string generalId) => new PlayerAction { Kind = ActionKinds.GeneralLimitBreak, GeneralId = generalId };
        /// <param name="count">승급할 인원 (0 = 지금 병력 전부, 예전 행동과 같음).</param>
        public static PlayerAction PromoteUnit(string unitId, string to, long count = 0) => new PlayerAction { Kind = ActionKinds.UnitPromote, UnitId = unitId, TroopType = to, Count = count };

        public static PlayerAction DrawGacha(string bannerId, int count, ulong seed) =>
            new PlayerAction { Kind = ActionKinds.GachaDraw, BannerId = bannerId, Count = count, Seed = seed };

        public static PlayerAction DrawGachaFree(string bannerId, ulong seed, long nowUnixSeconds) =>
            new PlayerAction { Kind = ActionKinds.GachaFree, BannerId = bannerId, Seed = seed, DoneAtUnixSeconds = nowUnixSeconds };

        public static PlayerAction ClaimMail(Mail mail) =>
            new PlayerAction { Kind = ActionKinds.MailClaim, MailId = mail.Id, PayWith = mail.Resource, Count = mail.Amount };

        public static PlayerAction ReadMail(Mail mail) => new PlayerAction { Kind = ActionKinds.MailRead, MailId = mail.Id };
        public static PlayerAction ClaimCollection(string grade) => new PlayerAction { Kind = ActionKinds.CollectionClaim, Grade = grade };

        public static PlayerAction RemovePreset(string situation) => new PlayerAction { Kind = ActionKinds.FormationRemovePreset, Situation = situation };
        public static PlayerAction BuySkillBook(string skillId) => new PlayerAction { Kind = ActionKinds.SkillBookBuy, SkillId = skillId };
        public static PlayerAction LearnSkill(string generalId, string skillId) => new PlayerAction { Kind = ActionKinds.SkillLearn, GeneralId = generalId, SkillId = skillId };
        public static PlayerAction Conscript(string unitId, long count) => new PlayerAction { Kind = ActionKinds.UnitConscript, UnitId = unitId, Count = count };
        public static PlayerAction Recruit(string unitId, long count) => new PlayerAction { Kind = ActionKinds.UnitRecruit, UnitId = unitId, Count = count };
        /// <summary>장수 바로 치료 (R-189). 시각은 보낼 때 찍힘 (GameContext.Do).</summary>
        /// <summary>깃발 수비 충원 (R-194): 모자란 인원만큼 곡식.</summary>
        /// <summary>깃발 병력 옮기기 (R-195): count &gt; 0 = 집 예비 → 깃발 (충원), &lt; 0 = 깃발 → 집.</summary>
        public static PlayerAction FlagTroops(string flagKey, string generalId, string unitId, long count) =>
            new PlayerAction { Kind = ActionKinds.FlagTroops, FlagKey = flagKey, GeneralId = generalId, UnitId = unitId, Count = count };

        public static PlayerAction HealGeneral(string generalId, long nowUnixSeconds = 0) => new PlayerAction { Kind = ActionKinds.GeneralHeal, GeneralId = generalId, DoneAtUnixSeconds = nowUnixSeconds };
        public static PlayerAction Heal(string unitId, long count, string payWith) => new PlayerAction { Kind = ActionKinds.UnitHeal, UnitId = unitId, Count = count, PayWith = payWith };
        public static PlayerAction CreateUnit(string troopType) => new PlayerAction { Kind = ActionKinds.UnitCreate, TroopType = troopType };
        public static PlayerAction RecruitPrisoner(string generalId, ulong seed) => new PlayerAction { Kind = ActionKinds.PrisonerRecruit, GeneralId = generalId, Seed = seed };
        public static PlayerAction ReleasePrisoner(string generalId) => new PlayerAction { Kind = ActionKinds.PrisonerRelease, GeneralId = generalId };
        public static PlayerAction Purchase(string productId, string receipt) => new PlayerAction { Kind = ActionKinds.StorePurchase, ProductId = productId, Receipt = receipt };
        public static PlayerAction RestorePurchase(string productId, string receipt) => new PlayerAction { Kind = ActionKinds.StoreRestore, ProductId = productId, Receipt = receipt };
        public static PlayerAction SeeGuide(string guideId) => new PlayerAction { Kind = ActionKinds.GuideSeen, GuideId = guideId };
        public static PlayerAction ResetGuides() => new PlayerAction { Kind = ActionKinds.GuideReset };
        public static PlayerAction BuyCosmetic(string id) => new PlayerAction { Kind = ActionKinds.CosmeticBuy, CosmeticId = id };
        /// <param name="id">null = 벗기 (기본 모습).</param>
        public static PlayerAction EquipCosmetic(string troop, string kind, string id) => new PlayerAction { Kind = ActionKinds.CosmeticEquip, TroopType = troop, Situation = kind, CosmeticId = id };
        public static PlayerAction Exchange(string from, string to, long amount, long nowUnixSeconds) =>
            new PlayerAction { Kind = ActionKinds.Exchange, PayWith = from, Situation = to, Count = amount, DoneAtUnixSeconds = nowUnixSeconds };
        public static PlayerAction UnlockSkillLearn(string skillId) => new PlayerAction { Kind = ActionKinds.SkillUnlockLearn, SkillId = skillId };
        public static PlayerAction DisbandUnit(string unitId) => new PlayerAction { Kind = ActionKinds.UnitDisband, UnitId = unitId };
        public static PlayerAction DismissTroops(string unitId, long count) => new PlayerAction { Kind = ActionKinds.UnitDismiss, UnitId = unitId, Count = count };

        private sealed class Handler : IPlayerActionHandler
        {
            private readonly Func<CampaignState, PlayerAction, bool> _apply;
            public Handler(string kind, Func<CampaignState, PlayerAction, bool> apply) { Kind = kind; _apply = apply; }
            public string Kind { get; }
            public bool Apply(CampaignState state, PlayerAction action) => _apply(state, action);
        }
    }

    /// <summary>서버 쪽 행동 검증 (참고 서버·가짜 서버 공통): 서버 세이브 사본에 차례로 적용하고, 모두 되면 새 세이브 JSON.</summary>
    public static class ActionVerifier
    {
        /// <summary>시각 검사(R-42: 세이브 시각 이후, 차례대로, 지금까지) → 적용(R-41). savedAt = 마지막 행동 시각 (새 세이브 시각).</summary>
        /// <param name="serverCheck">서버만 아는 조건 (예: 우편이 있는가). false면 그 순번에서 badAction. null이면 없음.</param>
        /// <param name="serverSeed">
        /// 서버만 아는 무작위 값 (부를 때마다 새 값). 주면 무작위를 서버가 정하는 행동(<see cref="ActionKinds.ServerSeeded"/>)의 시드를 이 값과 섞어 바꾸고,
        /// 쓴 시드를 판정의 Seeds에 담는다 (검토 7-3). null이면 보낸 시드 그대로 (서버 없는 시험).
        /// </param>
        public static ActionVerdict Apply(PlayerActionRunner runner, CloudSave save, ActionSubmission submission, long nowUnixSeconds, out string json, out long savedAt,
            Func<PlayerAction, bool> serverCheck = null, Func<ulong> serverSeed = null)
        {
            json = null;
            savedAt = save?.SavedAtUnixSeconds ?? 0;
            var state = SaveJson.Read(save?.Json);
            if (state == null || submission?.Actions == null || submission.Actions.Count == 0 || submission.Actions.Count > PlayerActionRunner.MaxPerSubmission)
                return new ActionVerdict { Valid = false, Reason = VerdictReasons.BadAction, FailedIndex = 0 };
            long floor = savedAt;
            List<ulong> seeds = serverSeed == null ? null : new List<ulong>();
            for (int i = 0; i < submission.Actions.Count; i++)
            {
                var a = submission.Actions[i];
                if (seeds != null)
                {
                    bool mix = a != null && ActionKinds.ServerSeeded(a.Kind);
                    if (mix) a.Seed = MixSeed(a.Seed, serverSeed());
                    seeds.Add(mix ? a.Seed : 0UL);
                }
                long at = RecordTime.Resolve(a?.DoneAtUnixSeconds ?? 0, nowUnixSeconds);
                if (!RecordTime.Allowed(floor, at, nowUnixSeconds)) return new ActionVerdict { Valid = false, Reason = VerdictReasons.BadTime, FailedIndex = i };
                // 시각 없는 행동(0)은 받은 시각으로 실행한다: 검사만 바꾼 시각으로 하고 실행은 0으로 하면 날짜 한도 · 기간 계산이 1970년 기준이 됐다 (2026-12-06 검토 7-1). 기기는 늘 시각을 단다
                if (a != null && a.DoneAtUnixSeconds <= 0) a.DoneAtUnixSeconds = at;
                if ((serverCheck != null && !serverCheck(a)) || !runner.Apply(state, a)) return new ActionVerdict { Valid = false, Reason = VerdictReasons.BadAction, FailedIndex = i };
                floor = System.Math.Max(floor, at);
            }
            json = SaveJson.Write(state);
            savedAt = System.Math.Min(floor, nowUnixSeconds);
            return new ActionVerdict { Valid = true, Reason = VerdictReasons.Ok, Seeds = seeds };
        }

        /// <summary>기기 시드와 서버 값을 섞은 시드 (고르게 흩는 64비트 섞기). 서버 값을 모르면 결과를 미리 알 수 없다.</summary>
        public static ulong MixSeed(ulong deviceSeed, ulong serverValue)
        {
            unchecked
            {
                ulong z = (deviceSeed ^ 0x9E3779B97F4A7C15UL) * 0xBF58476D1CE4E5B9UL + serverValue;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }

    /// <summary>
    /// 기록 시각 규칙 (verification R-42): 기록(행동·전투)은 기기가 한 시각을 달고 온다. 서버는 그 시각으로 다시 계산한다.
    /// 허용: 서버 세이브 시각(앞 기록) 이후 · 지금 이전 · 너무 오래되지 않음. 시계 차이는 조금 봐준다.
    /// </summary>
    public static class RecordTime
    {
        /// <summary>오프라인 기록을 받아 주는 기간 (초). 이보다 오래된 기록은 거절 (구출 기한 등 시간 규칙을 미루지 못하게).</summary>
        public const long MaxOfflineSeconds = 72 * 3600;
        /// <summary>기기·서버 시계 차이 허용 (초).</summary>
        public const long SkewSeconds = 120;

        /// <summary>0이면 지금.</summary>
        public static long Resolve(long at, long now) => at <= 0 ? now : at;

        public static bool Allowed(long floor, long at, long now) =>
            at >= floor - SkewSeconds && at <= now + SkewSeconds && at >= now - MaxOfflineSeconds;
    }
}
