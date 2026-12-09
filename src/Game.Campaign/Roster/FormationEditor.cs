using System.Collections.Generic;
using Game.Campaign.Troops;
using Game.Data.Defs;

namespace Game.Campaign.Roster
{
    /// <summary>
    /// 부대 편성 편집 (formation.md 4장): 저장된 편성의 사본을 고치고, 검사(R-5)를 통과할 때만 저장한다.
    /// 상황(전장 유형)을 주면 그 상황별 편성을 고친다. 아직 없으면 기본 편성을 복사해 시작하고, 저장하면 생긴다 (R-35).
    /// 화면은 이 객체만 부른다 (규칙은 <see cref="CorpsValidator"/>가 판정).
    /// </summary>
    public sealed class FormationEditor
    {
        /// <summary>군단 역할 (battle.md 4.3.2: 전군 진군 때 선봉은 앞장, 측면은 돌아들고, 후위는 뒤에서 따른다).</summary>
        public static readonly IReadOnlyList<string> Roles = new[] { "vanguard", "flank", "rear" };

        private readonly DefinitionSet _defs;
        private CampaignState _state;

        public List<CorpsComposition> Draft { get; } = new List<CorpsComposition>();
        /// <summary>고치는 상황 id (null = 기본 편성).</summary>
        public string Situation { get; }
        /// <summary>그 상황의 편성이 저장되어 있는지 (기본 편성은 항상 true).</summary>
        public bool HasPreset => _state.HasArmy(Situation);

        public FormationEditor(DefinitionSet defs, CampaignState state, string situation = null)
        {
            _defs = defs;
            _state = state;
            Situation = situation;
            foreach (var c in Saved()) Draft.Add(Copy(c));
        }

        /// <summary>지금 저장된 편성 (상황별 편성이 없으면 기본 편성).</summary>
        private List<CorpsComposition> Saved() => _state.CompositionsFor(Situation);

        /// <summary>계급의 출진 군단 수 (army-v2.md 2장).</summary>
        public int MaxCorps => Army.Rank(_defs, _state).Corps;
        /// <summary>계급의 군단당 병종 칸 수.</summary>
        public int MaxPicks => Army.Rank(_defs, _state).Slots;

        /// <summary>지금 사본의 문제 (없으면 저장 가능).</summary>
        public List<string> Errors() => CorpsValidator.Validate(_defs, _state, Draft, board: true); // 판 저장 = 출전 불가 · 병력 0도 둠 (R-190)

        /// <summary>문제가 없으면 저장된 편성을 사본으로 바꾸고 true.</summary>
        public bool Apply()
        {
            RefreshFromUnits(); // [부대]에서 바꾼 것이 사본에 늦게 남지 않게 (R-174)
            if (Errors().Count > 0 || Draft.Count == 0) return false;
            var saved = new List<CorpsComposition>();
            foreach (var c in Draft) saved.Add(Copy(c));
            if (Situation == null) _state.Compositions = saved;
            else _state.CompositionPresets[Situation] = saved;
            return true;
        }

        /// <summary>상황별 편성을 지운다 (그 상황은 다시 기본 편성을 쓴다). 기본 편성은 지울 수 없다.</summary>
        public bool RemovePreset()
        {
            if (Situation == null) return false;
            return _state.CompositionPresets.Remove(Situation);
        }

        /// <summary>저장할 것이 있는지: 고쳤거나, 상황별 편성이 아직 없는데 새로 만들려는 경우.</summary>
        public bool Changed() => !HasPreset || Edited();

        /// <summary>사본이 저장된 편성과 다른가 (상황별 편성이 아직 없다는 것만으로는 아니다).</summary>
        public bool Edited()
        {
            var saved = Saved();
            if (Draft.Count != saved.Count) return true;
            for (int i = 0; i < Draft.Count; i++) if (!Same(Draft[i], saved[i])) return true;
            return false;
        }

        /// <summary>
        /// 상태가 통째로 바뀜 (서버 답으로 세이브를 바꿀 때): 고치던 사본은 그대로 새 상태 위에 두고, 고치지 않았으면 새 상태의 편성으로 다시 읽는다.
        /// 예전에는 편집기를 버려, 앞선 행동의 서버 답이 편성을 고치는 도중에 오면 고치던 것이 말없이 사라졌다 (2026-12-06 검토 7-33).
        /// 그 사이 없어진 장수 · 부대는 저장할 때의 검사(Errors)가 알린다.
        /// </summary>
        public void Rebase(CampaignState state)
        {
            bool edited = Edited();
            _state = state;
            if (edited) return;
            Draft.Clear();
            foreach (var c in Saved()) Draft.Add(Copy(c));
        }

        // ---- 군단 ----

        /// <summary>군단 추가: 아직 편성되지 않은 출전 가능 장수 중 첫 번째, 진형은 배운 첫 진형. 자리가 없거나 장수가 없으면 null.</summary>
        public CorpsComposition AddCorps()
        {
            if (Draft.Count >= MaxCorps) return null;
            var free = FreeGenerals();
            if (free.Count == 0 || FormationAccess.Known(_defs, _state).Count == 0) return null;
            var c = new CorpsComposition { GeneralId = free[0], Formation = FormationAccess.Known(_defs, _state)[0], Role = Roles[Draft.Count % Roles.Count] };
            FromUnit(c);
            Draft.Add(c);
            return c;
        }

        /// <summary>그 장수로 군단 추가 (군단 편성 판에 장수를 놓을 때). 자리가 없거나 이미 편성된 장수·출전 불가면 null.</summary>
        public CorpsComposition AddCorps(string generalId)
        {
            if (Draft.Count >= MaxCorps || !FreeGenerals().Contains(generalId) || FormationAccess.Known(_defs, _state).Count == 0) return null;
            var c = new CorpsComposition { GeneralId = generalId, Formation = FormationAccess.Known(_defs, _state)[0], Role = Roles[Draft.Count % Roles.Count] };
            FromUnit(c);
            Draft.Add(c);
            return c;
        }

        /// <summary>장수 부대(R-174)가 있으면 군단의 병종 · 인원 · 진형을 그대로 (군단 판은 자리 · 총대장만 정한다).</summary>
        private void FromUnit(CorpsComposition c)
        {
            var u = GeneralUnits.Of(_state, c.GeneralId);
            if (u == null) return;
            if (u.Formation != null && FormationAccess.Known(_defs, _state).Contains(u.Formation)) c.Formation = u.Formation;
            if (u.UnitId != null && u.Troops > 0 && _state.FindUnit(u.UnitId) != null) { c.Picks.Clear(); c.Picks.Add(new TroopPick { UnitId = u.UnitId, Troops = u.Troops }); }
        }

        public void RemoveCorps(int index)
        {
            if (index >= 0 && index < Draft.Count) Draft.RemoveAt(index);
        }

        /// <summary>장수 바꾸기: 다른 군단에 있던 장수면 서로 맞바꾼다.</summary>
        public void SetGeneral(int index, string generalId)
        {
            var c = Draft[index];
            CorpsComposition swapped = null;
            foreach (var other in Draft)
                if (other != c && other.GeneralId == generalId) { other.GeneralId = c.GeneralId; swapped = other; }
            c.GeneralId = generalId;
            // 장수와 부대는 1:1 (R-174, 2026-12-01 사용자 "장수만 바뀌고 병력은 그대로"): 바뀐 군단들은 그 장수 부대로
            FollowUnit(c);
            if (swapped != null) FollowUnit(swapped);
        }

        /// <summary>그 장수 부대가 있나 (병종 · 인원 1 이상).</summary>
        public bool HasUnit(string generalId)
        {
            var u = GeneralUnits.Of(_state, generalId);
            return u?.UnitId != null && u.Troops > 0 && _state.FindUnit(u.UnitId) != null;
        }

        /// <summary>군단의 병종 칸을 그 장수 부대로 바꾼다 (부대가 없으면 칸을 비움). 고용 칸이 있으면 진형만.</summary>
        private void FollowUnit(CorpsComposition c)
        {
            var u = GeneralUnits.Of(_state, c.GeneralId);
            if (u?.Formation != null && FormationAccess.Known(_defs, _state).Contains(u.Formation)) c.Formation = u.Formation;
            if (c.Picks.Exists(p => p.Hired)) return;
            c.Picks.Clear();
            if (HasUnit(c.GeneralId)) c.Picks.Add(new TroopPick { UnitId = u.UnitId, Troops = u.Troops });
        }

        public void SetFormation(int index, string formationId) => Draft[index].Formation = formationId;

        /// <summary>군단을 포진판 자리에 놓는다 (다른 군단이 있으면 서로 맞바꾼다). 역할은 줄에서 (앞 선봉 · 가운데 측면 · 뒤 후위).</summary>
        public void SetBoard(int index, int row, int col)
        {
            var c = Draft[index];
            foreach (var other in Draft)
                if (other != c && other.BoardRow == row && other.BoardCol == col) { other.BoardRow = c.BoardRow; other.BoardCol = c.BoardCol; other.Role = Army.RoleOf(other); }
            c.BoardRow = row;
            c.BoardCol = col;
            c.Role = Army.RoleOf(c);
        }

        /// <summary>총대장 ★ 정하기 (하나만).</summary>
        public void SetCommander(int index)
        {
            for (int i = 0; i < Draft.Count; i++) Draft[i].Commander = i == index;
        }

        /// <summary>자동 편성 (<see cref="Army.AutoFill"/>): 남은 병력을 열린 군단·칸에.</summary>
        public void AutoFill()
        {
            var gens = new List<string>();
            foreach (var g in _state.Generals) if (GeneralStatus.CanDeploy(g.Status)) gens.Add(g.GeneralId);
            Army.AutoFill(_defs, _state, Draft, id =>
            {
                var g = _state.FindGeneral(id);
                return g == null ? 0 : TroopCapCalculator.Cap(_defs.Balance, CorpsValidator.EffectiveStat(_defs, g, "leadership"));
            }, gens, FormationAccess.Known(_defs, _state).Count > 0 ? FormationAccess.Known(_defs, _state)[0] : null);
            RefreshFromUnits(); // 장수 부대가 정해진 장수는 그 부대로 (R-174)
        }

        /// <summary>사본의 군단마다 장수 부대(R-174, 정한 장수만)의 병종 · 인원 · 진형을 다시 읽는다. 고용 칸이 있는 군단은 진형만.</summary>
        public void RefreshFromUnits()
        {
            foreach (var c in Draft)
            {
                if (_state.GeneralUnits == null || !_state.GeneralUnits.TryGetValue(c.GeneralId, out var u) || u == null) continue;
                if (c.Picks.Exists(p => p.Hired)) { if (u.Formation != null && FormationAccess.Known(_defs, _state).Contains(u.Formation)) c.Formation = u.Formation; continue; }
                FromUnit(c);
            }
        }

        /// <summary>
        /// 군단 하나만 자동 편성 (07 카드별 [자동], 2026-11-15): 고용 칸은 두고 그 군단의 병종 칸을 비운 뒤, 다른 군단이 쓰고 남은 병력이 많은 병종부터
        /// 계급의 칸 수 · 그 군단 한도까지 채운다. 장수 · 진형 · 자리는 그대로.
        /// </summary>
        public void AutoFillCorps(int index)
        {
            if (index < 0 || index >= Draft.Count) return;
            var c = Draft[index];
            c.Picks.RemoveAll(p => !p.Hired);
            long room = Cap(index) - Troops(index);
            int slots = Army.Rank(_defs, _state).Slots - c.Picks.Count;
            var left = new Dictionary<string, long>();
            foreach (var u in _state.Units) left[u.UnitId] = System.Math.Max(0, u.Troops - UsedElsewhere(index, u.UnitId));
            for (int k = 0; k < slots && room > 0; k++)
            {
                string best = null;
                foreach (var kv in left)
                    if (kv.Value > 0 && !c.Picks.Exists(p => p.UnitId == kv.Key) && (best == null || kv.Value > left[best] || (kv.Value == left[best] && string.CompareOrdinal(kv.Key, best) < 0))) best = kv.Key;
                if (best == null) break;
                long n = System.Math.Min(left[best], room);
                c.Picks.Add(new TroopPick { UnitId = best, Troops = n });
                left[best] -= n;
                room -= n;
            }
        }

        /// <summary>이 편성(사본)을 다른 상황(null = 기본)의 저장된 편성으로 복사한다. 검사를 통과해야 한다.</summary>
        public bool CopyTo(string situation)
        {
            if (situation == Situation || Errors().Count > 0) return false;
            var copy = new List<CorpsComposition>();
            foreach (var c in Draft) copy.Add(Copy(c));
            if (situation == null) _state.Compositions = copy;
            else _state.CompositionPresets[situation] = copy;
            return true;
        }
        public void SetRole(int index, string role) => Draft[index].Role = role;

        /// <summary>
        /// 병종 칸 정하기 (army-v2.md 4장): 그 군단의 그 병종 인원을 troops로 (0 이하면 칸을 뺀다). 칸 수가 모자라면 false.
        /// 다른 군단의 같은 병종 인원은 그대로 (합이 묶음 병력을 넘으면 검사 R-5가 막는다).
        /// </summary>
        public bool SetPick(int index, string unitId, long troops)
        {
            var c = Draft[index];
            var pick = c.Picks.Find(p => p.UnitId == unitId);
            if (troops <= 0) { if (pick != null) c.Picks.Remove(pick); return true; }
            if (pick == null)
            {
                if (Army.OwnPicks(c) >= MaxPicks) return false;
                c.Picks.Add(new TroopPick { UnitId = unitId, Troops = troops });
            }
            else pick.Troops = troops;
            return true;
        }

        /// <summary>
        /// 군단의 병종 정하기 (R-159, 한 군단 = 병종 하나): 내 병종 칸을 그 병종 troops명으로 바꾼다 (다른 병종이던 칸은 뺌). 0 이하면 칸을 비운다.
        /// 고용 부대 칸이 있으면 바꾸지 않는다 (false). 합이 묶음 병력 · 통솔 한도를 넘으면 검사 R-5가 막는다.
        /// </summary>
        public bool SetTroop(int index, string unitId, long troops)
        {
            if (index < 0 || index >= Draft.Count) return false;
            var c = Draft[index];
            if (c.Picks.Exists(p => p.Hired)) return false;
            c.Picks.Clear();
            if (troops > 0) c.Picks.Add(new TroopPick { UnitId = unitId, Troops = troops });
            return true;
        }

        /// <summary>그 병종을 다른 군단들이 이미 쓰는 인원 (index 군단 빼고).</summary>
        public long UsedElsewhere(int index, string unitId)
        {
            long n = 0;
            for (int i = 0; i < Draft.Count; i++)
                if (i != index) foreach (var p in Draft[i].Picks) if (p.UnitId == unitId) n += p.Troops;
            return n;
        }

        // ---- 표시용 ----

        public long Troops(int index)
        {
            long total = 0;
            foreach (var p in Draft[index].Picks) total += p.Troops;
            return total;
        }

        public long Cap(int index)
        {
            var g = _state.FindGeneral(Draft[index].GeneralId);
            return g == null ? 0 : TroopCapCalculator.Cap(_defs.Balance, CorpsValidator.EffectiveStat(_defs, g, "leadership"));
        }

        /// <summary>어느 군단에도 없는 출전 가능 장수.</summary>
        public List<string> FreeGenerals()
        {
            var list = new List<string>();
            foreach (var g in _state.Generals)
            {
                if (!GeneralStatus.CanDeploy(g.Status)) continue;
                bool used = false;
                foreach (var c in Draft) if (c.GeneralId == g.GeneralId) { used = true; break; }
                if (!used) list.Add(g.GeneralId);
            }
            return list;
        }

        /// <summary>그 병종을 쓰는 첫 군단 번호 (없으면 -1).</summary>
        public int CorpsOf(string unitId)
        {
            for (int i = 0; i < Draft.Count; i++)
                foreach (var p in Draft[i].Picks) if (p.UnitId == unitId) return i;
            return -1;
        }

        public static CorpsComposition Copy(CorpsComposition c)
        {
            var copy = new CorpsComposition { GeneralId = c.GeneralId, Formation = c.Formation, Role = c.Role, BoardRow = c.BoardRow, BoardCol = c.BoardCol, Commander = c.Commander };
            foreach (var p in c.Picks) copy.Picks.Add(new TroopPick { UnitId = p.UnitId, Troops = p.Troops, Hired = p.Hired });
            return copy;
        }

        private static bool Same(CorpsComposition a, CorpsComposition b)
        {
            if (a.GeneralId != b.GeneralId || a.Formation != b.Formation || a.Role != b.Role || a.Picks.Count != b.Picks.Count
                || a.BoardRow != b.BoardRow || a.BoardCol != b.BoardCol || a.Commander != b.Commander) return false;
            for (int i = 0; i < a.Picks.Count; i++) if (a.Picks[i].UnitId != b.Picks[i].UnitId || a.Picks[i].Troops != b.Picks[i].Troops) return false;
            return true;
        }
    }
}
