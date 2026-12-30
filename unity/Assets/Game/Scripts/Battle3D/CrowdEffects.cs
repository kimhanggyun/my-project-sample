using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using Game.Foundation.Math;
using UnityEngine;
using Shape = Game.Unity.Battle3D.EffectMesh.Shape;

namespace Game.Unity.Battle3D
{
    /// <summary>범위 스킬 조준 (화면이 채움): 쓰는 부대 · 스킬 · 과녁 자리 · 쓸 수 있는 자리인가.</summary>
    public sealed class SkillAim
    {
        public int Army;
        public string Skill;
        public Vec Point;
        public bool Ok;
    }

    /// <summary>
    /// 전투 효과 (2026-12-30 사용자 시안 6 · 7): 칼 부딪힘 불똥 · 베기 자국, 기병 흙먼지 · 충격 고리 · 날아가는 병사, 화살 꼬리 · 꽂힌 화살,
    /// 화계 불꽃 · 연기 · 그을음, 스킬 조준선. 규칙 상태를 읽기만 하고 바꾸지 않는다. 시간은 전투 시간이라 멈추면 같이 멈춘다.
    /// 한 번에 보이는 수를 정해 두어 큰 전투에서도 그리는 양이 늘지 않는다.
    /// </summary>
    public sealed class CrowdEffects
    {
        private enum Kind { Spark, Puff, Shock }

        private struct Burst
        {
            public Kind Kind;
            public Vector3 At;
            public float Start, Life, Size;
            public int Seed;
        }

        /// <summary>땅에 꽂힐 화살: 닿는 때가 되면 먼지가 일고 잠시 꽂혀 있다.</summary>
        private struct Shaft
        {
            public Vector3 At;
            public Quaternion Turn;
            public float Land;
            public bool Stays;
        }

        private const int MaxBursts = 320, MaxShafts = 240;
        /// <summary>한 틱에 새로 만드는 수 (칼 불똥 · 말 흙먼지 · 충격).</summary>
        private const int SparksPerTick = 10, TrailPerTick = 12, ShocksPerTick = 8;
        private const float SparkSeconds = 0.24f, ShockSeconds = 0.38f, ShaftSeconds = 3.5f, ShaftFade = 0.5f;
        /// <summary>날아간 병사가 떠 있는 시간 · 높이.</summary>
        private const float ThrowSeconds = 0.6f, ThrowHeight = 1.1f;
        /// <summary>이보다 멀면 칼 불똥 · 화살 꼬리는 점보다 작아 그리지 않는다.</summary>
        private const float DetailDistance = 52f;

        private static readonly Color White = EffectMesh.Tint(1f, 1f, 1f), SparkYellow = EffectMesh.Tint(1f, 0.82f, 0.32f);
        private static readonly Color Dust = EffectMesh.Tint(0.88f, 0.80f, 0.64f), Tail = EffectMesh.Tint(1f, 0.96f, 0.86f);
        private static readonly Color FlameOuter = EffectMesh.Tint(0.85f, 0.29f, 0.11f), FlameMid = EffectMesh.Tint(0.96f, 0.60f, 0.15f), FlameInner = EffectMesh.Tint(1f, 0.89f, 0.48f);
        private static readonly Color Smoke = EffectMesh.Tint(0.66f, 0.63f, 0.60f), Scorch = EffectMesh.Tint(0.13f, 0.11f, 0.09f);
        private static readonly Color Ink = EffectMesh.Tint(0.13f, 0.13f, 0.11f), Hanji = EffectMesh.Tint(1f, 0.96f, 0.87f), Warn = EffectMesh.Tint(0.95f, 0.22f, 0.15f);

        private readonly CrowdBattle _battle;
        private readonly CrowdField3D _field;
        private readonly EffectMesh _mesh;
        private readonly float _tickSec;
        private readonly List<Burst> _bursts = new List<Burst>();
        private readonly List<Shaft> _shafts = new List<Shaft>();
        /// <summary>앞 틱에 날던 화살 · 이번 틱 화살 (번갈아 씀). 명령으로 쓴 화살비는 쏜 틱이 이미 지난 틱이라 틱 번호로는 새 화살을 못 가린다.</summary>
        private HashSet<CrowdArrow> _flying = new HashSet<CrowdArrow>(), _flyingNext = new HashSet<CrowdArrow>();
        private readonly Dictionary<int, float> _thrown = new Dictionary<int, float>();

        /// <summary>지금 조준 중인 스킬 (없으면 null).</summary>
        public SkillAim Aim;

        public CrowdEffects(CrowdBattle battle, CrowdField3D field, float width, float depth)
        {
            _battle = battle;
            _field = field;
            _tickSec = (float)battle.Rules.TickSeconds.ToDisplayDouble();
            _mesh = new EffectMesh(new Bounds(new Vector3(width / 2f, 10f, depth / 2f), new Vector3(width + 40f, 80f, depth + 40f)));
        }

        public void Destroy() => _mesh.Destroy();

        // ---------------- 틱마다: 새로 생긴 일 → 효과 ----------------

        /// <summary>마지막으로 본 틱 뒤에 생긴 일을 효과로 바꾼다. 돌려주는 값 = 화면 흔들림.</summary>
        public float OnTick(int seenTick)
        {
            int tick = _battle.Tick, from = Mathf.Max(seenTick, tick - 20); // 이어 하기로 여러 틱을 건너뛰면 밀린 효과는 버린다
            var soldiers = _battle.Soldiers;
            int n = soldiers.Count, sparks = 0, trails = 0, shocks = 0;
            float shake = 0f;
            bool detail = _field.Rig.Distance <= DetailDistance;
            for (int k = 0; k < n; k++)
            {
                int i = (int)((k * 7919L + tick * 97L) % n); // 한도가 있으므로 띄엄띄엄 · 매번 다른 병사부터 (한곳에 몰리지 않게). 7919는 소수라 모두 한 번씩
                var s = soldiers[i];
                var army = _battle.Armies[s.Army];
                if (!s.Alive || _battle.HiddenFrom(army, CrowdBattle.Ally)) continue;
                var p = _field.At(i);
                bool mounted = army.Troop.Mounted && !s.IsGeneral;
                if (mounted && trails < TrailPerTick && (i + tick) % 3 == 0 && _field.SpeedOf(i, _tickSec) > 1.8f && InView(p))
                {
                    trails++;
                    Add(Kind.Puff, p - _field.StepOf(i).normalized * 0.45f, tick, 0.95f, 0.75f, i);
                }
                bool struck = s.LastAttackTick > from && s.LastTargetId >= 0 && !s.HitStructure;
                bool charged = struck && s.ImpactTick == s.LastAttackTick;
                if (!struck) continue;
                var foe = soldiers[s.LastTargetId];
                var q = _field.At(s.LastTargetId);
                if (charged)
                {
                    bool braced = mounted && _battle.Armies[foe.Army].Troop.Polearm && !foe.IsGeneral; // 창에 받아쳐진 돌격은 적이 날아가지 않음
                    if (mounted) shake += 0.03f;
                    if (mounted && !braced && !foe.IsGeneral && (foe.Id + tick) % 3 != 0) _thrown[foe.Id] = s.LastAttackTick * _tickSec;
                    if (shocks < ShocksPerTick && InView(q))
                    {
                        shocks++;
                        if (mounted) Add(Kind.Shock, q, s.LastAttackTick, ShockSeconds, 3.2f, i);
                        for (int d = 0; d < (mounted ? 3 : 1); d++)
                            Add(Kind.Puff, q + Around(i * 7 + d * 3, mounted ? 0.5f : 0.15f), s.LastAttackTick, 0.8f + 0.1f * d, mounted ? 1.3f : 0.6f, i + d);
                    }
                }
                if (!detail || sparks >= SparksPerTick || (q - p).sqrMagnitude > 3.2f) continue; // 멀리 쏜 화살은 칼 불똥이 아님
                var mid = (p + q) * 0.5f + Vector3.up * 0.55f;
                if (!InView(mid)) continue;
                sparks++;
                Add(Kind.Spark, mid, s.LastAttackTick, SparkSeconds, 1f, i * 31 + tick);
                if (i % 3 == 0) Add(Kind.Puff, q, s.LastAttackTick, 0.55f, 0.45f, i);
            }
            _flyingNext.Clear();
            foreach (var a in _battle.Arrows)
                if (!a.IsStone && _flyingNext.Add(a) && !_flying.Contains(a)) AddShaft(a);
            (_flying, _flyingNext) = (_flyingNext, _flying);
            foreach (var (rockTick, at) in _battle.RockEvents)
            {
                if (rockTick <= from) continue;
                // 돌은 떨어지기 시작하고 0.45초 뒤 땅에 닿는다 (CrowdField3D.DrawField)
                var c = _field.ToWorld(at);
                float rad = (float)_battle.Rules.RockRadius.ToDisplayDouble();
                for (int d = 0; d < 9; d++)
                    Add(Kind.Puff, c + Around(d * 5 + 1, rad * (0.25f + 0.08f * d)), rockTick, 1.1f, 2f, d, 0.4f);
                Add(Kind.Shock, c, rockTick, 0.5f, rad * 2.4f, 0, 0.42f);
                shake += 0.12f;
            }
            return shake;
        }

        private void Add(Kind kind, Vector3 at, int tick, float life, float size, int seed, float delay = 0f)
        {
            if (_bursts.Count >= MaxBursts) return;
            _bursts.Add(new Burst { Kind = kind, At = at, Start = tick * _tickSec + delay, Life = life, Size = size, Seed = seed });
        }

        private void AddShaft(CrowdArrow a)
        {
            var to = _field.ToWorld(a.To);
            if (!InView(to)) return;
            if (_shafts.Count >= MaxShafts) _shafts.RemoveRange(0, 40);
            bool rain = a.TargetId < 0;
            _field.ArrowEnds(a, out var start, out var end);
            var fall = end - CrowdField3D.Arc(start, end, 0.97f);
            var turn = fall.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(fall) : Quaternion.Euler(50f, 0f, 0f);
            // 병사를 겨눈 화살은 셋에 하나만 옆 땅에 꽂힌다 (맞은 화살이 땅에도 남으면 이상함), 화살비는 모두
            _shafts.Add(new Shaft { At = to + (rain ? Vector3.zero : Around(a.ShooterId, 0.25f)), Turn = turn, Land = a.ArriveTick * _tickSec, Stays = rain || (a.ShooterId + a.FireTick) % 3 == 0 });
        }

        private static Vector3 Around(int seed, float radius)
        {
            float a = seed * 2.399f;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
        }

        private static float Hash(int seed) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f) * 43758.547f, 1f);

        /// <summary>화면 안 (조금 넉넉히). 밖에서 생긴 효과는 만들지 않는다.</summary>
        private bool InView(Vector3 p)
        {
            var v = _field.Rig.Camera.WorldToViewportPoint(p);
            return v.z > 0f && v.x > -0.06f && v.x < 1.06f && v.y > -0.06f && v.y < 1.06f;
        }

        /// <summary>돌격에 날아가는 병사인가: 떠 있는 높이 · 도는 각도 (공중에서 한 바퀴).</summary>
        public bool Thrown(int soldier, float now, out float lift, out float spin)
        {
            lift = spin = 0f;
            if (!_thrown.TryGetValue(soldier, out float start)) return false;
            float u = (now - start) / ThrowSeconds;
            if (u < 0f) return false;
            if (u >= 1f) { _thrown.Remove(soldier); return false; }
            lift = ThrowHeight * 4f * u * (1f - u);
            spin = -360f * u;
            return true;
        }

        // ---------------- 그리기 ----------------

        public void Draw(float now, float alpha)
        {
            var cam = _field.Rig.Camera;
            _mesh.Begin(cam);
            DrawFire(now);
            DrawShafts(now);
            if (_field.Rig.Distance <= DetailDistance) DrawTails(now);
            DrawBursts(now);
            if (Aim != null) DrawAim(alpha);
            _mesh.Draw(cam);
        }

        private void DrawBursts(float now)
        {
            for (int k = _bursts.Count - 1; k >= 0; k--)
            {
                var b = _bursts[k];
                float t = (now - b.Start) / b.Life;
                if (t >= 1f) { _bursts[k] = _bursts[_bursts.Count - 1]; _bursts.RemoveAt(_bursts.Count - 1); continue; }
                if (t < 0f) continue;
                switch (b.Kind)
                {
                    case Kind.Puff:
                    {
                        // 흙먼지: 세 덩이가 퍼지며 옅어진다
                        float grow = 1f - (1f - t) * (1f - t), fade = (1f - t) * (1f - t);
                        for (int d = 0; d < 3; d++)
                        {
                            var at = b.At + Around(b.Seed + d * 11, b.Size * 0.35f * grow) + Vector3.up * (0.1f + b.Size * 0.3f * grow * (0.6f + 0.4f * d));
                            _mesh.Blob(at, b.Size * (0.45f + 0.65f * grow), EffectMesh.Fade(Dust, 0.6f * fade));
                        }
                        break;
                    }
                    case Kind.Shock:
                    {
                        float size = b.Size * (0.25f + 0.75f * (1f - (1f - t) * (1f - t)));
                        _mesh.Flat(b.At + Vector3.up * 0.12f, size, Shape.Ring, EffectMesh.Fade(Hanji, 0.8f * (1f - t)));
                        break;
                    }
                    case Kind.Spark:
                    {
                        // 베기 자국 (먼저 · 짧게) → 불똥 여섯 가닥
                        float turn = Hash(b.Seed) * 360f;
                        if (t < 0.65f) _mesh.Blob(b.At, 1.05f, EffectMesh.Fade(White, 0.75f * (1f - t / 0.65f)), Shape.Slash, turn - 40f + 90f * t);
                        if (t < 0.5f) _mesh.Blob(b.At, 0.55f, EffectMesh.Fade(SparkYellow, 0.8f * (1f - t * 2f)));
                        var right = _field.Rig.Camera.transform.right;
                        var up = _field.Rig.Camera.transform.up;
                        var near = b.At - _field.Rig.Camera.transform.forward * 0.4f;
                        for (int d = 0; d < 6; d++)
                        {
                            float a = (turn + d * 60f + 25f * Hash(b.Seed + d)) * Mathf.Deg2Rad;
                            float reach = 0.35f + 0.35f * Hash(b.Seed * 3 + d);
                            var dir = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                            float outer = reach * (1f - (1f - t) * (1f - t)) + 0.08f, inner = outer * (0.35f + 0.6f * t);
                            _mesh.Ribbon(near + dir * inner, near + dir * outer, 0.015f, 0.05f, EffectMesh.Fade(SparkYellow, 1f - t), EffectMesh.Fade(White, 1f - t));
                        }
                        break;
                    }
                }
            }
        }

        private void DrawShafts(float now)
        {
            for (int k = _shafts.Count - 1; k >= 0; k--)
            {
                var s = _shafts[k];
                float age = now - s.Land;
                if (age < 0f) continue;
                if (age > (s.Stays ? ShaftSeconds : 0.4f)) { _shafts.RemoveAt(k); continue; }
                if (age < 0.4f && s.Stays)
                {
                    float t = age / 0.4f;
                    _mesh.Blob(s.At + Vector3.up * (0.08f + 0.15f * t), 0.25f + 0.5f * t, EffectMesh.Fade(Dust, 0.6f * (1f - t)));
                }
                if (s.Stays) _field.AddArrow(s.At + Vector3.up * (0.12f - 0.3f * Mathf.Clamp01((age - ShaftSeconds + ShaftFade) / ShaftFade)), s.Turn); // 끝나면 땅으로 스며듦
            }
        }

        /// <summary>날아가는 화살 뒤 옅은 꼬리.</summary>
        private void DrawTails(float now)
        {
            foreach (var a in _battle.Arrows)
            {
                if (a.IsStone) continue;
                float flight = Mathf.Max(0.01f, (a.ArriveTick - a.FireTick) * _tickSec), u = (now - a.FireTick * _tickSec) / flight;
                if (u <= 0f || u >= 1f) continue;
                float back = Mathf.Min(u, 0.16f / flight); // 0.16초 동안 온 길
                _field.ArrowEnds(a, out var from, out var to);
                Vector3 head = CrowdField3D.Arc(from, to, u), mid = CrowdField3D.Arc(from, to, u - back * 0.5f), end = CrowdField3D.Arc(from, to, u - back);
                _mesh.Ribbon(end, mid, 0.01f, 0.045f, EffectMesh.Fade(Tail, 0f), EffectMesh.Fade(Tail, 0.3f));
                _mesh.Ribbon(mid, head, 0.045f, 0.075f, EffectMesh.Fade(Tail, 0.3f), EffectMesh.Fade(Tail, 0.7f));
            }
        }

        /// <summary>화계: 그을음 (타는 칸 · 다 탄 칸) → 불꽃 세 겹 → 연기 · 불티. 칸 번호로 자리와 박자를 흩어 따로 기억할 것이 없다.</summary>
        private void DrawFire(float now)
        {
            var terrain = _battle.Terrain;
            if (terrain == null || (_battle.Burning.Count == 0 && _battle.BurntCells.Count == 0)) return;
            int w = terrain.Map.Width;
            float cs = (float)terrain.CellSize.ToDisplayDouble();
            foreach (int cell in _battle.BurntCells)
            {
                var p = _field.ToWorld(terrain.CellCenter(cell % w, cell / w));
                if (InView(p)) _mesh.Flat(p + Around(cell, cs * 0.15f) + Vector3.up * 0.06f, cs * (1.7f + 0.5f * Hash(cell)), Shape.Soft, EffectMesh.Fade(Scorch, 0.85f));
            }
            foreach (var kv in _battle.Burning)
            {
                var p = _field.ToWorld(terrain.CellCenter(kv.Key % w, kv.Key / w));
                if (InView(p)) _mesh.Flat(p + Vector3.up * 0.07f, cs * 1.9f, Shape.Soft, EffectMesh.Fade(Scorch, 0.7f));
            }
            foreach (var kv in _battle.Burning)
            {
                int cell = kv.Key;
                var p = _field.ToWorld(terrain.CellCenter(cell % w, cell / w));
                if (!InView(p)) continue;
                float left = kv.Value * _tickSec - now, strength = Mathf.Clamp01(left / 1.5f + 0.25f); // 꺼지기 전에 잦아듦
                for (int f = 0; f < 2; f++)
                {
                    int seed = cell * 2 + f;
                    float beat = now * (6.5f + 2f * Hash(seed)) + seed * 1.7f;
                    // 칸 경계를 넘어 흩음 (칸 가운데에 두면 불꽃이 줄 맞춰 선다)
                    var foot = p + new Vector3(Hash(seed * 7 + 5) - 0.5f, 0f, Hash(seed * 11 + 3) - 0.5f) * (cs * 1.5f) + Vector3.up * 0.05f;
                    float height = (0.55f + 0.85f * Hash(seed * 13 + 9)) * (1f + 0.22f * Mathf.Sin(beat)) * strength * Mathf.Clamp(cs, 0.8f, 1.6f);
                    float width = height * 0.62f, lean = height * 0.16f * Mathf.Sin(beat * 0.6f + 1f);
                    _mesh.Standing(foot, width, height, lean, Shape.Flame, EffectMesh.Fade(FlameOuter, 0.92f));
                    _mesh.Standing(foot, width * 0.7f, height * 0.72f, lean * 0.7f, Shape.Flame, EffectMesh.Fade(FlameMid, 0.95f));
                    _mesh.Standing(foot, width * 0.4f, height * 0.42f, lean * 0.4f, Shape.Flame, FlameInner);
                }
                if (cell % 2 == 0)
                {
                    float t = Mathf.Repeat(now * 0.9f + Hash(cell + 3), 1f); // 불티
                    _mesh.Blob(p + Around(cell, 0.2f * cs) + new Vector3(0.35f * Mathf.Sin(t * 5f + cell), 0.4f + 2.2f * t, 0f), 0.12f, EffectMesh.Fade(FlameMid, 1f - t), Shape.Disc);
                }
                if (cell % 3 == 0)
                    for (int k = 0; k < 2; k++)
                    {
                        float t = Mathf.Repeat(now * 0.42f + Hash(cell) + k * 0.5f, 1f); // 연기: 피어오르며 커지고 옅어짐
                        _mesh.Blob(p + new Vector3(0.7f * t, 0.9f + 2.6f * t, 0f), cs * (0.7f + 1.5f * t), EffectMesh.Fade(Smoke, 0.6f * Mathf.Clamp01(t * 5f) * (1f - t)));
                    }
            }
        }

        // ---------------- 스킬 조준선 ----------------

        /// <summary>과녁 안에 드는 산 병사 수: 보이는 적 · 우리 (화살비 · 불 · 돌은 우리 편도 맞는다). 규칙이 맞히는 것과 같은 계산.</summary>
        public void CountInAim(out int foes, out int mine)
        {
            foes = mine = 0;
            if (Aim == null) return;
            foreach (var s in _battle.Soldiers)
            {
                if (!InAim(s)) continue;
                if (s.Team == CrowdBattle.Ally) mine++; else foes++;
            }
        }

        private bool InAim(CrowdSoldier s)
        {
            Fix r = _battle.AreaRadius(Aim.Skill);
            return s.Alive && Vec.DistanceSquared(s.Pos, Aim.Point) <= r * r && !_battle.HiddenFrom(_battle.Armies[s.Army], CrowdBattle.Ally); // 매복 중인 적은 세지도 표시하지도 않음 (R-165)
        }

        private void DrawAim(float alpha)
        {
            float radius = (float)_battle.AreaRadius(Aim.Skill).ToDisplayDouble();
            var c = _field.ToWorld(Aim.Point);
            float scale = Mathf.Clamp(_field.Rig.Distance / 30f, 0.8f, 3f); // 멀리서 봐도 선이 보이게
            float clock = Time.unscaledTime; // 멈춘 동안에도 화살표는 흐른다
            var line = Aim.Ok ? Hanji : Warn;
            const int seg = 48;
            for (int i = 0; i < seg; i++)
            {
                Vector3 a = OnCircle(c, radius, i / (float)seg), b = OnCircle(c, radius, (i + 1) / (float)seg);
                _mesh.Quad(c + Vector3.up * 0.12f, a, b, b, Shape.Solid, EffectMesh.Fade(Warn, Aim.Ok ? 0.4f : 0.18f), EffectMesh.Fade(Warn, Aim.Ok ? 0.4f : 0.18f));
            }
            for (int i = 0; i < seg; i++)
                _mesh.Ribbon(OnCircle(c, radius, i / (float)seg), OnCircle(c, radius, (i + 1) / (float)seg), 0.2f * scale, 0.2f * scale, Ink, Ink);
            for (int i = 0; i < seg; i += 2)
            {
                float turn = clock * 0.03f; // 점선이 천천히 돎
                _mesh.Ribbon(OnCircle(c, radius, i / (float)seg + turn), OnCircle(c, radius, (i + 1.1f) / seg + turn), 0.11f * scale, 0.11f * scale, line, line);
            }
            if (Aim.Ok)
                foreach (var s in _battle.Soldiers)
                    if (s.Team != CrowdBattle.Ally && InAim(s)) _mesh.Flat(_field.Shown(s.Id, alpha) + Vector3.up * 0.14f, 0.95f, Shape.Ring, Hanji);
            // 날아가는 길
            var army = _battle.Armies[Aim.Army];
            if (Aim.Skill == CrowdBattle.Rockfall)
            {
                for (int k = 0; k < 5; k++)
                {
                    // 가운데 하나 · 둘레 넷
                    var land = c + (k == 0 ? Vector3.zero : Quaternion.Euler(0f, k * 90f + 45f, 0f) * Vector3.forward * (radius * 0.55f)) + Vector3.up * 0.2f;
                    Route(land + Vector3.up * 5.5f, land, 0f, scale, line, clock + k * 0.17f);
                }
            }
            else if (Aim.Skill == CrowdBattle.FireAttack) Route(_field.Shown(army.General.Id, alpha) + Vector3.up * 1f, c + Vector3.up * 0.2f, 1f, scale, line, clock);
            else
            {
                var from = _field.ShownCenter(army, alpha);
                var right = new Vector3((float)army.Right.X.ToDisplayDouble(), 0f, (float)army.Right.Y.ToDisplayDouble());
                float half = Mathf.Min(5f, (float)army.HalfWidth.ToDisplayDouble());
                for (int k = -2; k <= 2; k++)
                    Route(from + right * (half * 0.45f * k) + Vector3.up * 0.7f, c + right * (radius * 0.38f * k) + Vector3.up * 0.2f, 1f, scale, line, clock + (k + 2) * 0.13f);
            }
        }

        private Vector3 OnCircle(Vector3 c, float radius, float turn)
        {
            float a = turn * Mathf.PI * 2f, x = c.x + Mathf.Cos(a) * radius, z = c.z + Mathf.Sin(a) * radius;
            return new Vector3(x, _field.Ground.StandHeight(x, z) + 0.13f, z);
        }

        /// <summary>한 줄 (먹 테두리 + 한지 속) · 흐르는 화살표 둘 · 닿는 자리 점. arch 1이면 화살과 같은 포물선, 0이면 곧게.</summary>
        private void Route(Vector3 from, Vector3 to, float arch, float scale, Color color, float clock)
        {
            const int seg = 14;
            float rise = arch * 4f * (0.6f + Vector3.Distance(from, to) * 0.18f);
            Vector3 P(float u) => Vector3.LerpUnclamped(from, to, u) + Vector3.up * (rise * u * (1f - u));
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < seg; i++)
                {
                    // 시작은 가늘게, 끝으로 갈수록 굵게
                    float u0 = i / (float)seg, u1 = (i + 1) / (float)seg, wide = pass == 0 ? 0.15f : 0.075f;
                    var c = pass == 0 ? Ink : color;
                    _mesh.Ribbon(P(u0), P(u1), wide * scale * (0.6f + 0.4f * u0), wide * scale * (0.6f + 0.4f * u1), EffectMesh.Fade(c, 0.35f + 0.65f * u0), EffectMesh.Fade(c, 0.35f + 0.65f * u1));
                }
            for (int k = 0; k < 2; k++)
            {
                float u = Mathf.Repeat(clock * 0.55f + k * 0.5f, 1f) * 0.9f;
                Head(P(u + 0.03f), P(u + 0.03f) - P(u - 0.01f), 0.36f * scale, 0.34f * scale, color, Mathf.Clamp01(u * 6f));
            }
            // 끝: 위에서 내리꽂히는 선이라 화살촉은 납작해 보임 → 땅에 점
            _mesh.Flat(to, 0.62f * scale, Shape.Disc, Ink);
            _mesh.Flat(to + Vector3.up * 0.02f, 0.4f * scale, Shape.Disc, color);
        }

        private void Head(Vector3 tip, Vector3 direction, float length, float width, Color color, float alpha)
        {
            var d = direction.normalized;
            _mesh.Arrowhead(tip + d * (length * 0.28f), d, length * 1.45f, width * 1.6f, EffectMesh.Fade(Ink, alpha));
            _mesh.Arrowhead(tip, d, length, width, EffectMesh.Fade(color, alpha));
        }
    }
}
