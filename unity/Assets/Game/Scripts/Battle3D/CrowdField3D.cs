using System.Collections.Generic;
using Game.Battle.Model.Crowd;
using Game.Battle.Model.Geometry;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Unity.Battle3D
{
    /// <summary>
    /// 샘플전투2 그리기 (R-125, 병사 단위 전투): 규칙(CrowdBattle)의 병사 하나 = 화면 병사 하나. 격자 없음.
    /// 위치는 틱 사이를 이어 그리고, 방향은 화면에서만 부드럽게 돈다. 공격 = 대상 쪽으로 찌르며 몸을 비틀어 무기를 휘두름,
    /// 쓰러짐 = 하얗게 번쩍 → 넘어짐 → 땅으로 가라앉아 사라짐. 병사는 몸 전체가 편 색 (2026-11-21 사용자: 디자인 바꿔도 됨 — 멀리서도 파랑 · 빨강).
    /// </summary>
    public sealed class CrowdField3D
    {
        public BattleCameraRig Rig { get; }
        private readonly CrowdBattle _battle;
        private readonly GameObject _root;
        private readonly List<Object> _owned = new List<Object>();
        private readonly float _width, _depth;
        private Vector3[] _prev = new Vector3[0], _cur = new Vector3[0];
        private float[] _yaw = new float[0];
        private int _seenTick = -1;

        /// <summary>편 색 (꾸미기 미리보기도 이 색 — 2026-11-25 사용자 "미리보기 색을 전투와 똑같이").</summary>
        public static readonly Color AllyColor = new Color(0.22f, 0.42f, 0.86f);
        public static readonly Color AllyDark = new Color(0.14f, 0.24f, 0.52f);
        public static readonly Color EnemyColor = new Color(0.86f, 0.22f, 0.18f);
        public static readonly Color EnemyDark = new Color(0.50f, 0.13f, 0.11f);
        private static readonly Color DeadWhite = new Color(0.97f, 0.97f, 0.94f);
        private readonly InstanceBatch _allyGeneral, _enemyGeneral, _allyLegs, _enemyLegs, _allyCavLegs, _enemyCavLegs, _arrowBatch;
        /// <summary>병종(1단계 뿌리) · 편 · 모양(0 다리 뺀 몸, 1 통째, 2 하얀 통째)마다 묶음 (R-127).</summary>
        private readonly Dictionary<(string troop, int team, int kind), InstanceBatch> _troopBatches = new Dictionary<(string, int, int), InstanceBatch>();
        /// <summary>부대 겉모습 (R-149, 꾸미기 · 병종 기본 모양). 화면이 정함 — 없으면 병종 기본 모양만.</summary>
        public System.Func<CrowdArmy, SoldierLook> LookFor;
        /// <summary>장수 겉모습 (R-150, 장수 꾸미기 · 성향 기본 차림). 없으면 예전 흰 말 장수.</summary>
        public System.Func<CrowdArmy, SoldierLook> GeneralLookFor;
        private readonly Dictionary<int, SoldierLook> _generalLooks = new Dictionary<int, SoldierLook>();
        private readonly Dictionary<string, InstanceBatch> _horseLegBatches = new Dictionary<string, InstanceBatch>();
        /// <summary>병사 머리 위 상태 표시 (R-152): 표시 × (기본 색 · 깜박 색).</summary>
        private readonly InstanceBatch[] _markBatches = new InstanceBatch[MarkIcons.Count * 2];
        /// <summary>표시를 그리는 가장 먼 카메라 거리 (더 멀면 점 무더기가 되어 끔), 표시를 띄우는 병사 몫 (패닉은 모두).</summary>
        private const float MarkMaxDistance = 44f;
        private const int MarkEvery = 3;
        private const float MarkScale = 1.25f;
        private readonly Dictionary<int, SoldierLook> _armyLooks = new Dictionary<int, SoldierLook>();
        private readonly Dictionary<string, InstanceBatch> _lookBatches = new Dictionary<string, InstanceBatch>();
        private readonly Dictionary<string, InstanceBatch> _legBatches = new Dictionary<string, InstanceBatch>();
        // 부대 → 묶음 (2026-12-06 검토 7-37): 겉모습은 부대마다 처음 한 번 정해지므로 부대 번호로 기억해 둔다.
        // 예전에는 그릴 때마다 병사 한 명당 문자열 열쇠(모양 + 색)를 새로 만들어 찾았다 (프레임마다 수천 번 문자열 만들기).
        private readonly Dictionary<(int army, int team, int kind), InstanceBatch> _soldierBatchOf = new Dictionary<(int army, int team, int kind), InstanceBatch>();
        private readonly Dictionary<(int army, bool whole), InstanceBatch> _generalBatchOf = new Dictionary<(int army, bool whole), InstanceBatch>();
        private readonly Dictionary<int, InstanceBatch> _legsOf = new Dictionary<int, InstanceBatch>();
        private readonly Dictionary<(SoldierLook look, bool general, bool ally), InstanceBatch> _horseLegsOf = new Dictionary<(SoldierLook look, bool general, bool ally), InstanceBatch>();
        private readonly List<InstanceBatch> _allBatches = new List<InstanceBatch>();
        private const float CavStride = 0.7f, CavSwingDeg = 40f;
        private static readonly Color ArrowColor = new Color(0.86f, 0.74f, 0.52f);
        /// <summary>장수 말 다리 (2026-11-21 사용자 "말이 발을 안 움직임"): 달리면 앞다리 둘 · 뒷다리 둘이 번갈아 뻗는다.</summary>
        private readonly InstanceBatch _allyHorseLegs, _enemyHorseLegs;
        private const float HorseStride = 0.9f, HorseSwingDeg = 38f;
        /// <summary>타격 효과 · 불 · 스킬 조준선 (2026-12-30 시안 6 · 7).</summary>
        private readonly CrowdEffects _effects;
        /// <summary>범위 스킬 조준 (화면이 채움, 없으면 null).</summary>
        public SkillAim Aim { get => _effects.Aim; set => _effects.Aim = value; }
        /// <summary>과녁 안 병사 수 (보이는 적 · 우리).</summary>
        public void CountInAim(out int foes, out int mine) => _effects.CountInAim(out foes, out mine);
        private float _shake;
        private const float MaxShake = 0.22f;

        // ---- 고른 부대 표시 (R-126 조작): 노란 고리, 이동 목표 · 공격 대상 고리 ----
        /// <summary>화면이 고른 우리 부대 (Armies 번호, 없으면 -1).</summary>
        public int SelectedArmy = -1;
        /// <summary>true면 장수가 살아 있는 우리 부대 모두 고른 표시 ([전체], 2026-11-21 사용자).</summary>
        public bool SelectAll;
        /// <summary>고리는 부대마다 하나씩 (고른 표시 · 목표 표시), 모자라면 더 만든다.</summary>
        private readonly List<LineRenderer> _selRings = new List<LineRenderer>(), _goalRings = new List<LineRenderer>(), _fxRings = new List<LineRenderer>();
        /// <summary>전체 보기 고리 (우리 · 적).</summary>
        private readonly List<LineRenderer> _viewAlly = new List<LineRenderer>(), _viewEnemy = new List<LineRenderer>();
        private const int RingSegments = 48;
        /// <summary>그리는 중인 길 (월드, 화면이 채움 — R-132 경로 그리기).</summary>
        public readonly List<Vector3> Trail = new List<Vector3>();
        /// <summary>길 선 (그리는 중 자취 · 고른 부대의 남은 이동 길).</summary>
        private readonly List<LineRenderer> _pathLines = new List<LineRenderer>();
        private readonly List<Vector3> _pts = new List<Vector3>();

        /// <summary>병사마다 걸은 거리 (다리 박자) · 다리 흔들기 세기 (걷기 시작 · 멈출 때 부드럽게).</summary>
        private float[] _stride = new float[0], _legAmp = new float[0];
        /// <summary>한 걸음 주기 동안 가는 거리 (월드). 짧을수록 종종걸음.</summary>
        private const float StrideLength = 0.55f;
        private const float LegSwingDeg = 32f;

        private const float FlashSeconds = 0.15f, FallSeconds = 0.35f, SinkSeconds = 0.45f;
        /// <summary>쓰러진 병사가 잿빛으로 누워 있는 시간 (그 뒤 가라앉아 사라짐, 2026-12-30 시안 6).</summary>
        private const float LieSeconds = 2f;
        /// <summary>묶음 종류: 하얀 통째 (쓰러지는 순간) · 잿빛 통째 (쓰러져 누운 병사).</summary>
        private const int WhiteKind = 2, AshKind = 3;
        private static readonly Color Ash = new Color(0.42f, 0.41f, 0.39f);
        private const float TurnDegPerSec = 360f;
        /// <summary>병사 모형 크기 (자리 간격 0.45에 맞춰 촘촘한 무리로 보이게).</summary>
        private const float ModelScale = 1.6f;
        private const float GeneralModelScale = 1.0f;
        /// <summary>옆으로 누운 장수(말 몸 반 너비)가 땅에 묻히지 않게 올리는 높이.</summary>
        private const float GeneralLieLift = 0.07f;

        public CrowdField3D(CrowdBattle battle)
        {
            _battle = battle;
            _width = (float)battle.Rules.FieldWidth.ToDisplayDouble();
            _depth = (float)battle.Rules.FieldDepth.ToDisplayDouble();
            _root = new GameObject("CrowdField3D");

            var camGo = new GameObject("CrowdCamera");
            camGo.transform.SetParent(_root.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.72f, 0.52f);
            cam.depth = 1;
            cam.cullingMask = ~(1 << 5);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 300f;
            cam.fieldOfView = 40f;
            Rig = new BattleCameraRig(cam, _width, _depth);
            Rig.SetDistance(36f); // 처음엔 양쪽 군이 다 보이게 (캡처 2026-11-21: 우리 쐐기가 아래로 잘림)
            Rig.LookAt(new Vector3(_width / 2f, 0f, _depth * 0.45f));
            Rig.LookAt(new Vector3(_width / 2f, 0f, (float)battle.Commander(CrowdBattle.Ally).Center.Y.ToDisplayDouble() + 12f)); // 지형 맵 (R-133): 우리 쪽부터

            var lightGo = new GameObject("Sun");
            lightGo.transform.SetParent(_root.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;

            // 바닥 (R-133): 지형 맵이면 높낮이 · 물 · 다리 · 나무, 아니면 풀색 판 (CrowdGround)
            // (기본 도형 Quad는 물리 충돌 부품이 딸려 와, 물리를 뺀 폰 빌드에서 "Can't add component … MeshCollider" 오류 — 2026-11-21 사용자 폰)
            Ground = new CrowdGround(_root.transform, battle, NewMaterial);
            cam.backgroundColor = new Color(0.66f, 0.74f, 0.80f); // 하늘빛 (먼 가장자리)

            // 살아 있는 병사 = 다리 없는 몸 + 따로 흔드는 다리 두 짝, 쓰러지는 병사 = 다리 붙은 통째
            // 병종 모형은 처음 쓸 때 만든다 (TroopBatch)
            _effects = new CrowdEffects(battle, this, _width, _depth);
            var leg = SoldierMeshes.Leg();
            _allyLegs = LegBatch(leg, AllyDark);
            _enemyLegs = LegBatch(leg, EnemyDark);
            var cavLeg = SoldierMeshes.CavalryLeg();
            _allyCavLegs = LegBatch(cavLeg, AllyDark);
            _enemyCavLegs = LegBatch(cavLeg, EnemyDark);
            var am = Own(NewMaterial(ArrowColor));
            am.enableInstancing = true;
            _arrowBatch = new InstanceBatch(Resources.GetBuiltinResource<Mesh>("Cube.fbx"), new[] { am }, Matrix4x4.identity);
            var general = SoldierMeshes.General(true, horseLegs: false);
            var horseLeg = SoldierMeshes.HorseLeg();
            _allyHorseLegs = LegBatch(horseLeg, AllyDark);
            _enemyHorseLegs = LegBatch(horseLeg, EnemyDark);
            _allyGeneral = Batch(general, AllyColor, AllyDark, GeneralModelScale); // 장수 모형은 이미 1.8배라 병사만큼 더 키우지 않음 (캡처: 장수가 대열을 가림)
            _enemyGeneral = Batch(general, EnemyColor, EnemyDark, GeneralModelScale);
            // 모든 묶음이 만들어진 뒤에 목록으로 (2026-11-21 캡처 오류: 말 다리 · 장수 묶음이 아직 없을 때 넣어 null)
            // 공성 (R-145): 사다리 · 충차 (나무), 떨어지는 돌
            var wood = Own(NewMaterial(new Color(0.45f, 0.31f, 0.17f)));
            wood.enableInstancing = true;
            _woodBatch = new InstanceBatch(Resources.GetBuiltinResource<Mesh>("Cube.fbx"), new[] { wood }, Matrix4x4.identity);
            var stoneM = Own(NewMaterial(new Color(0.5f, 0.49f, 0.46f)));
            stoneM.enableInstancing = true;
            _stoneBatch = new InstanceBatch(Resources.GetBuiltinResource<Mesh>("Cube.fbx"), new[] { stoneM }, Matrix4x4.identity);
            // 깃발전 · 화계 · 함정 (R-163 ~ R-165): 깃발 천 (지키는 편 색) · 함정 (구덩이 어둡게 · 마름쇠 쇠빛)
            _flagAllyBatch = CubeBatch(AllyColor);
            _flagEnemyBatch = CubeBatch(EnemyColor);
            _pitBatch = CubeBatch(new Color(0.2f, 0.15f, 0.1f));
            _spikeBatch = CubeBatch(new Color(0.55f, 0.57f, 0.6f));
            foreach (var b in new[] { _allyGeneral, _enemyGeneral, _allyLegs, _enemyLegs, _allyCavLegs, _enemyCavLegs, _arrowBatch, _allyHorseLegs, _enemyHorseLegs, _woodBatch, _stoneBatch,
                _flagAllyBatch, _flagEnemyBatch, _pitBatch, _spikeBatch }) _allBatches.Add(b);
        }

        private InstanceBatch _flagAllyBatch, _flagEnemyBatch, _pitBatch, _spikeBatch;

        private InstanceBatch CubeBatch(Color c)
        {
            var m = Own(NewMaterial(c));
            m.enableInstancing = true;
            return new InstanceBatch(Resources.GetBuiltinResource<Mesh>("Cube.fbx"), new[] { m }, Matrix4x4.identity);
        }

        /// <summary>
        /// 깃발 · 떨어지는 돌 · 함정 (R-163 ~ R-165). 불 · 탄 땅은 CrowdEffects.
        /// 함정은 우리 것은 늘, 적 것은 밟혀 드러난 뒤에만 (시야).
        /// </summary>
        private void DrawField(float now)
        {
            // 떨어지는 돌: 떨어진 뒤 1초 동안 위에서 굴러 내려와 멈춤
            float tickSec = (float)_battle.Rules.TickSeconds.ToDisplayDouble();
            float rad = (float)_battle.Rules.RockRadius.ToDisplayDouble();
            foreach (var (tick, at) in _battle.RockEvents)
            {
                float age = now - tick * tickSec;
                if (age < 0f || age > 3f) continue;
                var c = ToWorld(at);
                for (int k = 0; k < 7; k++)
                {
                    float ang = k * 2.4f, r = rad * (0.25f + 0.11f * k);
                    var land = c + new Vector3(Mathf.Cos(ang) * r, 0.25f, Mathf.Sin(ang) * r);
                    float fall = Mathf.Clamp01(age / 0.45f);
                    var p = land + Vector3.up * (6f * (1f - fall));
                    _stoneBatch.Matrices.Add(Matrix4x4.TRS(p, Quaternion.Euler(k * 40f + age * 200f * (1f - fall), k * 70f, 0f), Vector3.one * (0.45f + 0.08f * (k % 3))));
                }
            }
            // 함정
            float tr = (float)_battle.Rules.TrapRadius.ToDisplayDouble();
            foreach (var trap in _battle.Traps)
            {
                if (trap.Cleared || (trap.Team != CrowdBattle.Ally && !trap.Revealed)) continue; // 공병이 치운 함정은 안 보임 (R-208)
                var c = ToWorld(trap.Pos);
                if (trap.Kind == CrowdTrapKinds.Pit)
                    _pitBatch.Matrices.Add(Matrix4x4.TRS(c + Vector3.up * 0.02f, Quaternion.Euler(0f, 45f, 0f), new Vector3(tr * 1.6f, 0.05f, tr * 1.6f)));
                else
                    for (int k = 0; k < 9; k++)
                    {
                        var p = c + new Vector3((k % 3 - 1) * tr * 0.7f, 0.12f, (k / 3 - 1) * tr * 0.7f);
                        _spikeBatch.Matrices.Add(Matrix4x4.TRS(p, Quaternion.Euler(45f, k * 30f, 45f), Vector3.one * 0.22f));
                    }
            }
            // 진지 깃발 (R-163): 장대 + 천 (지키는 편 색), 바람에 살짝
            if (_battle.FlagPos.HasValue)
            {
                var c = ToWorld(_battle.FlagPos.Value);
                _woodBatch.Matrices.Add(Matrix4x4.TRS(c + Vector3.up * 2.2f, Quaternion.identity, new Vector3(0.12f, 4.4f, 0.12f)));
                float wave = Mathf.Sin(now * 3f) * 8f;
                var cloth = _battle.FlagDefender == CrowdBattle.Ally ? _flagAllyBatch : _flagEnemyBatch;
                cloth.Matrices.Add(Matrix4x4.TRS(c + new Vector3(0.75f, 3.8f, 0f), Quaternion.Euler(0f, wave, 0f), new Vector3(1.4f, 0.9f, 0.05f)));
            }
        }

        /// <summary>깃발 고리: 점령 게이지만큼 공격 편 색으로 채운 원 (반지름 flagRadius).</summary>
        private LineRenderer _flagRing, _flagFill;

        /// <summary>지금 선 굵기 배율 (전체 보기 = 멀리서도 보이게 4배).</summary>
        private float _lineScale = 1f;
        private const float OverviewLineScale = 4f;
        /// <summary>전체 보기 전장 테두리 (당구대 테처럼).</summary>
        private LineRenderer _border;

        /// <summary>전체 보기 켜고 끔에 맞춰: 모든 선 굵기 배율 · 전장 테두리.</summary>
        private void SyncOverviewLines()
        {
            float want = Rig.Overview ? OverviewLineScale : 1f;
            if (!Mathf.Approximately(want, _lineScale))
            {
                foreach (var line in _root.GetComponentsInChildren<LineRenderer>(true)) line.widthMultiplier *= want / _lineScale;
                _lineScale = want;
            }
            if (Rig.Overview && _border == null)
            {
                _border = Ring("FieldBorder", new Color(0.28f, 0.18f, 0.10f), 0.2f); // Ring이 지금 배율을 곱함 (0.5 → 0.2: 2026-12-06 사용자 "테두리가 너무 커")
                const int seg = 24;
                var pts = new List<Vector3>();
                void Edge(Vector3 a, Vector3 b) { for (int i = 0; i < seg; i++) { var p = Vector3.Lerp(a, b, i / (float)seg); pts.Add(new Vector3(p.x, Ground.GroundHeight(p.x, p.z) + 0.2f, p.z)); } }
                Edge(new Vector3(0f, 0f, 0f), new Vector3(_width, 0f, 0f));
                Edge(new Vector3(_width, 0f, 0f), new Vector3(_width, 0f, _depth));
                Edge(new Vector3(_width, 0f, _depth), new Vector3(0f, 0f, _depth));
                Edge(new Vector3(0f, 0f, _depth), new Vector3(0f, 0f, 0f));
                _border.positionCount = pts.Count;
                for (int i = 0; i < pts.Count; i++) _border.SetPosition(i, pts[i]);
            }
            if (_border != null && _border.gameObject.activeSelf != Rig.Overview) _border.gameObject.SetActive(Rig.Overview);
        }

        private void DrawFlagRing()
        {
            if (!_battle.FlagPos.HasValue) return;
            if (_flagRing == null) { _flagRing = Ring("FlagRing", new Color(1f, 1f, 1f, 0.55f), 0.12f); _flagFill = Ring("FlagFill", new Color(1f, 0.85f, 0.25f), 0.22f); _flagFill.loop = false; }
            var c = ToWorld(_battle.FlagPos.Value);
            float r = (float)_battle.Rules.FlagRadius.ToDisplayDouble();
            if (!_flagRing.gameObject.activeSelf) _flagRing.gameObject.SetActive(true);
            Circle(_flagRing, c, r);
            float p = Mathf.Clamp01((float)(_battle.FlagProgress.ToDisplayDouble() / 100.0));
            _flagFill.gameObject.SetActive(p > 0.001f);
            if (p <= 0.001f) return;
            int n = Mathf.Max(2, Mathf.CeilToInt(RingSegments * p) + 1);
            _flagFill.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.PI / 2f - i / (float)(n - 1) * p * Mathf.PI * 2f;
                float px = c.x + Mathf.Cos(a) * r, pz = c.z + Mathf.Sin(a) * r;
                _flagFill.SetPosition(i, new Vector3(px, Ground.StandHeight(px, pz) + 0.14f, pz));
            }
        }

        /// <summary>규칙 (x, y) → 월드 (x, 0, y): 우리 편(작은 y)이 화면 아래, 적이 위.</summary>
        public Vector3 ToWorld(Vec p)
        {
            float x = (float)p.X.ToDisplayDouble(), z = (float)p.Y.ToDisplayDouble();
            return new Vector3(x, Ground.StandHeight(x, z), z);
        }

        // ---- 성문 (R-140): 닫힌 동안 나무 문, 맞을수록 낮아지고 (금 간 모습), 부서지면 사라짐. 맞는 순간 살짝 흔들림 ----
        private InstanceBatch _gateBatch;
        private InstanceBatch _woodBatch, _stoneBatch;

        private void DrawGates(Camera cam)
        {
            if (_battle.Gates.Count == 0) return;
            if (_gateBatch == null)
            {
                var m = Own(NewMaterial(new Color(0.42f, 0.28f, 0.16f)));
                m.enableInstancing = true;
                _gateBatch = new InstanceBatch(Resources.GetBuiltinResource<Mesh>("Cube.fbx"), new[] { m }, Matrix4x4.identity);
            }
            _gateBatch.Matrices.Clear();
            float cell = (float)_battle.Terrain.CellSize.ToDisplayDouble();
            int w = _battle.Terrain.Map.Width;
            float tickSec = (float)_battle.Rules.TickSeconds.ToDisplayDouble();
            foreach (var g in _battle.Gates)
            {
                if (g.Open) continue;
                float ratio = Mathf.Clamp01((float)g.Hp / Mathf.Max(1, g.MaxHp));
                float h = 0.6f + 2.6f * ratio;
                float shake = g.LastHitTick >= 0 && _battle.Tick - g.LastHitTick < 2 ? 0.04f * Mathf.Sin(Time.time * 60f) : 0f;
                foreach (var c in g.Cells)
                {
                    var p = ToWorld(_battle.Terrain.CellCenter(c % w, c / w));
                    _gateBatch.Matrices.Add(Matrix4x4.TRS(new Vector3(p.x + shake, p.y + h / 2f, p.z), Quaternion.identity, new Vector3(cell + 0.04f, h, cell * 0.7f)));
                }
            }
            _gateBatch.Draw(cam);
        }

        /// <summary>땅 (높낮이 · 물 · 다리 · 소품, R-133).</summary>
        public CrowdGround Ground { get; }

        /// <summary>화면 위치 → 땅 위 월드 자리 (높은 땅은 그 높이 평면과 다시 만나 보며 맞춘다).</summary>
        public bool ScreenToGround(Vector2 screen, out Vector3 world)
        {
            if (!Rig.Ground(screen, 0f, out world)) return false;
            for (int k = 0; k < 4; k++)
                if (!Rig.Ground(screen, Ground.StandHeight(world.x, world.z), out world)) return false;
            return true;
        }

        public void SetViewport(Rect pixels)
        {
            if (pixels.width <= 1 || pixels.height <= 1 || Rig.Camera.pixelRect == pixels) return;
            Rig.Camera.pixelRect = pixels;
            Rig.Refresh();
        }

        /// <summary>틱을 돌린 뒤: 위치를 한 칸 넘긴다 (화면은 그 사이를 잇는다).</summary>
        private void SyncTick()
        {
            int n = _battle.Soldiers.Count;
            if (_cur.Length < n)
            {
                System.Array.Resize(ref _prev, n);
                System.Array.Resize(ref _cur, n);
                System.Array.Resize(ref _yaw, n);
                System.Array.Resize(ref _stride, n);
                System.Array.Resize(ref _legAmp, n);
                for (int i = 0; i < n; i++)
                {
                    _cur[i] = _prev[i] = ToWorld(_battle.Soldiers[i].Pos);
                    var f = _battle.Armies[_battle.Soldiers[i].Army].Facing;
                    _yaw[i] = Mathf.Atan2((float)f.X.ToDisplayDouble(), (float)f.Y.ToDisplayDouble()) * Mathf.Rad2Deg;
                }
            }
            if (_seenTick == _battle.Tick) return;
            for (int i = 0; i < n; i++)
            {
                _prev[i] = _cur[i];
                _cur[i] = ToWorld(_battle.Soldiers[i].Pos);
                _stride[i] += (_cur[i] - _prev[i]).magnitude; // 다리 박자는 틱마다 간 거리로 (화면 시간과 무관 — 캡처 · 배속에서도 같음)
            }
            float shake = _effects.OnTick(_seenTick);
            if (_battle.ImpactsThisTick >= 3) shake += 0.012f * _battle.ImpactsThisTick;
            if (shake > 0f) _shake = Mathf.Min(MaxShake, _shake + shake);
            _seenTick = _battle.Tick;
        }

        /// <param name="alpha">직전 틱 → 지금 틱 사이 (0~1).</param>
        /// <param name="dt">이번 프레임 화면 시간 (방향 돌리기).</param>
        public void Draw(float alpha, float dt)
        {
            SyncTick();
            _lastAlpha = alpha;
            float tickSec = (float)_battle.Rules.TickSeconds.ToDisplayDouble();
            float now = (_battle.Tick + alpha) * tickSec;
            foreach (var b in _allBatches) b.Matrices.Clear();
            var soldiers = _battle.Soldiers;
            for (int i = 0; i < soldiers.Count; i++)
            {
                var s = soldiers[i];
                var p = Vector3.Lerp(_prev[i], _cur[i], alpha);
                bool climbing = s.Alive && s.ClimbEnd >= 0 && s.ClimbLadder >= 0 && s.ClimbLadder < _battle.Ladders.Count;
                if (climbing)
                {
                    // 사다리 오르는 중 (R-145): 발 → 꼭대기
                    var lad = _battle.Ladders[s.ClimbLadder];
                    float u = Mathf.Clamp01((now - s.ClimbStart * tickSec) / Mathf.Max(0.01f, (s.ClimbEnd - s.ClimbStart) * tickSec));
                    p = Vector3.Lerp(ToWorld(lad.Foot), ToWorld(lad.Top), u);
                }
                // 서는 높이는 병사가 실제로 선 자리로 (칠 때 앞으로 내미는 몸 · 쓰러지며 뒤로 밀리는 몸 자리로 재면, 성벽에 붙어 치는 병사가 성벽 위에 그려짐 — 2026-11-23 캡처 45)
                float standY = Ground.StandHeight(p.x, p.z);
                bool ally = s.Team == CrowdBattle.Ally;
                if (!s.Alive)
                {
                    if (s.DiedTick < 0) continue; // 도망쳐 전장 밖으로 나감 (R-128) — 그리지 않음
                    float age = now - s.DiedTick * tickSec;
                    // 쓰러진 장수는 가라앉지 않고 그 자리에 옆으로 누운 채 남는다 (2026-12-13 사용자 "우리편 장수 또 지하로 숨었네"
                    // — 장수가 땅속으로 꺼져 사라지면 숨은 것처럼 보임). 병사는 예전처럼 가라앉아 사라진다.
                    // 누워 있는 동안은 잿빛 — 산 병사와 헷갈리지 않게 (2026-12-30 시안 6)
                    if (age > LieSeconds + SinkSeconds && !s.IsGeneral) continue;
                    float fall = Mathf.Clamp01(age / FallSeconds);
                    float sink = s.IsGeneral ? 0f : Mathf.Clamp01((age - LieSeconds) / SinkSeconds);
                    var back = Quaternion.Euler(0f, _yaw[i], 0f);
                    p += back * Vector3.back * (0.18f * (1f - (1f - fall) * (1f - fall)));
                    p.y = standY + 0.06f * Mathf.Sin(Mathf.PI * fall) - 0.35f * sink * sink + (s.IsGeneral ? GeneralLieLift * fall * fall : 0f);
                    var rot = s.IsGeneral ? back * Quaternion.Euler(0f, 0f, 86f * fall * fall) : back * Quaternion.Euler(0f, (i * 47 % 150 - 75) * fall, 0f) * Quaternion.Euler(-80f * fall * fall, 0f, 0f); // 저마다 다른 쪽으로 (나란히 누우면 서 있는 줄처럼 보임)
                    if (!s.IsGeneral && _effects.Thrown(i, now, out float deadLift, out float deadSpin)) { p.y += deadLift; rot *= Quaternion.Euler(deadSpin, 0f, 0f); }
                    (s.IsGeneral ? (age < FlashSeconds ? TroopBatch("infantry", WhiteKind, WhiteKind) : GeneralBatch(s, true))
                        : SoldierBatch(s, age < FlashSeconds ? WhiteKind : s.Team, age < FlashSeconds ? WhiteKind : age < FallSeconds ? 1 : AshKind)).Add(p, rot);
                    continue;
                }
                if (s.Team != CrowdBattle.Ally && _battle.Armies[s.Army].Hidden) continue; // 매복 중인 적은 안 보임 (R-165)
                // 바라볼 방향: 치는 중이면 대상, 걸으면 걷는 쪽, 아니면 군 앞
                Vector3 look = Vector3.zero;
                bool attacking = s.LastAttackTick >= 0 && _battle.Tick - s.LastAttackTick < _battle.Rules.AttackTicks && (s.LastTargetId >= 0 || s.HitStructure);
                if (attacking) look = s.HitStructure ? ToWorld(s.StrikeAt) - p : _cur[s.LastTargetId] - p; // 성문을 치면 성문 쪽 (R-140)
                else
                {
                    var mv = _cur[i] - _prev[i];
                    var army = _battle.Armies[s.Army];
                    var fa = new Vector3((float)army.Facing.X.ToDisplayDouble(), 0f, (float)army.Facing.Y.ToDisplayDouble());
                    // 장수가 뒤로 가면 (물러나 지휘 · 자리 맞추기) 적 쪽을 본 채 뒷걸음 — 등을 보이면 퇴각처럼 보임 (2026-11-22 사용자). 도망 · 무너짐은 달려 감
                    bool backpedal = s.IsGeneral && !army.GeneralEscaping && !army.GeneralCutOff && !army.Routed && army.Order != CrowdOrders.Retreat && Vector3.Dot(mv, fa) < 0f;
                    if (backpedal) look = fa;
                    else if (mv.sqrMagnitude > 1e-5f) look = mv;
                    else
                    {
                        var f = _battle.Armies[s.Army].Facing;
                        look = new Vector3((float)f.X.ToDisplayDouble(), 0f, (float)f.Y.ToDisplayDouble());
                    }
                }
                look.y = 0f;
                if (look.sqrMagnitude > 1e-6f)
                {
                    float target = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                    _yaw[i] = Mathf.MoveTowardsAngle(_yaw[i], target, TurnDegPerSec * dt);
                }
                var r = Quaternion.Euler(0f, _yaw[i], 0f);
                bool walking = (_cur[i] - _prev[i]).sqrMagnitude > 1e-5f;
                bool ranged = !s.IsGeneral && _battle.Armies[s.Army].Troop.Ranged;
                if (attacking && ranged)
                {
                    // 활 (R-127): 쏘는 순간 몸을 살짝 젖혀 시위를 당겼다 놓는다
                    float ph = Mathf.Clamp01((now - s.LastAttackTick * tickSec) / (_battle.Rules.AttackTicks * tickSec));
                    r = r * Quaternion.Euler(-12f * Mathf.Sin(ph * Mathf.PI), 0f, 0f);
                }
                else if (attacking)
                {
                    // 공격 한 번 (AttackTicks 동안): 앞으로 찌르며 몸을 비틀어 무기를 휘두른다
                    float ph = Mathf.Clamp01((now - s.LastAttackTick * tickSec) / (_battle.Rules.AttackTicks * tickSec));
                    float swing = Mathf.Sin(ph * Mathf.PI);
                    p += r * Vector3.forward * (0.12f * swing);
                    r = r * Quaternion.Euler(10f * swing, 40f * Mathf.Sin(ph * Mathf.PI * 2f), 0f);
                }
                // 다리: 움직인 거리만큼 박자가 가고, 걷기 시작 · 멈출 때 흔들기 세기가 부드럽게 오르내린다
                float speed = (_cur[i] - _prev[i]).magnitude / Mathf.Max(1e-4f, tickSec);
                // 돌격(R-126)으로 빠르면 달리기: 다리 세기 1.5까지, 몸을 더 숙인다
                float want = walking ? Mathf.Clamp(speed / 1.2f, 0f, 1.5f) : 0f;
                _legAmp[i] = walking ? Mathf.MoveTowards(_legAmp[i], want, dt * 6f) : Mathf.MoveTowards(_legAmp[i], 0f, dt * 4f);
                var bodyRot = r;
                if (!attacking && walking) bodyRot = r * Quaternion.Euler(6f * _legAmp[i] + (speed > 2f ? 8f : 0f), 0f, 0f); // 걸을 때 살짝, 달릴 때 더 앞으로
                // 부딪쳐 밀린 병사: 잠깐 뒤로 젖혀진다
                if (s.ImpactTick >= 0 && s.ImpactTick != s.LastAttackTick)
                {
                    float hit = now - s.ImpactTick * tickSec;
                    if (hit >= 0f && hit < 0.4f) bodyRot = bodyRot * Quaternion.Euler(-22f * Mathf.Sin(hit / 0.4f * Mathf.PI), 0f, 0f);
                }
                p.y = climbing ? p.y : standY;
                if (!s.IsGeneral && _effects.Thrown(i, now, out float lift, out float spin))
                {
                    // 기병 돌격에 맞아 날아감: 몸 가운데를 축으로 공중에서 한 바퀴 (통째 모양 — 다리를 따로 흔들지 않음)
                    var tumble = r * Quaternion.Euler(spin, 0f, 0f);
                    SoldierBatch(s, s.Team, 1).Add(p + Vector3.up * (lift + 0.4f) - tumble * Vector3.up * 0.4f, tumble);
                    continue;
                }
                if (!s.IsGeneral) AddMark(s, p, _yaw[i], _battle.Armies[s.Army].Troop.Mounted, now);
                if (s.IsGeneral)
                {
                    // 말: 다리 넷을 따로 — 앞 둘 · 뒤 둘이 번갈아 (달리는 말), 몸은 걸음에 맞춰 앞뒤로 살짝 출렁 (위아래로 튀지 않음)
                    float walkedG = _stride[i] - (1f - alpha) * (_cur[i] - _prev[i]).magnitude;
                    float gph = walkedG / HorseStride * Mathf.PI * 2f;
                    float amp = Mathf.Min(1f, _legAmp[i]);
                    var yawRot = Quaternion.Euler(0f, _yaw[i], 0f);
                    var horseRot = yawRot * Quaternion.Euler(4f * Mathf.Sin(gph * 2f) * amp, 0f, 0f);
                    var ga = _battle.Armies[s.Army];
                    if (ga.GeneralPulledBack && !ga.GeneralEscaping && !attacking)
                    {
                        // 지휘 동작: 2.4초마다 0.6초 동안 말이 앞발을 들 듯 몸을 젖힘
                        float cyc = (now + s.Id * 0.37f) % 2.4f;
                        if (cyc < 0.6f) horseRot = horseRot * Quaternion.Euler(-12f * Mathf.Sin(cyc / 0.6f * Mathf.PI), 0f, 0f);
                    }
                    GeneralBatch(s, false).Add(p, horseRot);
                    var glook = GeneralLookOf(ga);
                    bool partsHorse = glook != null && glook.UsesParts;
                    var hl = partsHorse ? HorseLegsFor(glook, true, ally) : ally ? _allyHorseLegs : _enemyHorseLegs;
                    var gm = Matrix4x4.TRS(p, horseRot, Vector3.one * GeneralModelScale);
                    for (int k = 0; k < 4; k++)
                    {
                        bool front = k < 2;
                        float sw = Mathf.Sin(gph + (front ? 0f : Mathf.PI) + (k % 2 == 0 ? 0f : 0.5f)) * HorseSwingDeg * amp;
                        hl.Matrices.Add(gm * Matrix4x4.TRS(partsHorse ? LookMeshes.HorseLegAt(k, true) : SoldierMeshes.HorseLegAt(k), Quaternion.Euler(sw, 0f, 0f), Vector3.one));
                    }
                    continue;
                }
                SoldierBatch(s, s.Team, 0).Add(p, bodyRot);
                float walked = _stride[i] - (1f - alpha) * (_cur[i] - _prev[i]).magnitude; // 틱 사이도 이어서
                if (_battle.Armies[s.Army].Troop.Mounted)
                {
                    // 기병 말 다리 넷 (앞 둘 · 뒤 둘 번갈아)
                    float cph = walked / CavStride * Mathf.PI * 2f + i * 0.9f;
                    float camp = Mathf.Min(1.2f, _legAmp[i]);
                    var clook = LookOf(_battle.Armies[s.Army]);
                    bool partsCav = PartsLook(_battle.Armies[s.Army]);
                    var cl = partsCav ? HorseLegsFor(clook, false, ally) : ally ? _allyCavLegs : _enemyCavLegs;
                    var cm = Matrix4x4.TRS(p, bodyRot, Vector3.one * ModelScale);
                    for (int k = 0; k < 4; k++)
                    {
                        float sw = Mathf.Sin(cph + (k < 2 ? 0f : Mathf.PI) + (k % 2 == 0 ? 0f : 0.5f)) * CavSwingDeg * camp;
                        cl.Matrices.Add(cm * Matrix4x4.TRS(partsCav ? LookMeshes.HorseLegAt(k, false) : SoldierMeshes.CavalryLegAt(k), Quaternion.Euler(sw, 0f, 0f), Vector3.one));
                    }
                    continue;
                }
                float step = walked / StrideLength * Mathf.PI * 2f + i * 0.7f;
                float swingL = Mathf.Sin(step) * LegSwingDeg * _legAmp[i];
                if (attacking) swingL = Mathf.Lerp(swingL, 18f, 0.6f); // 칠 때 한 발 앞으로 디딤
                var legs = LegsFor(s);
                var baseM = Matrix4x4.TRS(p, Quaternion.Euler(0f, _yaw[i], 0f), Vector3.one * ModelScale);
                legs.Matrices.Add(baseM * Matrix4x4.TRS(new Vector3(-SoldierMeshes.HipSide, SoldierMeshes.HipHeight, 0f), Quaternion.Euler(swingL, 0f, 0f), Vector3.one));
                legs.Matrices.Add(baseM * Matrix4x4.TRS(new Vector3(SoldierMeshes.HipSide, SoldierMeshes.HipHeight, 0f), Quaternion.Euler(attacking ? -12f : -swingL, 0f, 0f), Vector3.one));
            }
            DrawArrows(now, tickSec);
            DrawSiege(now);
            DrawField(now);
            DrawRings(alpha);
            SyncOverviewLines();
            DrawFlagRing();
            // 흔들림: 카메라를 제자리로 맞춘 뒤 조금 흔든다 (금방 잦아듦)
            Rig.Refresh();
            if (_shake > 0.001f)
            {
                Rig.Camera.transform.position += new Vector3(Mathf.Sin(now * 71f), Mathf.Sin(now * 53f) * 0.5f, Mathf.Cos(now * 67f)) * _shake;
                _shake = Mathf.MoveTowards(_shake, 0f, dt * 0.5f);
            }
            var cam = Rig.Camera;
            _effects.Draw(now, alpha); // 꽂힌 화살을 화살 묶음에 더하므로 묶음을 그리기 전에
            DrawGates(cam);
            Ground.Draw(cam);
            foreach (var b in _allBatches) b.Draw(cam);
        }

        public void Destroy()
        {
            Ground?.Destroy();
            _effects.Destroy();
            Object.Destroy(_root);
            foreach (var o in _owned) if (o != null) Object.Destroy(o);
        }

        private T Own<T>(T o) where T : Object { _owned.Add(o); return o; }

        /// <summary>몸 · 투구 · 다리 · 갑옷은 편 색(밝게 · 어둡게), 얼굴만 살색, 무기는 쇠색 — 멀리서도 한 덩어리 편 색.</summary>
        private InstanceBatch Batch(Mesh mesh, Color team, Color dark, float scale = ModelScale, bool ash = false)
        {
            var parts = SoldierMeshes.PartsOf(mesh);
            var mats = new Material[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                Color c = parts[i] == SoldierMeshes.Skin ? (team == DeadWhite ? DeadWhite : SoldierMeshes.SkinColor)
                    : parts[i] == SoldierMeshes.Metal ? (team == DeadWhite ? DeadWhite : SoldierMeshes.MetalColor)
                    : parts[i] == SoldierMeshes.Dark || parts[i] == SoldierMeshes.Horse ? dark
                    : team;
                if (ash) c = Ashen(c);
                var m = Own(NewMaterial(c));
                m.enableInstancing = true;
                mats[i] = m;
            }
            return new InstanceBatch(mesh, mats, Matrix4x4.Scale(Vector3.one * scale));
        }

        /// <summary>잿빛으로 (쓰러져 누운 병사): 원래 색이 조금만 남는다.</summary>
        private static Color Ashen(Color c) => Color.Lerp(c, Ash, 0.72f);

        /// <summary>부대 겉모습 (처음 한 번 정함, R-149).</summary>
        private SoldierLook LookOf(CrowdArmy a)
        {
            if (_armyLooks.TryGetValue(a.Id, out var l)) return l;
            l = LookFor?.Invoke(a) ?? new SoldierLook();
            _armyLooks[a.Id] = l;
            return l;
        }

        /// <summary>
        /// 병사 몸 묶음 (R-149): 병종 · 겉모습(모양 · 색) · 편마다. kind 0 다리 뺀 몸 · 1 통째 · 2 하얀 통째 · 3 잿빛 통째, team 2 = 하양 (쓰러질 때 번쩍).
        /// 색이 없는 부위는 편 색 · 편의 어두운 색 — 아무것도 안 입으면 예전과 같은 색.
        /// </summary>
        private InstanceBatch SoldierBatch(CrowdSoldier s, int team, int kind)
        {
            if (_soldierBatchOf.TryGetValue((s.Army, team, kind), out var hit)) return hit;
            hit = FindSoldierBatch(s, team, kind);
            _soldierBatchOf[(s.Army, team, kind)] = hit;
            return hit;
        }

        private InstanceBatch FindSoldierBatch(CrowdSoldier s, int team, int kind)
        {
            var a = _battle.Armies[s.Army];
            if (!PartsLook(a)) return TroopBatch(a.Troop.BaseId, team, kind); // 사람이 아닌 병종 (투석기 · 배) · 부품 목록 없음 = 예전 모양
            var look = LookOf(a);
            string key = "s|" + s.Team + "|" + team + "|" + kind + "|" + look.Key;
            if (_lookBatches.TryGetValue(key, out var b)) return b;
            b = LookBatch(LookMeshes.Body(look, kind != 0), look, s.Team, kind == WhiteKind || team == WhiteKind, ModelScale, kind == AshKind);
            _lookBatches[key] = b;
            return b;
        }

        /// <summary>부품 겉모습 (R-150)으로 그리는 부대: 사람 병종이고 부품 목록이 있음.</summary>
        private bool PartsLook(CrowdArmy a) { var l = LookOf(a); return l.UsesParts && l.Person; }

        /// <summary>부품 메시의 재질 묶음: 색 자리마다 겉모습의 색 (편 색 · 편의 어두운 색이 기본).</summary>
        private InstanceBatch LookBatch(Mesh mesh, SoldierLook look, int side, bool white, float scale, bool ash = false)
        {
            Color teamC = side == CrowdBattle.Ally ? AllyColor : EnemyColor, darkC = side == CrowdBattle.Ally ? AllyDark : EnemyDark;
            var slots = LookMeshes.ColorsOf(mesh);
            var mats = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                var c = white ? DeadWhite : look.ColorFor(slots[i], teamC, darkC);
                var m = Own(NewMaterial(ash ? Ashen(c) : c));
                m.enableInstancing = true;
                mats[i] = m;
            }
            var b = new InstanceBatch(mesh, mats, Matrix4x4.Scale(Vector3.one * scale));
            _allBatches.Add(b);
            return b;
        }

        /// <summary>장수 겉모습 (처음 한 번 정함). 정하는 쪽이 없으면 null (예전 흰 말 장수).</summary>
        private SoldierLook GeneralLookOf(CrowdArmy a)
        {
            if (_generalLooks.TryGetValue(a.Id, out var l)) return l;
            l = GeneralLookFor?.Invoke(a);
            _generalLooks[a.Id] = l;
            return l;
        }

        /// <summary>장수 몸 + 말 (다리 뺌, whole = 다리까지 — 쓰러질 때).</summary>
        private InstanceBatch GeneralBatch(CrowdSoldier s, bool whole)
        {
            if (_generalBatchOf.TryGetValue((s.Army, whole), out var hit)) return hit;
            hit = FindGeneralBatch(s, whole);
            _generalBatchOf[(s.Army, whole)] = hit;
            return hit;
        }

        private InstanceBatch FindGeneralBatch(CrowdSoldier s, bool whole)
        {
            var a = _battle.Armies[s.Army];
            var look = GeneralLookOf(a);
            if (look == null || !look.UsesParts) return s.Team == CrowdBattle.Ally ? _allyGeneral : _enemyGeneral;
            string key = "g|" + s.Team + "|" + (whole ? 1 : 0) + "|" + look.Key;
            if (_lookBatches.TryGetValue(key, out var b)) return b;
            b = LookBatch(LookMeshes.Body(look, whole), look, s.Team, false, GeneralModelScale);
            _lookBatches[key] = b;
            return b;
        }

        /// <summary>
        /// 병사 머리 위 상태 표시 (R-152, 2026-11-25 사용자): 보통이면 없음, 상태가 있으면 MarkEvery명 중 하나만 (패닉은 모두), 카메라가 멀면 끔.
        /// 모양 · 애니메이션은 <see cref="MarkIcons"/>.
        /// </summary>
        private void AddMark(CrowdSoldier s, Vector3 p, float yaw, bool mounted, float now)
        {
            int mark = _battle.MarkOf(s);
            if (mark == CrowdBattle.Marks.None || Rig.Distance > MarkMaxDistance) return;
            if (mark != CrowdBattle.Marks.Panic && s.Id % MarkEvery != 0) return;
            var head = p + Vector3.up * ((mounted ? 0.58f : 0.46f) * ModelScale);
            var m = MarkIcons.Pose(mark, head, Rig.Camera.transform.rotation, yaw, now, s.Id * 0.137f, MarkScale, out bool alt);
            MarkBatch(mark, alt).Matrices.Add(m);
        }

        private InstanceBatch MarkBatch(int mark, bool alt)
        {
            int k = mark * 2 + (alt ? 1 : 0);
            if (_markBatches[k] != null) return _markBatches[k];
            var (main, second) = MarkIcons.ColorsOf(mark);
            var mat = Own(NewMaterial(alt ? second : main));
            mat.enableInstancing = true;
            if (mat.HasProperty("_EmissionColor")) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", (alt ? second : main) * 0.6f); } // 그늘에서도 또렷하게
            var b = new InstanceBatch(MarkIcons.Of(mark), new[] { mat }, Matrix4x4.identity);
            _markBatches[k] = b;
            _allBatches.Add(b);
            return b;
        }

        /// <summary>말 다리 묶음 (말 색 · 발굽), 행렬을 직접 넣음.</summary>
        private InstanceBatch HorseLegsFor(SoldierLook look, bool general, bool ally)
        {
            if (_horseLegsOf.TryGetValue((look, general, ally), out var hit)) return hit;
            hit = FindHorseLegs(look, general, ally);
            _horseLegsOf[(look, general, ally)] = hit;
            return hit;
        }

        private InstanceBatch FindHorseLegs(SoldierLook look, bool general, bool ally)
        {
            var mesh = LookMeshes.HorseLeg(general);
            Color team = ally ? AllyColor : EnemyColor, dark = ally ? AllyDark : EnemyDark;
            string key = (general ? "g" : "s") + ColorUtility.ToHtmlStringRGB(look.ColorFor("horse", team, dark));
            if (_horseLegBatches.TryGetValue(key, out var b)) return b;
            var slots = LookMeshes.ColorsOf(mesh);
            var mats = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                var m = Own(NewMaterial(look.ColorFor(slots[i], team, dark)));
                m.enableInstancing = true;
                mats[i] = m;
            }
            b = new InstanceBatch(mesh, mats, Matrix4x4.identity);
            _horseLegBatches[key] = b;
            _allBatches.Add(b);
            return b;
        }

        /// <summary>걷는 다리 묶음: 겉모습의 다리 색 (없으면 편의 어두운 색).</summary>
        private InstanceBatch LegsFor(CrowdSoldier s)
        {
            if (_legsOf.TryGetValue(s.Army, out var hit)) return hit;
            hit = FindLegs(s);
            _legsOf[s.Army] = hit;
            return hit;
        }

        private InstanceBatch FindLegs(CrowdSoldier s)
        {
            var look = LookOf(_battle.Armies[s.Army]);
            if (!look.Legs.HasValue) return s.Team == CrowdBattle.Ally ? _allyLegs : _enemyLegs;
            string key = ColorUtility.ToHtmlStringRGB(look.Legs.Value);
            if (_legBatches.TryGetValue(key, out var b)) return b;
            b = LegBatch(SoldierMeshes.Leg(), look.Legs.Value);
            _legBatches[key] = b;
            _allBatches.Add(b);
            return b;
        }

        /// <summary>병종 모양 묶음 (kind 0 다리 뺀 몸 · 1 통째 · 2 하얀 통째, team 2 = 하양).</summary>
        private InstanceBatch TroopBatch(string troop, int team, int kind)
        {
            if (_troopBatches.TryGetValue((troop, team, kind), out var b)) return b;
            var mesh = SoldierMeshes.For(troop, legs: kind != 0);
            b = kind == WhiteKind || team == WhiteKind ? Batch(mesh, DeadWhite, DeadWhite)
                : team == CrowdBattle.Ally ? Batch(mesh, AllyColor, AllyDark, ash: kind == AshKind) : Batch(mesh, EnemyColor, EnemyDark, ash: kind == AshKind);
            _troopBatches[(troop, team, kind)] = b;
            _allBatches.Add(b);
            return b;
        }

        /// <summary>화살 (R-127): 쏜 자리 → 쏠 때 대상 자리로 포물선, 날아가는 쪽을 본다.</summary>
        /// <summary>공성 (R-145): 사다리 (발 → 꼭대기, 두 기둥 + 가로대), 충차 (사람이 넉넉하면 성문 앞 통나무가 앞뒤로).</summary>
        private void DrawSiege(float now)
        {
            foreach (var l in _battle.Ladders)
            {
                var foot = ToWorld(l.Foot);
                var top = ToWorld(l.Top) + Vector3.up * 0.3f;
                var dir = top - foot;
                float len = dir.magnitude;
                if (len < 0.01f) continue;
                var rot = Quaternion.LookRotation(dir);
                var side = rot * Vector3.right * 0.22f;
                foreach (var sgn in new[] { -1f, 1f })
                    _woodBatch.Matrices.Add(Matrix4x4.TRS((foot + top) / 2f + side * sgn, rot, new Vector3(0.06f, 0.06f, len)));
                for (float k = 0.4f; k < len; k += 0.45f)
                    _woodBatch.Matrices.Add(Matrix4x4.TRS(foot + dir * (k / len), rot, new Vector3(0.46f, 0.05f, 0.05f)));
            }
            foreach (var a in _battle.Armies)
            {
                if (a.SiegeTask != Game.Battle.Model.Crowd.SiegeTasks.Ram || !_battle.SiegeActive) continue;
                foreach (var g in _battle.Gates)
                {
                    if (g.Open || !_battle.RamManned(a, g)) continue;
                    var inward = new Vector3((float)g.Inward.X.ToDisplayDouble(), 0f, (float)g.Inward.Y.ToDisplayDouble());
                    float push = 0.25f * Mathf.Sin(now * 5f);
                    var c = ToWorld(g.Center) - inward * (1.6f - push) + Vector3.up * 0.7f;
                    _woodBatch.Matrices.Add(Matrix4x4.TRS(c, Quaternion.LookRotation(inward), new Vector3(0.5f, 0.5f, 2.6f)));
                }
            }
        }

        private void DrawArrows(float now, float tickSec)
        {
            foreach (var a in _battle.Arrows)
            {
                if (a.IsStone)
                {
                    // 돌 (R-145): 성벽 위에서 아래로 떨어짐
                    float s0 = a.FireTick * tickSec, s1 = a.ArriveTick * tickSec;
                    float v = Mathf.Clamp01((now - s0) / Mathf.Max(0.01f, s1 - s0));
                    var top = ToWorld(a.From) + Vector3.up * 1.2f;
                    var bottom = ToWorld(a.To) + Vector3.up * 0.3f;
                    var sp = Vector3.Lerp(top, bottom, v) + Vector3.up * (0.6f * v * (1f - v));
                    _stoneBatch.Matrices.Add(Matrix4x4.TRS(sp, Quaternion.Euler(v * 300f, v * 200f, 0f), Vector3.one * 0.32f));
                    continue;
                }
                float t0 = a.FireTick * tickSec, t1 = a.ArriveTick * tickSec;
                float u = Mathf.Clamp01((now - t0) / Mathf.Max(0.01f, t1 - t0));
                if (u >= 1f) continue; // 닿은 화살은 꽂힌 화살로 (CrowdEffects)
                ArrowEnds(a, out var from, out var to);
                var dir = Arc(from, to, Mathf.Min(1f, u + 0.02f)) - Arc(from, to, Mathf.Max(0f, u - 0.02f));
                if (dir.sqrMagnitude < 1e-6f) continue;
                AddArrow(Arc(from, to, u), Quaternion.LookRotation(dir));
            }
        }

        /// <summary>화살 하나 (나는 중 · 꽂힌 것 공통).</summary>
        public void AddArrow(Vector3 at, Quaternion turn) => _arrowBatch.Matrices.Add(Matrix4x4.TRS(at, turn, new Vector3(0.04f, 0.04f, 0.5f)));

        /// <summary>화살이 떠난 곳 · 닿는 곳 (월드).</summary>
        public void ArrowEnds(CrowdArrow a, out Vector3 from, out Vector3 to)
        {
            from = ToWorld(a.From) + Vector3.up * 0.4f;
            to = ToWorld(a.To) + Vector3.up * 0.2f;
        }

        /// <summary>화살 포물선 위 한 점 (u 0~1): 멀수록 높이 난다.</summary>
        public static Vector3 Arc(Vector3 from, Vector3 to, float u) =>
            Vector3.Lerp(from, to, u) + Vector3.up * (4f * (0.6f + Vector3.Distance(from, to) * 0.18f) * u * (1f - u));

        // ---- 효과가 읽는 병사 자리 (번호 = CrowdSoldier.Id) ----
        /// <summary>지금 틱 자리.</summary>
        public Vector3 At(int soldier) => _cur[soldier];
        /// <summary>화면에 그린 자리 (틱 사이를 이음).</summary>
        public Vector3 Shown(int soldier, float alpha) => Vector3.Lerp(_prev[soldier], _cur[soldier], alpha);
        /// <summary>이번 틱에 움직인 만큼 · 빠르기 (칸/초).</summary>
        public Vector3 StepOf(int soldier) => _cur[soldier] - _prev[soldier];
        public float SpeedOf(int soldier, float tickSec) => StepOf(soldier).magnitude / Mathf.Max(1e-4f, tickSec);

        /// <summary>대열 주위 고리 반지름.</summary>
        private static float RadiusOf(CrowdArmy a) => (float)Game.Foundation.Math.Fix.Max(a.HalfWidth, a.HalfDepth).ToDisplayDouble() + 0.9f;

        /// <summary>
        /// 부대 가운데 (화면): 틱 사이를 이은 병사 위치의 평균 — 규칙 위치(틱마다 건너뜀)로 잡으면 고리가 덜컥거린다 (2026-11-21 사용자 폰).
        /// </summary>
        public Vector3 ShownCenter(CrowdArmy a, float alpha)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var s in a.Soldiers)
                if (s.Alive && !s.IsGeneral && s.Id < _cur.Length) { sum += Vector3.Lerp(_prev[s.Id], _cur[s.Id], alpha); n++; }
            if (n > 0) return sum / n;
            return GeneralShown(a, alpha);
        }

        /// <summary>
        /// 이름표 자리: 화면에 그린 장수 (틱 사이를 이은 곳 — 틱 위치를 따르면 1초 10번 툭툭 끊겨 덜렁거림, 2026-11-22 사용자 영상),
        /// 장수가 없으면 병사 가운데에 가장 가까운 살아 있는 병사 — 병사가 좌우로 갈라지면 평균 자리는 빈 땅 · 적 무리 한가운데라
        /// 장수 없는 이름표가 적 속에 떠 "장수가 땅속에서 싸우는" 것처럼 보였음 (2026-12-02 사용자 영상).
        /// </summary>
        public Vector3 TagAnchor(CrowdArmy a)
        {
            if (a.General.Alive) return GeneralShown(a, _lastAlpha);
            var c = ShownCenter(a, _lastAlpha);
            Vector3 best = c;
            float bd = float.MaxValue;
            foreach (var s in a.Soldiers)
            {
                if (!s.Alive || s.IsGeneral || s.Id >= _cur.Length) continue;
                var p = Vector3.Lerp(_prev[s.Id], _cur[s.Id], _lastAlpha);
                float d = (p - c).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }
        private float _lastAlpha = 1f;

        private Vector3 GeneralShown(CrowdArmy a, float alpha) =>
            a.General.Id < _cur.Length ? Vector3.Lerp(_prev[a.General.Id], _cur[a.General.Id], alpha) : ToWorld(a.Centroid());

        private void DrawRings(float alpha)
        {
            int sel = 0, goal = 0, path = 0;
            if (Trail.Count >= 2) Polyline(PathLine(path++), Trail); // 그리는 중인 길
            var targeted = new HashSet<int>();
            foreach (var a in _battle.Armies)
            {
                if (a.Team != CrowdBattle.Ally || !_battle.Standing(a)) continue;
                bool chosen = SelectAll ? a.Leading : a.Id == SelectedArmy;
                if (!chosen) continue;
                Circle(Pooled(_selRings, sel++, "SelectRing", new Color(1f, 0.85f, 0.25f, 0.45f), 0.09f), ShownCenter(a, alpha), RadiusOf(a)); // 옅게 (2026-11-27 사용자 "색이 너무 진해")
                // 목표: 이동 = 그 땅에 작은 고리, 공격 = 대상 부대 둘레 (같은 대상은 한 번만)
                if (a.Order == CrowdOrders.Move)
                {
                    // 남은 길: 부대 → 목표 → 경유 지점들 (지나간 곳은 지워짐), 끝에 고리
                    _pts.Clear();
                    _pts.Add(ShownCenter(a, alpha));
                    _pts.Add(ToWorld(a.OrderPoint));
                    foreach (var w in a.Waypoints) _pts.Add(ToWorld(w));
                    Polyline(PathLine(path++), _pts);
                    Circle(Pooled(_goalRings, goal++, "GoalRing", Color.white, 0.08f), _pts[_pts.Count - 1], 0.6f);
                    if (a.Waypoints.Count <= CrowdBattle.MaxWaypoints)
                        foreach (var w in a.Waypoints) Circle(Pooled(_goalRings, goal++, "GoalRing", Color.white, 0.08f), ToWorld(w), 0.4f); // 예약 경유 지점 (R-129)
                    if (a.PathThenAttack >= 0 && targeted.Add(a.PathThenAttack))
                    {
                        var t = _battle.Armies[a.PathThenAttack];
                        Circle(Pooled(_goalRings, goal++, "GoalRing", new Color(1f, 0.55f, 0.45f), 0.08f), ShownCenter(t, alpha), RadiusOf(t));
                    }
                }
                else if (a.Order == CrowdOrders.Attack && a.OrderTarget >= 0 && targeted.Add(a.OrderTarget))
                {
                    var t = _battle.Armies[a.OrderTarget];
                    Circle(Pooled(_goalRings, goal++, "GoalRing", Color.white, 0.08f), ShownCenter(t, alpha), RadiusOf(t));
                }
            }
            // 스킬 (R-130): 쓴 순간 부대 둘레로 퍼지는 고리 (0.8초), 화살비는 떨어질 때까지 그 자리 붉은 고리
            int fx = 0;
            float tickSec = (float)_battle.Rules.TickSeconds.ToDisplayDouble();
            float now = (_battle.Tick + alpha) * tickSec;
            foreach (var ev in _battle.SkillEvents)
            {
                if (CrowdBattle.IsAreaSkill(ev.Skill))
                {
                    if (now > ev.LandTick * tickSec + 0.3f) continue;
                    float rad = (float)_battle.AreaRadius(ev.Skill).ToDisplayDouble();
                    Circle(Pooled(_fxRings, fx++, "SkillRing", new Color(0.95f, 0.3f, 0.2f), 0.1f), ToWorld(ev.Point), rad);
                    continue;
                }
                float age = now - ev.Tick * tickSec;
                var army = _battle.Armies[ev.Army];
                if (ev.Skill == CrowdBattle.Insight && army.Team == CrowdBattle.Ally)
                {
                    // 간파 (R-205): 쓴 자리에서 닿는 거리까지 1.2초 동안 퍼지는 노란 고리
                    if (age < 0f || age > 1.6f) continue;
                    float reach = (float)_battle.InsightRadius(army).ToDisplayDouble() * Mathf.Clamp01(age / 1.2f);
                    Circle(Pooled(_fxRings, fx++, "SkillRing", new Color(1f, 0.92f, 0.4f), 0.16f), ToWorld(ev.Point), Mathf.Max(0.2f, reach));
                    continue;
                }
                if (age < 0f || age > 0.8f) continue;
                Circle(Pooled(_fxRings, fx++, "SkillRing", new Color(1f, 0.92f, 0.4f), 0.14f * (1f - age / 0.8f) + 0.02f), ShownCenter(army, alpha), RadiusOf(army) * (0.6f + age * 1.2f));
            }
            // 간파로 드러난 것 (R-205): 4초 동안 깜박이는 고리
            bool Fresh(int tick) { float t = now - tick * tickSec; return tick >= 0 && t >= 0f && t < 4f && Mathf.Repeat(t, 0.8f) < 0.55f; }
            foreach (var a in _battle.Armies)
                if (a.Team != CrowdBattle.Ally && _battle.Standing(a) && Fresh(a.SpottedTick))
                    Circle(Pooled(_fxRings, fx++, "SkillRing", new Color(1f, 0.92f, 0.4f), 0.14f), ShownCenter(a, alpha), RadiusOf(a) + 0.4f);
            foreach (var t in _battle.Traps)
                if (t.Team != CrowdBattle.Ally && Fresh(t.SpottedTick))
                    Circle(Pooled(_fxRings, fx++, "SkillRing", new Color(1f, 0.92f, 0.4f), 0.14f), ToWorld(t.Pos), (float)_battle.Rules.TrapRadius.ToDisplayDouble() + 0.5f);
            // 전체 보기 (2026-12-03): 부대마다 진영 색 굵은 고리 (매복 중인 적은 빼고)
            int va = 0, ve = 0;
            if (Rig.Overview)
                foreach (var a in _battle.Armies)
                {
                    if (!_battle.Standing(a) || (a.Team != CrowdBattle.Ally && a.Hidden)) continue;
                    bool mine = a.Team == CrowdBattle.Ally;
                    var line = mine ? Pooled(_viewAlly, va++, "ViewAlly", new Color(0.35f, 0.62f, 1f, 0.95f), 0.25f) : Pooled(_viewEnemy, ve++, "ViewEnemy", new Color(1f, 0.35f, 0.3f, 0.95f), 0.25f); // 0.7 → 0.25 (2026-12-06 "너무 커")
                    Circle(line, ShownCenter(a, alpha), RadiusOf(a) + 0.3f);
                }
            for (int i = va; i < _viewAlly.Count; i++) _viewAlly[i].gameObject.SetActive(false);
            for (int i = ve; i < _viewEnemy.Count; i++) _viewEnemy[i].gameObject.SetActive(false);
            for (int i = fx; i < _fxRings.Count; i++) _fxRings[i].gameObject.SetActive(false);
            for (int i = sel; i < _selRings.Count; i++) _selRings[i].gameObject.SetActive(false);
            for (int i = goal; i < _goalRings.Count; i++) _goalRings[i].gameObject.SetActive(false);
            for (int i = path; i < _pathLines.Count; i++) _pathLines[i].gameObject.SetActive(false);
        }

        private LineRenderer Pooled(List<LineRenderer> pool, int index, string name, Color color, float width)
        {
            while (pool.Count <= index) pool.Add(Ring(name, color, width));
            var line = pool[index];
            if (!line.gameObject.activeSelf) line.gameObject.SetActive(true);
            return line;
        }

        private LineRenderer PathLine(int index)
        {
            var line = Pooled(_pathLines, index, "PathLine", new Color(1f, 1f, 1f, 0.9f), 0.12f);
            line.loop = false;
            return line;
        }

        private static void Polyline(LineRenderer line, List<Vector3> pts)
        {
            line.positionCount = pts.Count;
            for (int i = 0; i < pts.Count; i++) line.SetPosition(i, pts[i] + new Vector3(0f, 0.07f, 0f));
        }

        private void Circle(LineRenderer line, Vector3 c, float radius)
        {
            for (int i = 0; i < RingSegments; i++)
            {
                float t = i / (float)RingSegments * Mathf.PI * 2f;
                float px = c.x + Mathf.Cos(t) * radius, pz = c.z + Mathf.Sin(t) * radius;
                line.SetPosition(i, new Vector3(px, Ground.StandHeight(px, pz) + 0.1f, pz)); // 땅 높낮이를 따라 (R-133)
            }
        }

        private LineRenderer Ring(string name, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var line = go.AddComponent<LineRenderer>();
            var tpl = Resources.Load<Material>("Materials/GameUnlit");
            var mat = Own(tpl != null ? new Material(tpl) : NewMaterial(color));
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (color.a < 0.99f) Transparent(mat);
            line.sharedMaterial = mat;
            line.widthMultiplier = width * _lineScale; // 전체 보기 중에 새로 생긴 선도 굵게
            line.loop = true;
            line.useWorldSpace = true;
            line.positionCount = RingSegments;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            go.SetActive(false);
            return line;
        }

        /// <summary>반투명으로 (URP Unlit · Lit 공통 값): 알파 섞기 · 깊이 쓰기 끔 · 투명 순서.</summary>
        private static void Transparent(Material mat)
        {
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        /// <summary>다리 묶음: 행렬을 직접 넣는다 (모델 크기 · 엉덩이 위치 · 흔들기를 곱한 것).</summary>
        private InstanceBatch LegBatch(Mesh leg, Color dark)
        {
            var m = Own(NewMaterial(dark));
            m.enableInstancing = true;
            return new InstanceBatch(leg, new[] { m }, Matrix4x4.identity);
        }

        private static Material _template;

        public static Material NewMaterial(Color color)
        {
            if (_template == null) _template = Resources.Load<Material>("Materials/GameLit");
            if (_template == null && GraphicsSettings.defaultRenderPipeline != null) _template = GraphicsSettings.defaultRenderPipeline.defaultMaterial;
            var m = _template != null ? new Material(_template) : new Material(Game.Unity.UI.Ui.LitShader());
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            m.mainTexture = null;
            return m;
        }
    }
}
