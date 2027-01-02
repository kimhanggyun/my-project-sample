using System.Collections.Generic;
using Game.Battle.Model.Geometry;
using Game.Data.Defs;
using Game.Foundation.Math;

namespace Game.Battle.Model.Crowd
{
    /// <summary>스킬 사용 기록 (화면 연출): 쓴 틱 · 부대 · 스킬 · 지점(범위 스킬).</summary>
    public sealed class CrowdSkillEvent
    {
        public int Tick;
        public int Army;
        public string Skill;
        public Vec Point;
        /// <summary>범위 스킬이 실제로 떨어지는 틱 (전조 뒤). 아니면 Tick.</summary>
        public int LandTick;
        /// <summary>간파 = 찾은 매복 부대 + 함정 수, 응급 치료 = 살린 병사 수.</summary>
        public int Count;
    }

    /// <summary>
    /// 샘플전투2 스킬 (R-130, 기존 skills.json의 기본 스킬 다섯을 옮김). 부대마다 쓸 수 있는 횟수 = usesPerBattle, 다시 쓰기까지 skillGapSeconds.
    /// - warCry (돌격 함성): durationSec 동안 공격 +pp%p, 쓸 때 가까이(contactRange) 맞붙은 적 부대 사기 −amount.
    /// - rally (고무): 자기와 allyRadius 안 같은 편 부대 사기 +amount.
    /// - holdTheLine (철벽): durationSec 동안 방어 +defensePp%p (맞는 피해 줄임), 사기 깎임 × (1 + moraleLossPct%).
    /// - forcedMarch (강행군): durationSec 동안 걸음 +movePct%, 끝날 때 사기 endMorale.
    /// - arrowRain (화살비, 궁병만): range 안 지점, telegraphSec 뒤 radius 안 병사(편 상관없이)에게 arrowRainVolleys번 화살 (각 arrowRainChance).
    /// - reveal (간파, R-205): 부대 둘레 radius + 지력 × detectionRadiusPerPoint 안 숨은 적 부대 · 함정이 드러남 (기습 없이). 아무도 없어도 횟수는 쓴다.
    /// - firstAid (응급 치료, R-206): 자기 부대의 아직 돌보지 않은 전사자 pct%를 살린다 (전투 뒤 부상병). firstAidQuietSeconds 동안 맞지 않았을 때만.
    /// 스킬 정의 · 수치는 skills.json 그대로, 샘플전투2에만 있는 값(volleys · chance · 다시 쓰기 간격 · contactRange)은 crowd.json.
    /// </summary>
    public sealed partial class CrowdBattle
    {
        public const string WarCry = "warCry", Rally = "rally", HoldTheLine = "holdTheLine", ForcedMarch = "forcedMarch", ArrowRain = "arrowRain";
        public const string Insight = "reveal", FirstAid = "firstAid";
        /// <summary>샘플전투2가 지금 아는 스킬 (부대에 주는 순서).</summary>
        public static readonly string[] KnownSkills = { WarCry, Rally, HoldTheLine, ForcedMarch, ArrowRain, FireAttack, Rockfall, Insight, FirstAid };
        /// <summary>지점을 고르는 스킬 (화살비 · 화계 · 낙석).</summary>
        public static bool IsAreaSkill(string id) => id == ArrowRain || id == FireAttack || id == Rockfall;

        private IReadOnlyDictionary<string, SkillDef> _skills;
        /// <summary>스킬 사용 기록 (화면 연출, 오래된 것은 지움).</summary>
        public readonly List<CrowdSkillEvent> SkillEvents = new List<CrowdSkillEvent>();
        private readonly List<(int army, Vec point, int landTick, Fix radius)> _pendingRain = new List<(int, Vec, int, Fix)>(); // radius = 쓴 스킬의 반지름

        /// <summary>스킬 데이터를 넣고 부대마다 쓸 수 있는 스킬 · 횟수를 정한다 (궁병 부대만 화살비).</summary>
        public void UseSkillData(IReadOnlyDictionary<string, SkillDef> skills)
        {
            _skills = skills;
            if (skills == null) return;
            foreach (var a in Armies)
            {
                a.SkillUses.Clear();
                foreach (var id in KnownSkills)
                {
                    if (!skills.TryGetValue(id, out var def)) continue;
                    if (id == ArrowRain && !a.Troop.Ranged) continue;
                    if (!MeetsIntellect(a, def)) continue; // 화계 · 낙석 · 간파 · 응급 치료: 지력 조건 (requires)
                    a.SkillUses[id] = def.UsesPerBattle;
                }
            }
        }

        private static bool MeetsIntellect(CrowdArmy a, SkillDef def)
        {
            if (def.Requires == null || a.GeneralInfo == null) return true;
            foreach (var q in def.Requires)
                if (q.Stat == "intellect" && Fix.FromInt(a.GeneralInfo.Intellect) < q.Min) return false;
            return true;
        }

        /// <summary>그 자리 둘레에 우리 편 병사가 있나 (AI 화계).</summary>
        private bool FriendsNear(int team, Vec p, Fix range)
        {
            Fix r2 = range * range;
            foreach (var s in Soldiers) if (s.Alive && s.Team == team && Vec.DistanceSquared(s.Pos, p) <= r2) return true;
            return false;
        }

        public SkillDef SkillDef(string id) => _skills != null && _skills.TryGetValue(id, out var d) ? d : null;

        /// <summary>지금 쓸 수 있나 (횟수 남음 · 명령 받는 부대 · 다시 쓰기 간격 · 범위 스킬은 사거리 안).</summary>
        public bool CanUseSkill(int army, string skill, Vec? point = null) => SkillRefusal(army, skill, point) == null;

        /// <summary>SkillRefusal의 답: 지금 못 씀 (횟수 · 간격 · 부대) · 사거리 밖 · 타지 않는 땅 · 더 낮지 않은 땅.</summary>
        public const string NotReady = "notReady", TooFar = "tooFar", NoFireHere = "noFire", NoRockHere = "noRock";
        /// <summary>응급 치료: 맞고 있는 중 · 살릴 전사자가 없음 (R-206).</summary>
        public const string Fighting = "fighting", NoFallen = "noFallen";

        /// <summary>지금 못 쓰는 까닭 (쓸 수 있으면 null). 화면의 조준선이 까닭을 알려 주는 데도 쓴다.</summary>
        public string SkillRefusal(int army, string skill, Vec? point = null)
        {
            if (IsOver || army < 0 || army >= Armies.Count) return NotReady;
            var a = Armies[army];
            var def = SkillDef(skill);
            if (def == null || !a.Leading || !a.SkillUses.TryGetValue(skill, out var left) || left <= 0) return NotReady;
            if (Tick - a.LastSkillTick < SkillGapTicksFor(a)) return NotReady; // 지력이 높으면 자주 (R-144)
            if (skill == FirstAid)
            {
                if (Tick - a.LastHitTick < SecondsToTicks(Rules.FirstAidQuietSeconds)) return Fighting;
                if (Savable(a) <= 0) return NoFallen;
            }
            if (IsAreaSkill(skill))
            {
                if (point == null) return null; // 지점은 아직 (고르는 중)
                if ((point.Value - a.Centroid()).Length > AreaRange(skill)) return TooFar;
                if (skill == FireAttack && !CanFire(point.Value)) return NoFireHere; // 숲 · 풀만 탐 (R-164)
                if (skill == Rockfall && !CanRock(a, point.Value)) return NoRockHere; // 높은 곳에서 낮은 곳으로만
            }
            return null;
        }

        /// <summary>범위 스킬의 사거리 (칸).</summary>
        public Fix AreaRange(string skill) => SkillDef(skill)?.Range ?? Fix.FromInt(14);

        /// <summary>범위 스킬이 실제로 닿는 반지름 (칸): 화계 · 낙석은 crowd.json 값, 화살비는 스킬 정의의 반지름.</summary>
        public Fix AreaRadius(string skill) => skill == FireAttack ? Rules.FireStartRadius : skill == Rockfall ? Rules.RockRadius : SkillDef(skill)?.Radius ?? Fix.Zero;

        private int SecondsToTicks(Fix sec) => System.Math.Max(1, (int)(sec / Rules.TickSeconds).RoundToLong());

        /// <summary>그 부대의 간파가 닿는 반지름 (칸): radius + 지력 × detectionRadiusPerPoint (R-205).</summary>
        public Fix InsightRadius(CrowdArmy a)
        {
            var def = SkillDef(Insight);
            if (def != null)
                foreach (var e in def.Effects)
                    if (e.Type == "reveal") return e.Fix("radius") + e.Fix("detectionRadiusPerPoint") * (a.GeneralInfo?.Intellect ?? 0);
            return Fix.Zero;
        }

        /// <summary>응급 치료로 지금 살릴 수 있는 병사 수: (전사자 − 이미 돌본 전사자) × pct%, 내림 (R-206).</summary>
        public int Savable(CrowdArmy a)
        {
            var def = SkillDef(FirstAid);
            if (def != null)
                foreach (var e in def.Effects)
                    if (e.Type == "firstAid") return (int)(e.Fix("pct") * System.Math.Max(0, a.FallenCount - a.Tended) / 100).FloorToLong();
            return 0;
        }

        /// <summary>간파: 닿는 거리 안 숨은 적 부대(가운데 기준) · 적 함정을 드러낸다. 드러난 매복은 기습을 못 한다. 찾은 수.</summary>
        private int SpotHidden(CrowdArmy a)
        {
            var me = a.Centroid();
            Fix r = InsightRadius(a), r2 = r * r;
            int found = 0;
            foreach (var o in Armies)
            {
                if (o.Team == a.Team || !o.Hidden || Vec.DistanceSquared(o.Centroid(), me) > r2) continue;
                o.Hidden = false;
                o.SpottedTick = Tick;
                found++;
                Note(Events.EventKinds.HiddenFound, a.Id, o.Key);
            }
            foreach (var t in Traps)
            {
                if (t.Team == a.Team || t.Used || t.Cleared || t.SpottedTick >= 0 || Vec.DistanceSquared(t.Pos, me) > r2) continue;
                t.Revealed = true;
                t.SpottedTick = Tick;
                found++;
            }
            a.InsightTick = Tick;
            return found;
        }

        /// <summary>스킬을 쓴다 (못 쓰면 false). 범위 스킬은 point가 필요.</summary>
        private bool UseSkillCore(int army, string skill, Vec? point)
        {
            if (!CanUseSkill(army, skill, point)) return false;
            if (IsAreaSkill(skill) && point == null) return false;
            var a = Armies[army];
            var def = SkillDef(skill);
            a.SkillUses[skill]--;
            a.LastSkillTick = Tick;
            var ev = new CrowdSkillEvent { Tick = Tick, Army = army, Skill = skill, Point = point ?? a.Centroid(), LandTick = Tick };
            int Ticks(Fix sec) => System.Math.Max(1, (int)(sec / Rules.TickSeconds).RoundToLong());
            foreach (var e in def.Effects)
            {
                switch (e.Type)
                {
                    case "attackBuff":
                        a.AttackBuffPp = e.Fix("pp");
                        a.AttackBuffUntil = Tick + Ticks(e.Fix("durationSec"));
                        break;
                    case "contactMoraleDamage":
                        var me = a.Centroid();
                        Fix reach2 = Rules.SkillContactRange * Rules.SkillContactRange;
                        foreach (var o in Armies)
                            if (o.Team != a.Team && Standing(o) && Vec.DistanceSquared(o.Centroid(), me) <= reach2)
                            {
                                LoseMorale(o, e.Fix("amount"));
                                o.ConfusedUntil = Tick + Ticks(Rules.ConfuseSeconds); // 함성 혼란 (R-152)
                            }
                        break;
                    case "morale":
                        Fix r2 = e.Fix("allyRadius") * e.Fix("allyRadius");
                        var c = a.Centroid();
                        foreach (var o in Armies)
                            if (o.Team == a.Team && !o.Routed && Standing(o) && (o == a || Vec.DistanceSquared(o.Centroid(), c) <= r2))
                            {
                                o.Morale = Fix.Min(Rules.MoraleStart, o.Morale + e.Fix("amount"));
                                o.InspiredUntil = Tick + Ticks(Rules.InspireSeconds); // 사기 충만 (R-152)
                            }
                        break;
                    case "fortify":
                        a.DefenseBuffPp = e.Fix("defensePp");
                        a.MoraleLossPct = e.Fix("moraleLossPct");
                        a.FortifyUntil = Tick + Ticks(e.Fix("durationSec"));
                        break;
                    case "forcedMarch":
                        a.MoveBuffPct = e.Fix("movePct");
                        a.MarchEndMorale = e.Fix("endMorale");
                        a.MarchUntil = Tick + Ticks(e.Fix("durationSec"));
                        break;
                    case "reveal": // 간파 (R-205)
                        ev.Count = SpotHidden(a);
                        break;
                    case "firstAid": // 응급 치료 (R-206)
                        ev.Count = Savable(a);
                        a.Saved += ev.Count;
                        a.Tended = a.FallenCount;
                        break;
                    case "ignite": // 화계 (R-164): 그 둘레 숲 · 풀 칸에 불 (옛 전투의 바람 · 날씨 조건은 보지 않음)
                        Ignite(point.Value, a.Team);
                        break;
                    case "rockfall": // 낙석 (R-164): telegraphSec 뒤 떨어짐
                        ev.LandTick = Tick + Ticks(def.TelegraphSec);
                        _pendingRocks.Add((army, point.Value, ev.LandTick));
                        break;
                    case "areaDamage":
                        ev.LandTick = Tick + Ticks(def.TelegraphSec);
                        _pendingRain.Add((army, point.Value, ev.LandTick, def.Radius));
                        // 하늘을 덮는 화살 (보이기만, 피해는 떨어질 때 한꺼번에)
                        int shown = System.Math.Min(60, a.AliveCount);
                        Fix rad = def.Radius;
                        foreach (var s in a.Soldiers)
                        {
                            if (shown-- <= 0) break;
                            if (!s.Alive || s.IsGeneral) continue;
                            var to = point.Value + new Vec(rad * (_rng.NextFix01() * 2 - Fix.OneValue), rad * (_rng.NextFix01() * 2 - Fix.OneValue));
                            Arrows.Add(new CrowdArrow { ShooterId = s.Id, TargetId = -1, From = s.Pos, To = to, FireTick = Tick, ArriveTick = ev.LandTick, Damage = 0 });
                        }
                        break;
                }
            }
            SkillEvents.Add(ev);
            Note(Events.EventKinds.SkillUsed, army, skill);
            return true;
        }

        /// <summary>매 틱: 화살비가 떨어지고, 끝난 효과를 거두고 (강행군 끝 사기), 오래된 기록을 지운다.</summary>
        private void StepSkills()
        {
            for (int k = 0; k < _pendingRain.Count; k++)
            {
                var (army, point, land, radius) = _pendingRain[k];
                if (land > Tick) continue;
                _pendingRain.RemoveAt(k--);
                var a = Armies[army];
                // 반지름은 쓴 스킬의 것: 예전에는 광역 피해(areaDamage)가 모두 화살비 정의의 반지름을 썼고, 화살비 정의가 없으면 멈췄다 (2026-12-06 검토 7-20c)
                Fix r2 = radius * radius;
                foreach (var s in Soldiers)
                {
                    if (!s.Alive || Vec.DistanceSquared(s.Pos, point) > r2) continue;
                    var tTroop = Armies[s.Army].Troop;
                    for (int v = 0; v < Rules.ArrowRainVolleys; v++)
                        if (_rng.Chance(Rules.ArrowRainChance)) _damage[s.Id] += HitDamage(a.Troop, tTroop);
                    if (s.Team != a.Team) NoteHit(Armies[s.Army], 0);
                }
            }
            foreach (var a in Armies)
            {
                if (a.MarchUntil >= 0 && Tick >= a.MarchUntil)
                {
                    a.MarchUntil = -1;
                    a.MoveBuffPct = Fix.Zero;
                    if (!a.Routed) a.Morale = Fix.Max(Fix.Zero, a.Morale + a.MarchEndMorale);
                }
            }
            if (SkillEvents.Count > 0 && SkillEvents[0].LandTick < Tick - 50) SkillEvents.RemoveAt(0);
        }

        /// <summary>공격 쪽 버프 − 방어 쪽 버프 (%p).</summary>
        private Fix BuffPp(CrowdArmy atk, CrowdArmy def)
        {
            Fix pp = Fix.Zero;
            if (atk.AttackBuffUntil > Tick) pp += atk.AttackBuffPp;
            if (def.FortifyUntil > Tick) pp -= def.DefenseBuffPp;
            return pp;
        }

        /// <summary>걸음 배수 (강행군).</summary>
        private Fix MoveMult(CrowdArmy a) => a.MarchUntil > Tick ? Fix.OneValue + a.MoveBuffPct / 100 : Fix.OneValue;

        /// <summary>사기를 깎는다 (철벽이면 moraleLossPct만큼 덜).</summary>
        private void LoseMorale(CrowdArmy a, Fix amount)
        {
            if (a.FortifyUntil > Tick) amount = amount * (Fix.OneValue + a.MoraleLossPct / 100);
            a.Morale -= amount;
        }

        /// <summary>
        /// AI 간파 (R-205): 깃발전 공격 쪽이 깃발에 간파가 닿을 만큼 다가갔고 같은 편이 아직 아무도 안 썼으면. 숨은 것이 있는지는 보지 않는다 (알 수 없으므로).
        /// </summary>
        private bool AiWantsInsight(CrowdArmy a)
        {
            if (FlagDefender < 0 || a.Team == FlagDefender || !FlagPos.HasValue || !a.SkillUses.ContainsKey(Insight)) return false;
            foreach (var o in Armies) if (o.Team == a.Team && o.InsightTick >= 0) return false;
            return (a.Centroid() - FlagPos.Value).Length <= InsightRadius(a);
        }

        /// <summary>
        /// AI 스킬 (적 전진 · 우리 위임, R-132): 사기가 낮으면 고무, 맞붙기 시작하면 돌격 함성 · 철벽,
        /// 궁병은 가까운 적 부대가 사거리 안이면 그 가운데에 화살비.
        /// </summary>
        private void AiSkills()
        {
            foreach (var a in Armies)
            {
                if (!a.Leading || !AiControls(a)) continue;
                if (a.Morale <= Fix.FromInt(40) && UseSkill(a.Id, Rally)) continue;
                bool engaged = a.LastHitTick >= Tick - 5;
                if (engaged && UseSkill(a.Id, WarCry)) continue;
                if (!engaged && AiWantsInsight(a) && UseSkill(a.Id, Insight)) continue;
                // 응급 치료: 깃발 수비(AI)는 쓰지 않는다 — 수비 손실에는 부상병이 없다
                if (!engaged && a.Team != FlagDefender && Fix.FromInt(a.FallenCount - a.Tended) >= Rules.FirstAidAiLossPct * a.StartCount / 100 && UseSkill(a.Id, FirstAid)) continue;
                if (engaged && a.Morale <= Fix.FromInt(60) && UseSkill(a.Id, HoldTheLine)) continue;
                int tgt = NearestEnemyArmy(a.Id);
                if (tgt >= 0)
                {
                    var at = Armies[tgt].Centroid();
                    // 낙석 · 화계 (R-164): 쓸 수 있는 자리면, 화계는 그 둘레에 우리 병사가 없을 때만 (자기 매복 부대를 태우지 않게)
                    if (a.SkillUses.ContainsKey(Rockfall) && UseSkill(a.Id, Rockfall, at)) continue;
                    if (a.SkillUses.ContainsKey(FireAttack) && !FriendsNear(a.Team, at, Rules.FireStartRadius * 3) && UseSkill(a.Id, FireAttack, at)) continue;
                    if (a.SkillUses.ContainsKey(ArrowRain)) UseSkill(a.Id, ArrowRain, at);
                }
            }
        }
    }
}
