using Game.Foundation;
using System;
using System.Collections.Generic;
using Game.Campaign;
using Game.Campaign.Roster;
using Game.Data.Defs;
using Game.Foundation.Geo;
using Game.Online;
using Game.Territory;

namespace Game.Flow
{
    /// <summary>
    /// 영토 깃발 (territory-v2.md 2장, verification R-96 · R-97 · R-109): 깃발 = 장수 1명 이상 + 그 군단 병력, 깃발 둘레 원(반지름 = 계정 계급)이 땅. 장수는 회수할 수 있고 모두 회수하면 깃발이 사라진다.
    /// 저장소와 무관한 계산 — 참고 서버 · 가짜 서버 · 기기가 같이 쓴다. 깃발은 영토 주인 장부(TerritoryOwner)에 "flag:" 키로 둔다.
    /// </summary>
    public static class TerritoryFlags
    {
        /// <summary>날 번호 (하루 잃는 상한, R-168) — 출석 · 교환과 같은 하루 (<see cref="GameDay"/>).</summary>
        public static long DayOf(DefinitionSet defs, long unixSeconds) => GameDay.Of(defs, unixSeconds);

        /// <summary>주인이 깃발을 하나 잃음: 그 주인의 남은 깃발마다 오늘 잃은 수 + 1 (날이 바뀌었으면 1부터).</summary>
        public static void NoteLoss(DefinitionSet defs, IDictionary<string, TerritoryOwner> owners, string accountId, long at)
        {
            if (accountId == null) return;
            long day = DayOf(defs, at);
            int count = 1;
            foreach (var o in owners.Values) if (o.OwnerAccountId == accountId && FlagDefs.IsFlagKey(o.RegionId) && o.LossDay == day) count = Math.Max(count, o.LossCount + 1);
            foreach (var o in owners.Values) if (o.OwnerAccountId == accountId && FlagDefs.IsFlagKey(o.RegionId)) { o.LossDay = day; o.LossCount = count; }
        }

        /// <summary>새 깃발에 그 주인의 오늘 잃은 수를 옮긴다 (새로 꽂아 상한을 피하지 않게).</summary>
        private static void CopyLosses(IDictionary<string, TerritoryOwner> owners, string accountId, TerritoryOwner flag)
        {
            foreach (var o in owners.Values)
                if (o != flag && o.OwnerAccountId == accountId && FlagDefs.IsFlagKey(o.RegionId) && (o.LossDay > flag.LossDay || (o.LossDay == flag.LossDay && o.LossCount > flag.LossCount)))
                { flag.LossDay = o.LossDay; flag.LossCount = o.LossCount; }
        }

        /// <summary>남은 장수의 자리만 남긴 수비판 (회수 뒤).</summary>
        /// <summary>
        /// 수비가 이긴 깃발전의 손실 (R-193): 수비 부대("D" + 군단 차례 + "_" + 슬롯)마다 남은 인원으로 줄인다 (늘리지는 않음). 병사는 집을 떠나 있으므로(R-195) 깃발만 줄고
        /// 주인 세이브는 건드리지 않는다. 하나라도 바뀌면 수비 판 + 1 (그 뒤 공격은 줄어든 병력과 싸움).
        /// </summary>
        public static bool ApplyLosses(TerritoryOwner flag, Dictionary<string, long> left)
        {
            var d = flag?.Defense;
            if (d?.Corps == null || left == null || left.Count == 0) return false;
            bool changed = false;
            for (int i = 0; i < d.Corps.Count; i++)
                foreach (var du in d.Corps[i].Units ?? new List<DefenseUnit>())
                {
                    if (!left.TryGetValue("D" + (i + 1) + "_" + du.Slot, out long rest)) continue;
                    var u = ReadUnit(du);
                    if (u == null) continue;
                    rest = Math.Max(0, Math.Min(u.Troops, rest));
                    if (rest == u.Troops) continue;
                    u.Troops = rest;
                    du.UnitJson = OnlineJson.Write(u);
                    changed = true;
                }
            if (changed) d.Version++;
            return changed;
        }

        /// <summary>수비 장수 사본 (GeneralJson). 못 읽으면 null.</summary>
        private static GeneralState ReadGeneral(DefenseCorps dc)
        {
            try { return OnlineJson.Read<GeneralState>(dc?.GeneralJson); } catch (Exception) { return null; }
        }

        /// <summary>수비 군단의 가득 인원 (R-194 고침, 2026-12-06 사용자 "통솔에 따라 부대 인원 제한이 있으니 동일하게"): 그 장수 사본의 통솔 한도. 지금이 더 많으면 지금.</summary>
        private static long FullOf(DefinitionSet defs, DefenseCorps dc, long now) => Math.Max(now, GeneralUnits.CapOf(defs, ReadGeneral(dc)));

        private static long NowOf(DefenseCorps dc)
        {
            long n = 0;
            foreach (var du in dc.Units ?? new List<DefenseUnit>()) n += ReadUnit(du)?.Troops ?? 0;
            return n;
        }

        /// <summary>장수마다 수비 병력 (지금, 가득 = 통솔 한도) — 화면 표시용. 깃발에 없는 장수면 (0, 0).</summary>
        public static (long now, long full) TroopsOf(DefinitionSet defs, TerritoryOwner flag, string generalId)
        {
            long now = 0, full = 0;
            foreach (var dc in flag?.Defense?.Corps ?? new List<DefenseCorps>())
            {
                if (ReadGeneral(dc)?.GeneralId != generalId) continue;
                long n = NowOf(dc);
                now += n;
                full += FullOf(defs, dc, n);
            }
            return (now, full);
        }

        /// <summary>그 장수의 깃발 군단 (없으면 null).</summary>
        public static DefenseCorps CorpsOn(TerritoryOwner flag, string generalId)
        {
            if (generalId == null) return null;
            foreach (var dc in flag?.Defense?.Corps ?? new List<DefenseCorps>()) if (ReadGeneral(dc)?.GeneralId == generalId) return dc;
            return null;
        }

        /// <summary>깃발 군단의 집 병종 묶음 (첫 부대의 UnitId) · 병종 · 그 묶음 인원 (R-195, 화면 · 행동용). 없으면 (null, null, 0).</summary>
        public static (string unitId, string troopType, long now) UnitOn(TerritoryOwner flag, string generalId)
        {
            var dc = CorpsOn(flag, generalId);
            string uid = null, type = null;
            long n = 0;
            foreach (var du in dc?.Units ?? new List<DefenseUnit>())
            {
                var u = ReadUnit(du);
                if (u == null) continue;
                if (uid == null) { uid = u.UnitId; type = u.TroopType; }
                if (u.UnitId == uid) n += u.Troops;
            }
            return (uid, type, n);
        }

        /// <summary>
        /// [충원] 계획 (R-194 · R-195, 화면용): FromHome 군단마다 min(통솔 한도 − 지금, 집에 남는 예비) — 같은 묶음을 여러 장수가 나눠 쓰면 앞 장수부터.
        /// (장수, 집 묶음, 더할 인원) 목록, 0명은 뺀다. 예전 사본 군단은 들지 않는다.
        /// </summary>
        public static List<(string generalId, string unitId, long add)> RefillPlan(DefinitionSet defs, CampaignState state, TerritoryOwner flag)
        {
            var list = new List<(string, string, long)>();
            var taken = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var dc in flag?.Defense?.Corps ?? new List<DefenseCorps>())
            {
                var g = ReadGeneral(dc);
                if (!dc.FromHome || g?.GeneralId == null || state == null) continue;
                var (uid, _, n) = UnitOn(flag, g.GeneralId);
                if (uid == null) continue;
                taken.TryGetValue(uid, out long before);
                long add = Math.Min(GeneralUnits.CapOf(defs, g) - n, GeneralUnits.Left(state, g.GeneralId, uid) - before);
                if (add <= 0) continue;
                taken[uid] = before + add;
                list.Add((g.GeneralId, uid, add));
            }
            return list;
        }

        /// <summary>[전군 충원] 창의 한 줄 (R-194 · R-195, 화면용): 깃발에 나간 장수 하나 — 지금 인원 · 통솔 한도 · 그 집 묶음에 남는 예비.</summary>
        public sealed class RefillRow
        {
            public string GeneralId, UnitId, TroopType;
            public long Now, Cap, Pool;
            /// <summary>한도까지 모자란 인원.</summary>
            public long Short => Math.Max(0, Cap - Now);
        }

        /// <summary>[전군 충원] 줄들 (R-194 · R-195): FromHome 군단 가운데 한도까지 모자란 장수만, 깃발 군단 순서대로. 예전 사본 군단은 들지 않는다.</summary>
        public static List<RefillRow> RefillRows(DefinitionSet defs, CampaignState state, TerritoryOwner flag)
        {
            var rows = new List<RefillRow>();
            foreach (var dc in flag?.Defense?.Corps ?? new List<DefenseCorps>())
            {
                var g = ReadGeneral(dc);
                if (!dc.FromHome || g?.GeneralId == null || state == null) continue;
                var (uid, type, n) = UnitOn(flag, g.GeneralId);
                if (uid == null) continue;
                var row = new RefillRow { GeneralId = g.GeneralId, UnitId = uid, TroopType = type, Now = n, Cap = GeneralUnits.CapOf(defs, g), Pool = GeneralUnits.Left(state, g.GeneralId, uid) };
                if (row.Short > 0) rows.Add(row);
            }
            return rows;
        }

        /// <summary>
        /// 모두 채울 때 줄마다 더할 인원 (R-194): 한도까지. 같은 집 묶음을 여러 장수가 나눠 쓰는데 예비가 모자라면 모자란 만큼에 비례해 나누고, 나머지는 앞 장수부터.
        /// </summary>
        public static long[] RefillFull(IReadOnlyList<RefillRow> rows)
        {
            var add = new long[rows?.Count ?? 0];
            var need = new Dictionary<string, long>(StringComparer.Ordinal);
            for (int i = 0; i < add.Length; i++) { need.TryGetValue(rows[i].UnitId, out long s); need[rows[i].UnitId] = s + rows[i].Short; }
            var left = new Dictionary<string, long>(StringComparer.Ordinal);
            for (int i = 0; i < add.Length; i++)
            {
                var r = rows[i];
                long pool = Math.Max(0, r.Pool), sum = need[r.UnitId];
                if (!left.ContainsKey(r.UnitId)) left[r.UnitId] = Math.Min(pool, sum);
                add[i] = sum <= pool ? r.Short : r.Short * pool / sum;
                left[r.UnitId] -= add[i];
            }
            for (int i = 0; i < add.Length; i++)
            {
                long more = Math.Min(left[rows[i].UnitId], rows[i].Short - add[i]);
                if (more <= 0) continue;
                add[i] += more;
                left[rows[i].UnitId] -= more;
            }
            return add;
        }

        /// <summary>전체 막대 (R-194): 모두 채울 때(<see cref="RefillFull"/>)의 합 가운데 total명만 — 줄마다 같은 비율, 나머지는 앞 줄부터. 합 = total (0 ~ 모두).</summary>
        public static long[] RefillSplit(long[] full, long total)
        {
            var add = new long[full?.Length ?? 0];
            long most = 0;
            foreach (long f in full ?? new long[0]) most += f;
            total = Math.Max(0, Math.Min(most, total));
            if (most <= 0) return add;
            long used = 0;
            for (int i = 0; i < add.Length; i++) { add[i] = full[i] * total / most; used += add[i]; }
            for (int i = 0; i < add.Length && used < total; i++)
            {
                long more = Math.Min(total - used, full[i] - add[i]);
                add[i] += more;
                used += more;
            }
            return add;
        }

        /// <summary>한 줄을 손으로 바꿀 때 그 줄에 넣을 수 있는 최대 (R-194): 한도까지 모자란 인원과, 같은 집 묶음에서 다른 줄이 쓰고 남은 예비 가운데 작은 쪽.</summary>
        public static long RefillRoom(IReadOnlyList<RefillRow> rows, long[] add, int index)
        {
            long others = 0;
            for (int i = 0; i < rows.Count; i++) if (i != index && rows[i].UnitId == rows[index].UnitId) others += add[i];
            return Math.Max(0, Math.Min(rows[index].Short, rows[index].Pool - others));
        }

        /// <summary>
        /// 파견 = 집을 떠남 (R-195, 2026-12-06 사용자): 그 장수들의 깃발 군단을 FromHome으로 하고, 부대 인원만큼 집 병종 묶음에서 뺀다 (집에 모자라면 깃발 쪽을 있는 만큼으로).
        /// 장수 부대는 비운다 (진형은 그대로 — 돌아오면 다시 채움). 집에 없는 묶음(용병 등)은 그대로 둔다. 이미 FromHome인 군단은 건너뜀.
        /// </summary>
        public static void LeaveHome(CampaignState state, TerritoryOwner flag, ICollection<string> generalIds)
        {
            if (state == null || flag?.Defense?.Corps == null || generalIds == null) return;
            foreach (var dc in flag.Defense.Corps)
            {
                string gid = ReadGeneral(dc)?.GeneralId;
                if (gid == null || dc.FromHome || !generalIds.Contains(gid)) continue;
                dc.FromHome = true;
                foreach (var du in dc.Units ?? new List<DefenseUnit>())
                {
                    var u = ReadUnit(du);
                    var home = u == null ? null : state.FindUnit(u.UnitId);
                    if (home == null) continue;
                    long take = Math.Max(0, Math.Min(home.Troops, u.Troops));
                    home.Troops -= take;
                    if (take != u.Troops) { u.Troops = take; du.UnitJson = OnlineJson.Write(u); }
                }
                if (dc.Units != null && dc.Units.Exists(du => (ReadUnit(du)?.Troops ?? 1) > 0)) dc.Units.RemoveAll(du => (ReadUnit(du)?.Troops ?? 1) <= 0);
                GeneralUnits.SendOut(state, gid);
            }
        }

        /// <summary>
        /// 회수 = 돌아옴 (R-195): FromHome 군단의 남은 인원을 집 병종 묶음에 더하고 (묶음이 없어졌으면 그 병종 묶음을 다시 만듦) 장수 부대를 그 인원 · 깃발 진형으로.
        /// 예전 사본 군단(FromHome 아님)은 아무것도 하지 않는다 (집 병력이 줄지 않았으므로).
        /// </summary>
        public static void ComeHome(DefinitionSet defs, CampaignState state, DefenseCorps dc)
        {
            if (state == null || dc == null || !dc.FromHome) return;
            string gid = ReadGeneral(dc)?.GeneralId, uid = null;
            long back = 0;
            foreach (var du in dc.Units ?? new List<DefenseUnit>())
            {
                var u = ReadUnit(du);
                if (u == null || u.Troops <= 0) continue;
                var home = state.FindUnit(u.UnitId) ?? (u.TroopType != null ? Army.EnsurePool(defs, state, u.TroopType) : null);
                if (home == null) continue;
                home.Troops += u.Troops;
                if (uid == null || home.UnitId == uid) { uid = home.UnitId; back += u.Troops; }
            }
            if (gid != null) GeneralUnits.ComeBack(defs, state, gid, uid, back, dc.Formation);
        }

        /// <summary>
        /// 깃발 병력 옮기기 검사 (R-194 · R-195, 행동 flag.troops의 서버 검사): 내 깃발 · 공격받는 중 아님 · 그 장수 군단이 FromHome · 같은 집 묶음 · delta ≠ 0 ·
        /// 결과 1 ≤ 인원 ≤ 통솔 한도(그 장수 사본). before = 같은 묶음에서 앞 행동까지 반영한 인원 (null이면 지금 깃발 인원). 되면 null과 결과 인원, 아니면 까닭.
        /// </summary>
        public static string CheckTroops(TerritoryDefs territory, DefinitionSet defs, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId,
            string flagKey, string generalId, string unitId, long delta, long? before, long now, out long after)
        {
            after = 0;
            if (flagKey == null || owners == null || !owners.TryGetValue(flagKey, out var flag) || flag == null) return PlantReasons.NoFlag;
            if (flag.OwnerAccountId != accountId) return PlantReasons.NotMine;
            if (territory?.Flags != null && SiegeActive(territory.Flags, flag, now)) return PlantReasons.UnderSiege;
            var dc = CorpsOn(flag, generalId);
            var (uid, _, n) = UnitOn(flag, generalId);
            if (dc == null || !dc.FromHome || uid == null || uid != unitId || delta == 0) return PlantReasons.BadBoard;
            after = (before ?? n) + delta;
            if (after < 1 || after > GeneralUnits.CapOf(defs, ReadGeneral(dc))) return PlantReasons.BadBoard;
            return null;
        }

        /// <summary>
        /// 깃발 병력 옮기기 반영 (R-195, 세이브가 저장된 뒤): 그 장수 군단의 집 묶음 인원을 total로 — 진형 칸에 다시 나눈다 (Army.Layout, 파견 때와 같은 배치). 수비 판 + 1.
        /// 바뀐 것이 없으면 false.
        /// </summary>
        public static bool SetTroops(DefinitionSet defs, TerritoryOwner flag, string generalId, long total)
        {
            var dc = CorpsOn(flag, generalId);
            var (uid, _, n) = UnitOn(flag, generalId);
            if (dc == null || uid == null || total < 1 || total == n) return false;
            var order = new List<string>();
            var first = new Dictionary<string, DefenseUnit>();
            var sums = new Dictionary<string, long>();
            var types = new Dictionary<string, string>();
            foreach (var du in dc.Units)
            {
                var u = ReadUnit(du);
                if (u?.UnitId == null) continue;
                if (!first.ContainsKey(u.UnitId)) { first[u.UnitId] = du; sums[u.UnitId] = 0; types[u.UnitId] = u.TroopType; order.Add(u.UnitId); }
                sums[u.UnitId] += u.Troops;
            }
            sums[uid] = total;
            var picks = new List<(string unitId, string troopType, long troops)>();
            foreach (var id in order) picks.Add((id, types[id], sums[id]));
            var units = new List<DefenseUnit>();
            foreach (var st in Army.Layout(defs, picks))
            {
                var t = first[st.UnitId];
                var u = ReadUnit(t);
                u.Troops = st.Troops;
                units.Add(new DefenseUnit { Slot = st.Slot, UnitJson = OnlineJson.Write(u), Armor = t.Armor, Horse = t.Horse });
            }
            if (units.Count == 0) return false;
            dc.Units = units;
            flag.Defense.Version++;
            return true;
        }

        /// <summary>
        /// 한 묶음의 행동 flag.troops (R-195): 서버 검사(Check)는 같은 깃발 군단의 앞 행동을 이어서 보고, 세이브가 저장된 뒤 Apply로 깃발마다 옮긴 인원을 반영한다.
        /// 참고 서버 · 기기 안 가짜 서버가 같이 쓴다.
        /// </summary>
        public sealed class TroopMoves
        {
            private readonly Dictionary<string, Dictionary<string, (long delta, long after, string unitId)>> _byFlag = new Dictionary<string, Dictionary<string, (long, long, string)>>(StringComparer.Ordinal);

            /// <summary>옮긴 깃발 키들.</summary>
            public IEnumerable<string> Flags => new List<string>(_byFlag.Keys);

            /// <summary>그 행동을 받을 수 있으면 기록하고 true.</summary>
            public bool Check(TerritoryDefs territory, DefinitionSet defs, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId, PlayerAction a, long now)
            {
                if (a?.FlagKey == null || a.GeneralId == null) return false;
                _byFlag.TryGetValue(a.FlagKey, out var gens);
                long? before = gens != null && gens.TryGetValue(a.GeneralId, out var prev) ? prev.after : (long?)null;
                if (CheckTroops(territory, defs, owners, accountId, a.FlagKey, a.GeneralId, a.UnitId, a.Count, before, now, out long after) != null) return false;
                if (gens == null) _byFlag[a.FlagKey] = gens = new Dictionary<string, (long, long, string)>(StringComparer.Ordinal);
                long sum = gens.TryGetValue(a.GeneralId, out var p) ? p.delta : 0;
                gens[a.GeneralId] = (sum + a.Count, after, a.UnitId);
                return true;
            }

            /// <summary>
            /// 그 깃발에 옮긴 인원을 반영 (지금 깃발 인원 + 옮긴 합, 1명 아래로는 안 내려감). 바뀌면 true.
            /// 검사(Check)와 반영 사이에 깃발 주인이 바뀌었으면 반영하지 않는다 — 남의 수비가 채워지지 않게 (2026-12-06 검토 7-9).
            /// </summary>
            public bool Apply(DefinitionSet defs, IDictionary<string, TerritoryOwner> owners, string flagKey, string accountId)
            {
                if (!_byFlag.TryGetValue(flagKey ?? "", out var gens) || !owners.TryGetValue(flagKey, out var flag) || flag == null) return false;
                if (flag.OwnerAccountId != accountId) return false;
                bool changed = false;
                foreach (var kv in gens)
                {
                    long n = UnitOn(flag, kv.Key).now;
                    changed |= SetTroops(defs, flag, kv.Key, Math.Max(1, n + kv.Value.delta));
                }
                return changed;
            }

            /// <summary>검사(Check)와 반영 사이에 그 깃발이 사라졌거나 주인이 바뀌었는가 — 그러면 반영할 수 없다 (2026-12-06 검토 7-9).</summary>
            public static bool Lost(IReadOnlyDictionary<string, TerritoryOwner> owners, string flagKey, string accountId) =>
                flagKey == null || owners == null || !owners.TryGetValue(flagKey, out var flag) || flag == null || flag.OwnerAccountId != accountId;

            /// <summary>
            /// 반영하지 못한 깃발의 옮기기를 세이브에서 되돌린다 (검토 7-9): 그 깃발로 보낸 병사(장수마다 합이 +)를 집 묶음에 돌려준다. 바뀌면 true.
            /// 깃발에서 데려온 병사(합이 −)는 그대로 둔다 — 이미 집 부대에 배치돼 있을 수 있어 다시 빼지 않는다.
            /// </summary>
            public bool GiveBack(CampaignState state, string flagKey)
            {
                if (state == null || !_byFlag.TryGetValue(flagKey ?? "", out var gens)) return false;
                bool changed = false;
                foreach (var kv in gens)
                {
                    var home = state.FindUnit(kv.Value.unitId);
                    if (home == null || kv.Value.delta <= 0) continue;
                    home.Troops += kv.Value.delta;
                    changed = true;
                }
                return changed;
            }
        }

        /// <summary>
        /// 깃발을 빼앗은 공격 장수의 수비 (R-195): 그 장수 군단 스냅샷을 만들고 병사가 집을 떠난다 (공격자 세이브에서 뺌).
        /// 공격자 세이브를 저장하기 전에 부르고, 만든 수비를 AfterSiege(garrison)에 넘긴다. 못 만들면 null (세이브는 그대로).
        /// </summary>
        public static TerritoryDefense CaptureGarrison(DefinitionSet defs, CampaignState attacker, string generalId)
        {
            var d = TerritoryDefenses.SnapshotGeneral(defs, attacker, generalId, out _);
            if (d == null) return null;
            LeaveHome(attacker, new TerritoryOwner { Defense = d }, new List<string> { generalId });
            return d;
        }

        private static UnitState ReadUnit(DefenseUnit du)
        {
            try { return RetiredTroops.Current(OnlineJson.Read<UnitState>(du?.UnitJson)); } catch (Exception) { return null; }
        }

        /// <summary>수비 사본의 장수마다 진형 (R-191): 사본 장수 JSON의 장수 id로 찾음.</summary>
        private static void SetFormations(TerritoryDefense defense, Dictionary<string, string> formations)
        {
            foreach (var dc in defense?.Corps ?? new List<DefenseCorps>())
            {
                GeneralState g = null;
                try { g = OnlineJson.Read<GeneralState>(dc.GeneralJson); } catch (Exception) { }
                if (g?.GeneralId != null && formations.TryGetValue(g.GeneralId, out var f)) dc.Formation = f;
            }
        }

        private static DefenseBoard Trim(DefenseBoard b, List<string> generals)
        {
            if (b == null) return null;
            var n = new DefenseBoard { Traps = new List<BoardTrap>(b.Traps ?? new List<BoardTrap>()), AmbushPoints = new List<BoardPoint>(b.AmbushPoints ?? new List<BoardPoint>()) };
            foreach (var p in b.Places ?? new List<Game.Battle.Model.Crowd.CrowdBoardPlace>()) if (generals.Contains(p.GeneralId)) n.Places.Add(p);
            n.Commander = b.Commander != null && generals.Contains(b.Commander) ? b.Commander : null; // 총대장을 회수하면 첫 장수로 (R-192)
            return n;
        }

        /// <summary>
        /// 수비판 저장 (R-167): 내 깃발이고 공격받는 중이 아니어야. 자리는 그 깃발 장수만 · 3 × 3 칸 · 칸 겹치지 않음 · 아는 자세,
        /// 함정은 boardTrapsMax개까지 · pit · slow, 자리는 0 ~ 200칸. 매복 지점(R-188)은 boardAmbushMax개까지 · 같은 자리 범위,
        /// 자리의 매복 지점 번호는 0 ~ 지점 수이고 지점 하나에 한 부대. 되면 수비 판 + 1 (진행 중이던 공격은 다시 준비).
        /// 총대장 (R-192): board.Commander = 그 깃발 장수 또는 null(첫 장수).
        /// 맵 바꾸기 (R-187): req.MapId가 지금과 다르면 아는 맵 · 바꾼 지 mapChangeHours 지남이어야 하고, 함정 · 매복 지점 · 매복은 지워진다 (새 맵에 안 맞음).
        /// 진형 바꾸기 (R-191): req.Formations = 그 깃발 장수 → 주인이 쓸 수 있는 진형(knows, null이면 진형 데이터만 봄)이어야, 수비 사본의 그 장수 진형만 바꿈.
        /// Board 없이 Formations만 오면 판은 그대로.
        /// </summary>
        public static PlantResponse SetBoard(TerritoryDefs territory, string accountId, Dictionary<string, TerritoryOwner> owners, FlagBoardRequest req, long now,
            Func<string, bool> knows = null)
        {
            var fd = territory?.Flags;
            if (fd == null) return new PlantResponse { Ok = false, Reason = PlantReasons.NoFlags };
            if (req?.FlagKey == null || !owners.TryGetValue(req.FlagKey, out var flag) || !FlagDefs.IsFlagKey(req.FlagKey)) return new PlantResponse { Ok = false, Reason = PlantReasons.NoFlag };
            if (flag.OwnerAccountId != accountId) return new PlantResponse { Ok = false, Reason = PlantReasons.NotMine };
            if (SiegeActive(fd, flag, now)) return new PlantResponse { Ok = false, Reason = PlantReasons.UnderSiege };
            var on = GeneralsOf(flag);
            // 진형 바꾸기 (R-191)
            if (req.Formations != null)
                foreach (var kv in req.Formations)
                    if (kv.Key == null || !on.Contains(kv.Key) || string.IsNullOrEmpty(kv.Value) || (knows != null && !knows(kv.Value)))
                        return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
            if (req.Board == null && req.Formations != null)
            {
                if (flag.Defense == null) return new PlantResponse { Ok = false, Reason = PlantReasons.NoFlag };
                SetFormations(flag.Defense, req.Formations);
                flag.Defense.Version++;
                flag.Defense.RegisteredAtUnixSeconds = now;
                return new PlantResponse { Ok = true, Reason = PlantReasons.Ok, Flag = flag };
            }
            var b = req.Board ?? new DefenseBoard();
            var cells = new HashSet<int>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in b.Places ?? new List<Game.Battle.Model.Crowd.CrowdBoardPlace>())
            {
                if (p == null || !on.Contains(p.GeneralId) || !seen.Add(p.GeneralId) || p.Row < 0 || p.Row > 2 || p.Col < 0 || p.Col > 2
                    || !Game.Battle.Model.Crowd.CrowdStances.IsKnown(p.Stance) || !cells.Add(p.Row * 3 + p.Col))
                    return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
            }
            var traps = b.Traps ?? new List<BoardTrap>();
            if (traps.Count > fd.BoardTrapsMax) return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
            var lo = Game.Foundation.Math.Fix.Zero; var hi = Game.Foundation.Math.Fix.FromInt(200);
            foreach (var t in traps)
                if (t == null || (t.Kind != Game.Battle.Model.Crowd.CrowdTrapKinds.Pit && t.Kind != Game.Battle.Model.Crowd.CrowdTrapKinds.Slow) || t.X < lo || t.Y < lo || t.X > hi || t.Y > hi)
                    return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
            // 매복 지점 (R-188)
            var points = b.AmbushPoints ?? new List<BoardPoint>();
            if (points.Count > fd.BoardAmbushMax) return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
            if (b.Commander != null && !on.Contains(b.Commander)) return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard }; // 총대장 = 그 깃발 장수 (R-192)
            foreach (var pt in points)
                if (pt == null || pt.X < lo || pt.Y < lo || pt.X > hi || pt.Y > hi) return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
            var taken = new HashSet<int>();
            foreach (var p in b.Places ?? new List<Game.Battle.Model.Crowd.CrowdBoardPlace>())
                if (p.AmbushPoint < 0 || p.AmbushPoint > points.Count || (p.AmbushPoint > 0 && !taken.Add(p.AmbushPoint)))
                    return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
            // 맵 바꾸기 (R-187)
            string map = CrowdSorties.MapOf(fd, flag);
            bool newMap = req.MapId != null && req.MapId != map;
            if (newMap)
            {
                if (!fd.IsMap(req.MapId)) return new PlantResponse { Ok = false, Reason = PlantReasons.BadBoard };
                if (flag.MapChangedAtUnixSeconds > 0 && now < flag.MapChangedAtUnixSeconds + fd.MapChangeSeconds) return new PlantResponse { Ok = false, Reason = PlantReasons.MapCooldown };
            }
            if (flag.Defense == null) return new PlantResponse { Ok = false, Reason = PlantReasons.NoFlag };
            var places = new List<Game.Battle.Model.Crowd.CrowdBoardPlace>();
            foreach (var p in b.Places ?? new List<Game.Battle.Model.Crowd.CrowdBoardPlace>())
                places.Add(new Game.Battle.Model.Crowd.CrowdBoardPlace { GeneralId = p.GeneralId, Row = p.Row, Col = p.Col, Stance = p.Stance, Ambush = !newMap && p.Ambush, AmbushPoint = newMap ? 0 : p.AmbushPoint });
            flag.Defense.Board = new DefenseBoard { Places = places, Traps = newMap ? new List<BoardTrap>() : new List<BoardTrap>(traps), AmbushPoints = newMap ? new List<BoardPoint>() : new List<BoardPoint>(points), Commander = b.Commander };
            if (newMap) { flag.MapId = req.MapId; flag.MapChangedAtUnixSeconds = now; }
            if (req.Formations != null) SetFormations(flag.Defense, req.Formations);
            flag.Defense.Version++;
            flag.Defense.RegisteredAtUnixSeconds = now;
            return new PlantResponse { Ok = true, Reason = PlantReasons.Ok, Flag = flag };
        }

        /// <summary>
        /// 개발 · 마스터 적 깃발 (R-169, 2026-12-06 사용자 "내 깃발 주위에 1개씩"): 부른 계정의 깃발마다 그 원과 겹치는 자리에 시험용 주인(bot-1 ~ 3)의 깃발 하나
        /// (이미 그 깃발과 겹친 bot 깃발이 있으면 건너뜀). 반지름 = 그 깃발 반지름, 가운데 = 내 깃발에서 반지름만큼 (8방향 중 빈 칸).
        /// 수비 = 그 깃발 장수들의 사본 (안 되면 군단 장수 중 수비를 만들 수 있는 첫 장수), 맵 = 평원 · 숲길(함정 수비판) · 고개 차례.
        /// 내 깃발이 없으면 예전처럼 center 둘레 세 곳. 놓은 깃발들을 돌려준다.
        /// </summary>
        public static List<TerritoryOwner> DevSeed(TerritoryDefs territory, DefinitionSet defs, CampaignState state, IDictionary<string, TerritoryOwner> owners, string accountId, GeoPoint center, long now)
        {
            var made = new List<TerritoryOwner>();
            var fd = territory?.Flags;
            if (fd == null || state == null) return made;
            var bots = new (string who, string map, bool board)[] { ("bot-1", "crowd_plain", false), ("bot-2", "crowd_forest", true), ("bot-3", "crowd_pass", false) };
            var mine = new List<TerritoryOwner>();
            if (accountId != null)
                foreach (var o in owners.Values)
                    if (o != null && FlagDefs.IsFlagKey(o.RegionId) && o.OwnerAccountId == accountId) mine.Add(o);
            mine.Sort((x, y) => string.CompareOrdinal(x.RegionId, y.RegionId));
            if (mine.Count == 0)
            {
                // 내 깃발이 없으면 center 둘레 세 곳 (예전 방식)
                var spots = new (long dLat, long dLon, long radius)[] { (6000, 2000, 2000), (-9000, 7000, 3000), (15000, -12000, 1000) };
                for (int i = 0; i < spots.Length; i++)
                {
                    var cell = fd.CellOf(new GeoPoint(center.LatE6 + spots[i].dLat, center.LonE6 + spots[i].dLon));
                    var o = Bot(fd, defs, state, owners, cell, bots[i], spots[i].radius, null, now);
                    if (o != null) made.Add(o);
                }
                return made;
            }
            // 8방향 (동 · 북 · 서 · 남 · 사이), 거리 = 반지름 (원이 겹침)
            var dirs = new (int x, int y)[] { (10, 0), (0, 10), (-10, 0), (0, -10), (7, 7), (-7, 7), (-7, -7), (7, -7) };
            int n = 0;
            foreach (var m in mine)
            {
                if (!FlagDefs.TryParseKey(m.RegionId, out var at)) continue;
                long r = System.Math.Max(1, m.RadiusM);
                bool has = false;
                foreach (var o in owners.Values)
                    if (o != null && o.OwnerAccountId != null && o.OwnerAccountId.StartsWith("bot-", StringComparison.Ordinal) && FlagDefs.TryParseKey(o.RegionId, out var oc)
                        && fd.Within(at, oc, r + System.Math.Max(1, o.RadiusM))) { has = true; break; }
                if (has) continue;
                foreach (var d in dirs)
                {
                    long dyM = r * d.y / 10, dxM = r * d.x / 10;
                    var cell = fd.CellOf(new GeoPoint(at.LatE6 + dyM * GeoPoint.Scale / fd.MetersPerDegreeLat, at.LonE6 + dxM * GeoPoint.Scale / fd.MetersPerDegreeLon));
                    if (owners.ContainsKey(FlagDefs.KeyOf(cell))) continue;
                    var o = Bot(fd, defs, state, owners, cell, bots[n % bots.Length], r, TerritoryFlags.GeneralsOf(m), now);
                    if (o != null) { made.Add(o); n++; }
                    break;
                }
            }
            return made;
        }

        /// <summary>시험용 주인의 깃발 하나 (DevSeed). 칸이 차 있거나 수비를 못 만들면 null.</summary>
        private static TerritoryOwner Bot(FlagDefs fd, DefinitionSet defs, CampaignState state, IDictionary<string, TerritoryOwner> owners, GeoPoint cell,
            (string who, string map, bool board) bot, long radius, List<string> prefer, long now)
        {
            string key = FlagDefs.KeyOf(cell);
            if (owners.ContainsKey(key)) return null;
            // 수비: 그 깃발 장수들 → 안 되면 군단 장수 하나씩 (병종 없는 장수 · "나"만 있는 1군단에서도 되게, 2026-12-06 "적 깃발 놓기가 안 됨")
            TerritoryDefense d = null;
            var gids = new List<string>();
            if (prefer != null && prefer.Count > 0) { d = TerritoryDefenses.SnapshotGenerals(defs, state, prefer, out _); if (d != null) gids.AddRange(prefer); }
            var keys = new List<string> { null };
            keys.AddRange(state.CompositionPresets.Keys);
            if (d == null)
                foreach (var key2 in keys)
                {
                    var list = state.CompositionsFor(key2);
                    if (list == null) continue;
                    foreach (var c in list)
                    {
                        if (c?.GeneralId == null) continue;
                        d = TerritoryDefenses.SnapshotGeneral(defs, state, c.GeneralId, out _);
                        if (d != null) { gids.Add(c.GeneralId); break; }
                    }
                    if (d != null) break;
                }
            if (d == null || d.Corps == null || d.Corps.Count == 0 || gids.Count == 0) return null;
            d.Version = 1; d.RegisteredAtUnixSeconds = now; d.OwnerAccountId = bot.who;
            if (bot.board)
                d.Board = new DefenseBoard
                {
                    Places = { new Game.Battle.Model.Crowd.CrowdBoardPlace { GeneralId = gids[0], Row = 0, Col = 1, Stance = Game.Battle.Model.Crowd.CrowdStances.Guard } },
                    Traps = { new BoardTrap { Kind = Game.Battle.Model.Crowd.CrowdTrapKinds.Pit, X = Game.Foundation.Math.Fix.FromInt(30), Y = Game.Foundation.Math.Fix.FromInt(62) },
                              new BoardTrap { Kind = Game.Battle.Model.Crowd.CrowdTrapKinds.Slow, X = Game.Foundation.Math.Fix.FromInt(22), Y = Game.Foundation.Math.Fix.FromInt(66) } },
                };
            var o = new TerritoryOwner
            {
                RegionId = key, OwnerAccountId = bot.who, GeneralId = gids[0], GeneralIds = gids, RadiusM = radius, Defense = d,
                SinceUnixSeconds = now, CollectedUnixSeconds = now, MapId = fd.IsMap(bot.map) ? bot.map : fd.DefaultMap, OwnerRank = state.LordLevel,
            };
            owners[key] = o;
            return o;
        }

        /// <summary>깃발에 나간 장수들 (예전 깃발은 GeneralId 하나).</summary>
        public static List<string> GeneralsOf(TerritoryOwner o)
        {
            if (o?.GeneralIds != null && o.GeneralIds.Count > 0) return new List<string>(o.GeneralIds);
            return o?.GeneralId != null ? new List<string> { o.GeneralId } : new List<string>();
        }

        /// <summary>그 계정의 깃발에 나가 있는 장수 모두 (용병 등록 검사 R-110 등).</summary>
        public static HashSet<string> GeneralsOnFlags(IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (owners == null || accountId == null) return set;
            foreach (var o in owners.Values)
                if (o != null && FlagDefs.IsFlagKey(o.RegionId) && o.OwnerAccountId == accountId)
                    foreach (var g in GeneralsOf(o)) set.Add(g);
            return set;
        }

        /// <summary>
        /// 내 깃발에 나가 있는 병사 (집 병종 묶음 id → 인원, R-195): 집을 떠난 군단(FromHome)만 센다 — 예전 사본 군단은 집 병력이 줄지 않았다.
        /// 병력 화면이 "깃발 N"으로 보여 준다 (2026-12-09 사용자: 파견한 병종이 집에 0명으로만 보여 사라진 줄 알았음).
        /// </summary>
        public static Dictionary<string, long> TroopsOnFlags(IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId)
        {
            var sums = new Dictionary<string, long>(StringComparer.Ordinal);
            if (owners == null || accountId == null) return sums;
            foreach (var o in owners.Values)
            {
                if (o == null || !FlagDefs.IsFlagKey(o.RegionId) || o.OwnerAccountId != accountId) continue;
                foreach (var dc in o.Defense?.Corps ?? new List<DefenseCorps>())
                {
                    if (!dc.FromHome) continue;
                    foreach (var du in dc.Units ?? new List<DefenseUnit>())
                    {
                        var u = ReadUnit(du);
                        if (u?.UnitId == null || u.Troops <= 0) continue;
                        sums[u.UnitId] = (sums.TryGetValue(u.UnitId, out long n) ? n : 0) + u.Troops;
                    }
                }
            }
            return sums;
        }

        /// <summary>꽂기 요청의 장수들 (겹친 것 빼고 차례대로, 없으면 GeneralId 하나).</summary>
        public static List<string> RequestGenerals(PlantRequest req)
        {
            var list = new List<string>();
            if (req?.GeneralIds != null) foreach (var id in req.GeneralIds) if (!string.IsNullOrEmpty(id) && !list.Contains(id)) list.Add(id);
            if (list.Count == 0 && !string.IsNullOrEmpty(req?.GeneralId)) list.Add(req.GeneralId);
            return list;
        }

        /// <summary>그 계정 계급의 깃발 원 반지름 (m).</summary>
        public static long RadiusOf(DefinitionSet defs, CampaignState state) => defs.Campaign.RankFor(state?.LordLevel ?? 1).FlagRadiusM;

        /// <summary>꽂기 검사 결과.</summary>
        public sealed class PlantCheck
        {
            public string Reason { get; set; }
            /// <summary>꽂을 칸의 깃발 키 (Ok일 때).</summary>
            public string FlagKey { get; set; }
            /// <summary>siege · protected일 때 공격 대상 깃발 키.</summary>
            public string AttackKey { get; set; }
            public long RadiusM { get; set; }
            public bool Ok => Reason == PlantReasons.Ok;
        }

        /// <summary>
        /// 꽂기 검사 (R-96 · R-172). 순서: 위치 → 장수(있음 · 출전 가능 · 다른 깃발에 없음 · 기본 편성에 군단이 있음)
        /// → 같은 칸(내 · 연합 깃발이 이미 있으면 occupied) → 공격(R-172: 그 칸이 **내 깃발 원과 남의 원이 겹친 곳**이면 가장 가까운 남의 깃발과 공성전,
        /// 보호 중이면 protected — 내 위치는 보지 않는다) → 꽂기 범위(내 위치에서 반지름 안, 아니면 outOfRange) → 강 · 호수 위면 water (R-173) → 남의 깃발이 있는 칸이면 occupied → 꽂기.
        /// 내 원과 겹치지 않는 남의 원 안은 공격이 아니라 그냥 꽂힌다 (원은 겹쳐도 됨) — 꽂고 나면 그 원과 겹친 곳을 칠 수 있다.
        /// </summary>
        /// <param name="allianceOf">계정 → 연합 id (없으면 null).</param>
        /// <param name="master">마스터 계정 (R-180, 2026-12-03 사용자): 꽂기 범위(내 위치에서 반지름 안)를 보지 않는다. 다른 검사는 그대로.</param>
        public static PlantCheck Check(TerritoryDefs territory, DefinitionSet defs, CampaignState state, string accountId, Func<string, string> allianceOf,
            IReadOnlyDictionary<string, TerritoryOwner> owners, PlantRequest req, long now, bool master = false)
        {
            var fd = territory?.Flags;
            if (fd == null) return new PlantCheck { Reason = PlantReasons.NoFlags };
            long radius = RadiusOf(defs, state);
            if (req == null || !GeoPoint.TryParse(req.Location, out var here)) return new PlantCheck { Reason = PlantReasons.BadLocation, RadiusM = radius };
            var target = here;
            if (!string.IsNullOrEmpty(req.Target) && !GeoPoint.TryParse(req.Target, out target)) return new PlantCheck { Reason = PlantReasons.BadLocation, RadiusM = radius };
            var cell = fd.CellOf(target);

            var gids = RequestGenerals(req);
            string why = CheckGenerals(state, accountId, owners, gids);
            if (why != null) return new PlantCheck { Reason = why, RadiusM = radius };

            string key = FlagDefs.KeyOf(cell);
            string myAlliance = allianceOf?.Invoke(accountId);
            bool Friendly(string owner) => owner == accountId || (myAlliance != null && allianceOf?.Invoke(owner) == myAlliance);
            if (owners.TryGetValue(key, out var same) && Friendly(same.OwnerAccountId)) return new PlantCheck { Reason = PlantReasons.Occupied, RadiusM = radius };

            // 내 깃발 원과 남의 원이 겹친 곳 → 가장 가까운 남의 깃발과 공성전 (같은 거리면 키 순서, R-172)
            bool inMine = InMyCircle(fd, owners, accountId, cell);
            TerritoryOwner nearest = null;
            long best = long.MaxValue;
            foreach (var o in owners.Values)
            {
                if (!FlagDefs.TryParseKey(o.RegionId, out var oc) || Friendly(o.OwnerAccountId)) continue;
                long d = fd.DistanceSquaredM(cell, oc);
                if (d > o.RadiusM * o.RadiusM) continue;
                if (d < best || (d == best && string.CompareOrdinal(o.RegionId, nearest.RegionId) < 0)) { best = d; nearest = o; }
            }
            if (nearest != null && inMine)
                return new PlantCheck { Reason = nearest.ProtectedUntilUnixSeconds > now ? PlantReasons.Protected : PlantReasons.Siege, AttackKey = nearest.RegionId, RadiusM = radius };
            // 그냥 꽂기: 내 위치에서 반지름 안 · 남의 깃발이 서 있는 칸은 아님
            if (!master && !fd.Within(here, cell, radius)) return new PlantCheck { Reason = PlantReasons.OutOfRange, RadiusM = radius }; // 마스터는 범위 밖도 (R-180)
            if (fd.IsWater(cell)) return new PlantCheck { Reason = PlantReasons.Water, RadiusM = radius }; // 강 · 호수 위 (R-173)
            if (owners.ContainsKey(key)) return new PlantCheck { Reason = PlantReasons.Occupied, RadiusM = radius };
            return new PlantCheck { Reason = PlantReasons.Ok, FlagKey = key, RadiusM = radius };
        }

        /// <summary>그 칸이 내 깃발 원 하나 안에 있나 (R-172 공격 자리).</summary>
        public static bool InMyCircle(FlagDefs fd, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId, GeoPoint cell)
        {
            if (fd == null || owners == null) return false;
            foreach (var o in owners.Values)
                if (o.OwnerAccountId == accountId && FlagDefs.TryParseKey(o.RegionId, out var c) && fd.DistanceSquaredM(cell, c) <= o.RadiusM * o.RadiusM) return true;
            return false;
        }

        /// <summary>그 깃발의 원이 내 깃발 원 하나와 겹치나 (중심 거리 &lt; 두 반지름의 합, R-172).</summary>
        public static bool OverlapsMine(FlagDefs fd, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId, TerritoryOwner target)
        {
            return target != null && FlagDefs.TryParseKey(target.RegionId, out var tc) && OverlapsMine(fd, owners, accountId, tc, target.RadiusM);
        }

        /// <summary>그 자리 · 반지름의 원이 내 깃발 원 하나와 겹치나 (떠돌이 부대도 같은 규칙, R-218).</summary>
        public static bool OverlapsMine(FlagDefs fd, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId, Game.Foundation.Geo.GeoPoint tc, long radiusM)
        {
            if (fd == null || owners == null) return false;
            foreach (var o in owners.Values)
            {
                if (o.OwnerAccountId != accountId || !FlagDefs.TryParseKey(o.RegionId, out var c)) continue;
                long sum = o.RadiusM + radiusM;
                if (fd.DistanceSquaredM(tc, c) < sum * sum) return true;
            }
            return false;
        }

        /// <summary>장수 1명 이상 (R-109): 모두 있고 · 출전 가능 · 다른 내 깃발에 없고 · 기본 편성에 군단이 있어야. 되면 null, 아니면 까닭.</summary>
        private static string CheckGenerals(CampaignState state, string accountId, IReadOnlyDictionary<string, TerritoryOwner> owners, List<string> gids)
        {
            if (gids.Count == 0) return PlantReasons.NoGeneral;
            foreach (var gid in gids)
            {
                var g = state?.FindGeneral(gid);
                if (g == null) return PlantReasons.NoGeneral;
                if (!GeneralStatus.CanDeploy(g.Status)) return PlantReasons.GeneralBusy;
                foreach (var o in owners.Values)
                    if (FlagDefs.IsFlagKey(o.RegionId) && o.OwnerAccountId == accountId && GeneralsOf(o).Contains(gid)) return PlantReasons.GeneralBusy;
                if (CorpsOf(state, gid) == null) return PlantReasons.NotInFormation;
            }
            return null;
        }

        /// <summary>
        /// 추가 파견 (R-115, 2026-11-16 사용자): 내 깃발에 장수를 더 보낸다. 장수 검사는 꽂기와 같고(R-109), 위치는 보지 않는다 (회수처럼).
        /// 공격받는 중(공성전 기록이 있음)이면 거절. 수비 = 원래 군단 그대로 + 새 장수 군단 스냅샷 (판 + 1), 새 장수 병사는 집을 떠난다 (R-195, state가 바뀜). 추가 파견 뒤 회수 = 장수 바꾸기.
        /// </summary>
        public static PlantResponse Reinforce(TerritoryDefs territory, DefinitionSet defs, CampaignState state, string accountId,
            Dictionary<string, TerritoryOwner> owners, PlantRequest req, long now)
        {
            if (territory?.Flags == null) return new PlantResponse { Ok = false, Reason = PlantReasons.NoFlags };
            if (req?.FlagKey == null || !FlagDefs.IsFlagKey(req.FlagKey) || !owners.TryGetValue(req.FlagKey, out var flag)) return new PlantResponse { Ok = false, Reason = PlantReasons.NoFlag };
            if (flag.OwnerAccountId != accountId) return new PlantResponse { Ok = false, Reason = PlantReasons.NotMine };
            if (SiegeActive(territory.Flags, flag, now)) return new PlantResponse { Ok = false, Reason = PlantReasons.UnderSiege };
            var add = RequestGenerals(req);
            string why = CheckGenerals(state, accountId, owners, add);
            if (why != null) return new PlantResponse { Ok = false, Reason = why };
            var all = GeneralsOf(flag);
            all.AddRange(add);
            var d = TerritoryDefenses.SnapshotGenerals(defs, state, add, out _);
            if (d == null) return new PlantResponse { Ok = false, Reason = PlantReasons.NotInFormation };
            // 원래 장수 군단은 그대로 (R-195: 다시 찍지 않음 — 그 병사는 이미 집에 없다), 새 장수 군단만 뒤에
            if (flag.Defense?.Corps != null) d.Corps.InsertRange(0, flag.Defense.Corps);
            d.Version = (flag.Defense?.Version ?? 0) + 1;
            d.RegisteredAtUnixSeconds = now;
            d.OwnerAccountId = accountId;
            d.Board = flag.Defense?.Board; // 수비판은 그대로 (R-167)
            flag.Defense = d;
            flag.GeneralIds = all;
            flag.GeneralId = all[0];
            FlagRecords.Station(flag, add, now);
            LeaveHome(state, flag, add);
            return new PlantResponse { Ok = true, Reason = PlantReasons.Ok, Flag = flag };
        }

        /// <summary>공성전에서 깃발에 남을 공격 장수: 제출 편성의 첫 군단 장수, 없으면 기본 편성의 첫 군단.</summary>
        public static string AttackerGeneral(BattleSubmission s, CampaignState state)
        {
            // 용병(내 장수가 아님)은 깃발에 남지 않는다 — 내 장수 가운데 첫째 (R-211)
            if (s?.Compositions != null)
                foreach (var c in s.Compositions) if (!string.IsNullOrEmpty(c?.GeneralId) && (state == null || state.FindGeneral(c.GeneralId) != null)) return c.GeneralId;
            if (s?.Compositions != null && s.Compositions.Count > 0) return null; // 용병만 나갔으면 남을 내 장수가 없다 (집에 있던 장수를 보내지 않음)
            var comps = state?.CompositionsFor(null);
            return comps != null && comps.Count > 0 ? comps[0].GeneralId : null;
        }

        /// <summary>
        /// 그 장수가 이끄는 군단 (1군단부터 모든 군단에서, R-175). 어느 군단에도 없으면 그 장수 부대로 만든 군단 (R-178, 2026-12-02 사용자:
        /// 미편성 장수도 깃발에 보냄 — 장수 = 부대 1:1), 부대도 없으면(병종 없음 · 0명) null.
        /// </summary>
        public static Game.Campaign.Roster.CorpsComposition CorpsOf(CampaignState state, string generalId)
        {
            var c = state?.FindCorps(generalId);
            if (c != null) return c;
            var u = Game.Campaign.Roster.GeneralUnits.Of(state, generalId);
            if (u?.UnitId == null || u.Troops <= 0) return null;
            var own = new Game.Campaign.Roster.CorpsComposition { GeneralId = generalId, Formation = u.Formation };
            own.Picks.Add(new Game.Campaign.Roster.TroopPick { UnitId = u.UnitId, Troops = u.Troops });
            return own;
        }

        /// <summary>
        /// 출진 편성에 깃발에 나간 장수가 있으면 까닭 (R-175: 파견 중인 부대는 군단 판에 남지만 출진에서는 빠진다). 기기 · 서버 같은 검사.
        /// 깃발전 출진은 편성을 꼭 달고 온다 (기기 CrowdSorties.SubmissionOf): 편성이 없으면 거절 — 전에는 검사를 건너뛰고
        /// 서버가 세이브의 기본 편성 (깃발에 나간 장수 포함)으로 출진시켰다 (2026-12-06 검토 7-7).
        /// </summary>
        public static string SortieOnFlag(BattleSubmission s, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId)
        {
            if (s?.Compositions == null) return Why.Of("sortie.noFormation");
            if (owners == null) return null;
            var on = GeneralsOnFlags(owners, accountId);
            foreach (var c in s.Compositions) if (c != null && on.Contains(c.GeneralId)) return Why.Of("sortie.onFlag");
            return null;
        }

        /// <summary>
        /// 꽂기 (R-96): 검사를 통과하면 그 칸에 깃발 (수비 = 그 장수 군단의 스냅샷, R-48 방식). 되면 깃발, 아니면 null과 까닭.
        /// 병사는 집을 떠난다 (R-195): state의 병종 묶음 · 장수 부대가 바뀌므로 부른 쪽(서버)이 그 세이브를 저장한다.
        /// </summary>
        /// <param name="master">마스터 계정이면 꽂기 범위를 보지 않음 (R-180).</param>
        /// <param name="trusted">마스터 계정: 범위는 보더라도([위치 무시] 끔) 가짜 위치 앱 · 이동 속도는 보지 않음 (2026-12-30 사용자).</param>
        public static PlantResponse Plant(TerritoryDefs territory, DefinitionSet defs, CampaignState state, string accountId, Func<string, string> allianceOf,
            Dictionary<string, TerritoryOwner> owners, PlantRequest req, long now, bool master = false, bool trusted = false)
        {
            if (!string.IsNullOrEmpty(req?.FlagKey)) return Reinforce(territory, defs, state, accountId, owners, req, now); // 추가 파견 (R-115)
            var check = Check(territory, defs, state, accountId, allianceOf, owners, req, now, master);
            if (!check.Ok) return new PlantResponse { Ok = false, Reason = check.Reason, AttackKey = check.AttackKey };
            // 위치 조작 검사는 마스터를 뺀다 (R-199 · R-200)
            bool look = !master && !trusted;
            if (look && req.MockLocation) return new PlantResponse { Ok = false, Reason = PlantReasons.MockLocation };
            // 다른 검사를 다 통과한 뒤에만 이동 속도 (R-199): 어차피 안 되는 꽂기로 의심 기록이 쌓이지 않게
            if (look && GeoPoint.TryParse(req.Location, out var from) && Travel.Check(territory.Flags, owners, accountId, from, now).TooFast)
                return new PlantResponse { Ok = false, Reason = PlantReasons.TooFast };
            var gids = RequestGenerals(req);
            var defense = TerritoryDefenses.SnapshotGenerals(defs, state, gids, out _);
            if (defense == null) return new PlantResponse { Ok = false, Reason = PlantReasons.NotInFormation };
            defense.Version = 1;
            defense.RegisteredAtUnixSeconds = now;
            defense.OwnerAccountId = accountId;
            var flag = new TerritoryOwner
            {
                RegionId = check.FlagKey, OwnerAccountId = accountId, SinceUnixSeconds = now, CollectedUnixSeconds = now,
                GeneralId = gids[0], GeneralIds = gids, RadiusM = check.RadiusM, Defense = defense,
                MapId = territory.Flags.IsMap(req.MapId) ? req.MapId : territory.Flags.DefaultMap, // 깃발전 전장 (R-168)
                OwnerRank = state?.LordLevel ?? 0,
                PlantedUnixSeconds = look ? now : 0, // 마스터는 그 자리에 없을 수 있다 (R-180 · R-199)
            };
            FlagRecords.Station(flag, gids, now);
            CopyLosses(owners, accountId, flag);
            owners[check.FlagKey] = flag;
            LeaveHome(state, flag, gids);
            return new PlantResponse { Ok = true, Reason = PlantReasons.Ok, Flag = flag };
        }

        /// <summary>
        /// 장수 회수 (R-109): 내 깃발에서 고른 장수들을 돌려받는다 (null · 빈 목록 = 모두). 남은 장수가 있으면 수비 = 남은 장수 군단 그대로(판 + 1),
        /// 모두 회수하면 깃발을 거둔다 — 쌓인 수입을 우편으로 보내고 장부에서 지운다. 회수한 군단의 남은 병사는 집으로 (R-195, state가 바뀜).
        /// </summary>
        public static RecallResponse Recall(TerritoryDefs territory, DefinitionSet defs, CampaignState state, string accountId, Dictionary<string, TerritoryOwner> owners,
            RecallRequest req, long now, Action<string, Mail> sendMail, List<FlagDeed> deeds = null)
        {
            if (req?.FlagKey == null || !FlagDefs.IsFlagKey(req.FlagKey) || !owners.TryGetValue(req.FlagKey, out var flag)) return new RecallResponse { Ok = false, Reason = RecallReasons.NoFlag };
            if (flag.OwnerAccountId != accountId) return new RecallResponse { Ok = false, Reason = RecallReasons.NotMine };
            // 공성전 준비 · 전투 중에는 회수하지 못한다 (추가 파견 · 수비판 · 병력 옮기기와 같게): 예전에는 회수만 검사가 없어, 수비자가 준비 중에 거두면 공격자의 전투가 거절됐다 (2026-12-06 검토 7-8)
            if (territory?.Flags != null && SiegeActive(territory.Flags, flag, now)) return new RecallResponse { Ok = false, Reason = RecallReasons.UnderSiege };
            var on = GeneralsOf(flag);
            var take = req.GeneralIds == null || req.GeneralIds.Count == 0 ? new List<string>(on) : new List<string>(req.GeneralIds);
            foreach (var id in take) if (!on.Contains(id)) return new RecallResponse { Ok = false, Reason = RecallReasons.NotOnFlag };
            var left = on.FindAll(id => !take.Contains(id));
            foreach (var dc in flag.Defense?.Corps ?? new List<DefenseCorps>())
                if (take.Contains(ReadGeneral(dc)?.GeneralId ?? "")) ComeHome(defs, state, dc);
            FlagRecords.Left(deeds, flag, take, now); // 지킨 시간 (R-217)
            if (left.Count == 0)
                return new RecallResponse { Ok = true, Reason = RecallReasons.Ok, Flag = null, Mail = TerritoryLedger.Release(territory, owners, req.FlagKey, now, sendMail) };
            var d = flag.Defense;
            if (d?.Corps != null)
            {
                d.Corps = d.Corps.FindAll(dc => left.Contains(ReadGeneral(dc)?.GeneralId ?? ""));
                d.Version++;
                d.RegisteredAtUnixSeconds = now;
                d.Board = Trim(d.Board, left);
            }
            flag.GeneralIds = left;
            flag.GeneralId = left[0];
            return new RecallResponse { Ok = true, Reason = RecallReasons.Ok, Flag = flag };
        }

        /// <summary>
        /// 공성전 출진 검사 (기기 · 서버 같은 코드, R-97 · R-172): 깃발이 있고, 내 깃발이 아니고, 보호 중이 아니며, **그 깃발 원이 내 깃발 원 하나와 겹친다**
        /// (내 위치는 보지 않는다, 2026-11-29 사용자). 되면 null, 아니면 까닭. 장부를 모르는 기기(출진 준비)는 owners = null — 깃발 키만 본다 (서버가 다시 본다).
        /// </summary>
        /// <param name="allianceOf">계정 → 연합 id (없으면 null). 같은 연합원의 깃발은 못 친다 (R-214). null = 보지 않음.</param>
        public static string CheckSiege(TerritoryDefs territory, DefinitionSet defs, CampaignState state, string accountId, IReadOnlyDictionary<string, TerritoryOwner> owners,
            string flagKey, long now, Func<string, string> allianceOf = null)
        {
            var fd = territory?.Flags;
            if (fd == null || !FlagDefs.TryParseKey(flagKey, out var cell)) return Why.Of("siege.noFlag", flagKey);
            if (owners != null)
            {
                if (!owners.TryGetValue(flagKey, out var o)) return Why.Of("siege.noFlag", flagKey);
                if (o.OwnerAccountId == accountId) return Why.Of("siege.mine");
                string mine = allianceOf?.Invoke(accountId);
                if (mine != null && mine == allianceOf(o.OwnerAccountId)) return Why.Of("siege.ally");
                if (o.ProtectedUntilUnixSeconds > now) return Why.Of("siege.protected");
                if (!OverlapsMine(fd, owners, accountId, o)) return Why.Of("siege.noOverlap");
                // 오프라인 수비 보호 (R-168): 주인이 오늘 깃발을 dailyLossCap개 잃었으면 그날은 그만 · 계급 차가 rankGapMax를 넘으면 못 침
                if (fd.DailyLossCap > 0 && o.LossDay == DayOf(defs, now) && o.LossCount >= fd.DailyLossCap) return Why.Of("siege.lossCap");
                if (fd.RankGapMax > 0 && o.OwnerRank > 0 && (state?.LordLevel ?? 1) - o.OwnerRank > fd.RankGapMax) return Why.Of("siege.rankGap");
            }
            return null;
        }

        /// <summary>
        /// 공성전 준비 시작 (territory-v2.md 2.3, R-113): <see cref="CheckSiege"/>를 지나면 서버 시각으로 준비 시작을 기록하고 수비자에게 알림 우편.
        /// 다른 공격자가 준비 · 공격 시간 안이면 busy. 같은 공격자가 다시 부르면 기록 그대로 (알림 다시 안 보냄).
        /// </summary>
        /// <summary>
        /// 공성전이 지금 살아 있나 (준비 + 공격 시간 안). 기록은 전투가 서버에 반영될 때만 지워지므로, 거절 · 그만둔 공격은 기록만 남는다 —
        /// 시간이 지난 기록은 없는 것으로 본다 (2026-12-06 사용자: 오래전 공격한 적 깃발 아래 "공격받는 중"이 계속 떴음).
        /// </summary>
        public static bool SiegeActive(FlagDefs fd, TerritoryOwner o, long now) =>
            o?.SiegeAttackerId != null && (fd == null || now <= o.SiegeStartedAtUnixSeconds + fd.SiegePrepSeconds + fd.SiegeWindowSeconds);

        public static SiegeResponse StartSiege(TerritoryDefs territory, DefinitionSet defs, CampaignState state, string accountId, Dictionary<string, TerritoryOwner> owners,
            SiegeRequest req, long now, Action<string, Mail> sendMail, Func<string, string> allianceOf = null)
        {
            string err = CheckSiege(territory, defs, state, accountId, owners, req?.FlagKey, now, allianceOf);
            if (err != null) return new SiegeResponse { Reason = SiegeReasons.BadTarget, Message = err };
            var fd = territory.Flags;
            var o = owners[req.FlagKey];
            bool active = SiegeActive(fd, o, now);
            if (active && o.SiegeAttackerId != accountId) return new SiegeResponse { Reason = SiegeReasons.Busy };
            if (!active)
            {
                o.SiegeAttackerId = accountId;
                o.SiegeStartedAtUnixSeconds = now;
                sendMail?.Invoke(o.OwnerAccountId, new Mail { Kind = MailKinds.SiegeAlert, RegionId = o.RegionId, FromAccountId = accountId, CreatedAtUnixSeconds = now });
            }
            long starts = o.SiegeStartedAtUnixSeconds + fd.SiegePrepSeconds;
            return new SiegeResponse { Ok = true, Reason = SiegeReasons.Ok, StartsAtUnixSeconds = starts, ExpiresAtUnixSeconds = starts + fd.SiegeWindowSeconds };
        }

        /// <summary>
        /// 공성전 제출 시 준비 검사 (서버, R-113): 준비가 없으면(siegePrepSeconds 0) 통과. 아니면 내가 준비했고, 준비 시간이 지났고, 낼 시간 안이어야 한다. 되면 null, 아니면 까닭.
        /// </summary>
        public static string CheckSiegeReady(TerritoryDefs territory, IReadOnlyDictionary<string, TerritoryOwner> owners, string flagKey, string accountId, long now)
        {
            var fd = territory?.Flags;
            if (fd == null || fd.SiegePrepSeconds <= 0) return null;
            if (owners == null || !owners.TryGetValue(flagKey ?? "", out var o) || o.SiegeAttackerId != accountId) return Why.Of("siege.notReady");
            if (now < o.SiegeStartedAtUnixSeconds + fd.SiegePrepSeconds) return Why.Of("siege.preparing");
            if (now > o.SiegeStartedAtUnixSeconds + fd.SiegePrepSeconds + fd.SiegeWindowSeconds) return Why.Of("siege.expired");
            return null;
        }

        /// <summary>준비 중 공격 취소 (R-113): 내가 준비 중이고 아직 준비 시간 안이면 기록을 지우고 true. 수비자의 알림은 takeAlert로 지운다.</summary>
        public static bool CancelSiege(TerritoryDefs territory, Dictionary<string, TerritoryOwner> owners, string flagKey, string accountId, long now, Action<string, string> takeAlert)
        {
            var fd = territory?.Flags;
            if (fd == null || owners == null || !owners.TryGetValue(flagKey ?? "", out var o) || o.SiegeAttackerId == null || o.SiegeAttackerId != accountId) return false;
            if (now >= o.SiegeStartedAtUnixSeconds + fd.SiegePrepSeconds && fd.SiegePrepSeconds > 0) return false; // 준비가 끝나면 취소 없음 (공성전 진행)
            EndSiege(o, takeAlert);
            return true;
        }

        /// <summary>공성전 기록을 지우고 수비자 알림을 거둔다.</summary>
        public static void EndSiege(TerritoryOwner o, Action<string, string> takeAlert)
        {
            if (o == null || o.SiegeAttackerId == null) return;
            takeAlert?.Invoke(o.OwnerAccountId, o.RegionId);
            o.SiegeAttackerId = null;
            o.SiegeStartedAtUnixSeconds = 0;
        }

        /// <summary>
        /// 공성전이 끝난 뒤 (R-97): 어느 쪽이 이기든 그 자리는 보호 시간 동안 다시 공격받지 않는다.
        /// 공격자가 이기면 징수하지 않은 창고는 공격자에게 우편으로 가고 (R-216), 그 자리에 공격자의 깃발 (장수 = 공격 군단 첫 장수, 수비 = 그 장수 군단 스냅샷, 반지름 = 공격자 계급).
        /// </summary>
        public static void AfterSiege(TerritoryDefs territory, DefinitionSet defs, Dictionary<string, TerritoryOwner> owners, string flagKey, bool attackerWon,
            string attackerId, CampaignState attackerState, string attackerGeneralId, long at, Action<string, Mail> sendMail, Action<string, string> takeAlert = null, bool remove = false,
            Dictionary<string, long> defenseLeft = null, TerritoryDefense garrison = null, List<FlagDeed> deeds = null)
        {
            if (territory?.Flags == null || !owners.TryGetValue(flagKey ?? "", out var old)) return;
            FlagRecords.Defended(deeds, old, !attackerWon, at); // 수비 전적 · 잃음 · 지킨 시간 (R-217)
            EndSiege(old, takeAlert); // 준비 기록 · 수비자 알림 정리 (R-113)
            long until = at + territory.Flags.ProtectSeconds;
            if (!attackerWon) { old.ProtectedUntilUnixSeconds = until; ApplyLosses(old, defenseLeft); return; } // 수비 손실 반영 (R-193)
            string loser = old.OwnerAccountId;
            string mapId = old.MapId;
            if (remove)
            {
                // 깃발 없애기 (R-163): 깃발은 장부에서 사라지고, 창고는 뺏기와 같이 이긴 사람 것 (R-216)
                TerritoryLedger.Loot(territory, old, attackerId, at, sendMail);
                owners.Remove(flagKey);
                NoteLoss(defs, owners, loser, at);
                return;
            }
            TerritoryLedger.Capture(territory, owners, flagKey, attackerId, at, sendMail);
            var flag = owners[flagKey];
            flag.MapId = mapId;
            flag.OwnerRank = attackerState?.LordLevel ?? 0;
            NoteLoss(defs, owners, loser, at);
            CopyLosses(owners, attackerId, flag);
            flag.GeneralId = attackerGeneralId;
            flag.GeneralIds = attackerGeneralId == null ? null : new List<string> { attackerGeneralId };
            if (attackerGeneralId != null) FlagRecords.Station(flag, flag.GeneralIds, at);
            FlagRecords.Took(deeds, attackerId, attackerGeneralId);
            flag.RadiusM = RadiusOf(defs, attackerState);
            flag.ProtectedUntilUnixSeconds = until;
            // 수비 = 공격 장수 군단 (R-195: 서버가 세이브 저장 전에 CaptureGarrison으로 만들고 병사를 집에서 뺌). 없으면 예전처럼 사본
            var d = garrison ?? TerritoryDefenses.SnapshotGeneral(defs, attackerState, attackerGeneralId, out _);
            if (d != null) { d.Version = 1; d.RegisteredAtUnixSeconds = at; d.OwnerAccountId = attackerId; }
            flag.Defense = d;
        }
    }
}
