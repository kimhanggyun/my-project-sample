using System;
using System.Collections.Generic;
using Game.Campaign.Save;
using Game.Data.Defs;
using Game.Online;

namespace Game.Flow
{
    /// <summary>
    /// 서버가 전투 · 행동 묶음을 받아 하는 일 가운데 저장소와 무관한 부분 (2026-12-06 검토 7-20g).
    /// 참고 서버(server/Game.Server의 StrategyGameModule)와 기기 안 가짜 서버(<see cref="LocalOnlineService"/>)가 같이 부른다.
    /// 예전에는 두 곳에 따로 적혀 있어 녹화 저장 조건 · 등록자 보상 우편 · 개발 행동 검사가 어긋났다 — 여기를 고치면 두 서버가 같이 바뀐다.
    /// 저장(세이브 · 깃발 장부 · 우편 · 고용 기록)은 부르는 쪽이 한다.
    /// </summary>
    public static class ServerSteps
    {
        /// <summary>그 전투가 깃발 공성전이면 깃발 키, 아니면 null (R-97).</summary>
        public static string FlagKeyOf(BattleSubmission s)
        {
            if (s == null || !TerritoryBattles.IsTerritoryStep(s.StepId)) return null;
            string region = TerritoryBattles.RegionOf(s.StepId);
            return Game.Territory.FlagDefs.IsFlagKey(region) ? region : null;
        }

        /// <summary>
        /// 떠돌이 부대 전투를 받을 수 없는 까닭 (R-218, 그 전투가 아니거나 괜찮으면 null): 내 깃발 원과 겹침 · 파견 중인 장수 출진.
        /// 서 있는 시간 · 이미 이김 · 진 뒤 대기는 출진 준비 (<see cref="Bands.Check"/>)가 그 전투 시각으로 본다.
        /// </summary>
        public static string BandRefusal(Game.Territory.TerritoryDefs territory, string accountId, IReadOnlyDictionary<string, TerritoryOwner> owners, BattleSubmission s) =>
            !Bands.IsStep(s?.StepId) ? null : Bands.CheckReach(territory, accountId, owners, TerritoryBattles.RegionOf(s.StepId)) ?? TerritoryFlags.SortieOnFlag(s, owners, accountId);

        /// <summary>
        /// 공성전 전투를 받을 수 없는 까닭 (없으면 null): 깃발 · 보호 · 범위 (R-97) → 준비 시간 (R-113) → 파견 중인 장수 출진 (R-175).
        /// </summary>
        public static string SiegeRefusal(Game.Territory.TerritoryDefs territory, DefinitionSet defs, string saveJson, string accountId,
            IReadOnlyDictionary<string, TerritoryOwner> owners, string flagKey, BattleSubmission s, long now, Func<string, string> allianceOf = null) =>
            TerritoryFlags.CheckSiege(territory, defs, SaveJson.Read(saveJson), accountId, owners, flagKey, now, allianceOf)
            ?? TerritoryFlags.CheckSiegeReady(territory, owners, flagKey, accountId, now)
            ?? TerritoryFlags.SortieOnFlag(s, owners, accountId);

        /// <summary>
        /// 깃발을 빼앗으면 공격 장수 병사가 그 깃발로 간다 (R-195): 세이브를 저장하기 전에 집에서 빼고 (json을 고침), 그 수비를 돌려준다.
        /// 빼앗지 못했거나 깃발을 뽑는 공격이면 null (json 그대로).
        /// </summary>
        public static TerritoryDefense GarrisonOnCapture(DefinitionSet defs, BattleSubmission s, BattleVerdict verdict, string flagKey, ref string json)
        {
            if (flagKey == null || verdict == null || verdict.Winner != StoryFlow.PlayerTeam || FlagActions.IsRemove(s.FlagAction)) return null;
            var won = SaveJson.Read(json);
            var garrison = TerritoryFlags.CaptureGarrison(defs, won, TerritoryFlags.AttackerGeneral(s, won));
            if (garrison != null) json = SaveJson.Write(won);
            return garrison;
        }

        /// <summary>
        /// 고용 뒤처리 (세이브를 저장한 뒤): 고용 횟수 기록 → 고용 결과가 있으면 그 전투 녹화를 남김 (R-120, 고용한 사람 · 등록자들이 볼 수 있게) →
        /// 등록마다 이력 (R-44) → 등록자 보상 우편 (R-25, 배신한 용병의 등록자는 없음 R-99).
        /// </summary>
        /// <param name="addReplay">녹화 JSON · 볼 수 있는 계정 → 녹화 id.</param>
        /// <param name="record">고용 결과 · 녹화 id(없으면 null)를 그 등록의 이력에.</param>
        public static void SettleHire(DefinitionSet defs, HireRules hire, HiredForces hired, string accountId, long at, long now,
            Action<List<HireLogEntry>> addLog, Func<string, HireListing> listingOf, Func<string, HashSet<string>, string> addReplay,
            Action<HireOutcome, string> record, Action<string, Mail> sendMail)
        {
            if (hired == null) return;
            var log = new List<HireLogEntry>();
            foreach (var u in hired.Uses) log.Add(new HireLogEntry { ListingId = u.ListingId, AtUnixSeconds = at });
            addLog(log);
            string replayId = null;
            // 떠돌이 용병 (R-212)은 등록자가 없다: 이력 · 녹화 · 보상 우편 없음
            var outcomes = hired.Outcomes.FindAll(o => !Wanderers.IsWanderer(o.ListingId));
            if (hired.Replay != null && outcomes.Count > 0)
            {
                hired.Replay.SavedAtUnixSeconds = at;
                var viewers = new HashSet<string>(StringComparer.Ordinal) { accountId };
                foreach (var o in outcomes) { var l = listingOf(o.ListingId); if (l?.OwnerAccountId != null) viewers.Add(l.OwnerAccountId); }
                replayId = addReplay(ReplayService.Write(hired.Replay), viewers);
            }
            foreach (var o in outcomes) record(o, replayId);
            foreach (var c in hired.Charges)
            {
                if (Wanderers.IsWanderer(c.ListingId) || hired.BetrayedOwners.Contains(c.OwnerAccountId)) continue;
                long reward = hire.OwnerReward(c.Cost);
                if (reward > 0) sendMail(c.OwnerAccountId, new Mail { Kind = MailKinds.HireReward, Resource = c.Resource, Amount = reward, ListingId = c.ListingId, CreatedAtUnixSeconds = now });
            }
        }

        /// <summary>
        /// 깃발 병력 옮기기 반영 (R-195, 세이브를 저장한 뒤). 검사와 반영 사이에 그 깃발이 사라졌거나 주인이 바뀌어 반영하지 못했으면 false —
        /// 부르는 쪽이 <see cref="GiveBackTroops"/>로 집에서 뺀 병사를 돌려준다 (검토 7-9).
        /// </summary>
        public static bool ApplyTroopMove(DefinitionSet defs, TerritoryFlags.TroopMoves moves, Dictionary<string, TerritoryOwner> owners, string flagKey, string accountId)
        {
            if (TerritoryFlags.TroopMoves.Lost(owners, flagKey, accountId)) return false;
            moves.Apply(defs, owners, flagKey, accountId);
            return true;
        }

        /// <summary>반영하지 못한 깃발들로 보낸 병사를 세이브의 집 묶음에 돌려준다. 고친 세이브 JSON, 돌려줄 것이 없으면 null.</summary>
        public static string GiveBackTroops(TerritoryFlags.TroopMoves moves, List<string> lostFlags, string saveJson)
        {
            if (lostFlags == null || lostFlags.Count == 0) return null;
            var state = SaveJson.Read(saveJson);
            bool changed = false;
            foreach (var key in lostFlags) changed |= moves.GiveBack(state, key);
            return changed ? SaveJson.Write(state) : null;
        }
    }

    /// <summary>
    /// 행동 묶음의 서버 검사 (<see cref="ActionVerifier"/>의 serverCheck): 결제 영수증 → 개발 행동은 허락된 계정만 (R-86) →
    /// 깃발 병력 옮기기는 장부 검사 (R-195) → 우편 받기는 내 우편함에 같은 자원 · 양으로 있어야 하고 한 묶음에서 두 번 받을 수 없다.
    /// 참고 서버 · 기기 안 가짜 서버가 같이 쓴다 (검토 7-20g).
    /// </summary>
    public sealed class ActionGate
    {
        private readonly ReceiptCheck _receipts;
        private readonly Func<bool> _devAllowed;
        private readonly Func<PlayerAction, bool> _flagTroops;
        private readonly Func<string, Mail> _mailOf;

        /// <summary>이 묶음에서 받은 우편 id (세이브를 저장한 뒤 우편함에서 지운다).</summary>
        public HashSet<string> Claimed { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <param name="devAllowed">이 계정이 개발 행동(dev.*)을 써도 되는가.</param>
        /// <param name="flagTroops">깃발 병력 옮기기 한 건의 장부 검사 (깃발 키는 있음).</param>
        /// <param name="mailOf">우편 id → 내 우편함의 그 우편 (없으면 null).</param>
        public ActionGate(ReceiptCheck receipts, Func<bool> devAllowed, Func<PlayerAction, bool> flagTroops, Func<string, Mail> mailOf)
        {
            _receipts = receipts;
            _devAllowed = devAllowed;
            _flagTroops = flagTroops;
            _mailOf = mailOf;
        }

        public bool Check(PlayerAction a)
        {
            if (!_receipts.Check(a)) return false;
            if (ActionKinds.IsDev(a?.Kind)) return _devAllowed();
            if (a?.Kind == ActionKinds.FlagTroops) return a.FlagKey != null && _flagTroops(a);
            if (a?.Kind == ActionKinds.MailRead)
            {
                var note = _mailOf(a.MailId);
                return note != null && MailKinds.ReadOnly(note.Kind) && Claimed.Add(note.Id);
            }
            if (a?.Kind != ActionKinds.MailClaim) return true;
            var m = _mailOf(a.MailId);
            return m != null && m.Resource == a.PayWith && m.Amount == a.Count && Claimed.Add(m.Id);
        }
    }
}
