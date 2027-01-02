using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Game.Unity.UI
{
    /// <summary>
    /// 스킬 아이콘 (2027-01-02 사용자, 장수 카드 스킬 탭): "ico.sk.&lt;스킬 id&gt;". 칸 24 × 24, 도형을 차례로 겹쳐 그린다.
    /// P 경로 (M · L · Q · Z, 겹친 고리는 구멍) · P@k,x,y 줄이고 옮긴 경로 · B 네모 x y w h · E 타원 cx cy rx ry · R 고리 (+ 두께)
    /// S 선 x0 y0 x1 y1 두께 · A 화살 (+ 촉 크기) · L 두께 + 이은 점들. 스킬을 더하면 여기에 한 줄 (없으면 별 그림).
    /// </summary>
    public static partial class SegmentArt
    {
        public const string SkillPrefix = "ico.sk.";

        /// <summary>그 스킬의 아이콘 (그림이 없으면 별).</summary>
        public static Sprite SkillIcon(string skillId) => Icon(SkillShapes.ContainsKey(skillId) ? SkillPrefix + skillId : "ico.skill");

        private static readonly Dictionary<string, string[]> SkillShapes = new Dictionary<string, string[]>
        {
            ["reveal"] = new[] { "P M1 12 Q12 0 23 12 Q12 24 1 12Z M12 7.4 Q16.6 7.4 16.6 12 Q16.6 16.6 12 16.6 Q7.4 16.6 7.4 12 Q7.4 7.4 12 7.4Z", "E 12 12 2.3 2.3" }, // 간파
            ["ambush"] = new[] { "P M2 20 Q0.5 13 6 12 Q6 4.5 12 4.5 Q18 4.5 18 12 Q23.5 13 22 20Z M7 13.2 L11 15.2 L7.6 16.6Z M17 13.2 L13 15.2 L16.4 16.6Z" }, // 복병
            ["fireAttack"] = new[] { "P M12 1 Q13 6 17 9 Q20 12 19 16 Q18 22 12 23 Q6 22 5 16 Q5 12 8 9.5 Q8.5 12 10 12.5 Q9.5 6 12 1Z M12 13 Q15 16 14.5 18.5 Q14 21 12 21 Q9.8 21 9.5 18.5 Q9.5 16 12 13Z" }, // 화계
            ["arrowRain"] = new[] { "A 9 1 4 14 1.5 5", "A 15.5 2 10.5 18 1.5 5", "A 21.5 6 17 21.5 1.5 5" }, // 화살비
            ["rally"] = new[] { "P M3.5 9 L20.5 9 L18.8 20.5 Q12 23 5.2 20.5Z M6 11.5 L10 19 L12 12.5 L14 19 L18 11.5 L14 16 L12 11.5 L10 16Z", "S 3 2 10 7 1.8", "S 21 2 14 7 1.8" }, // 고무
            ["regroup"] = new[] { "A 2 2 9.5 9.5 2 5.5", "A 22 2 14.5 9.5 2 5.5", "A 2 22 9.5 14.5 2 5.5", "A 22 22 14.5 14.5 2 5.5" }, // 재정비
            ["warCry"] = new[] { "P M2 9.5 L7.5 9.5 L16.5 4 L16.5 20 L7.5 14.5 L2 14.5Z", "P M4.5 15.5 L8 15.5 L9 21 L6 21Z", "S 18.6 8 22 5.8 1.7", "S 19 12 23 12 1.7", "S 18.6 16 22 18.2 1.7" }, // 돌격 함성
            ["taunt"] = new[] { "P M2 2.5 L22 2.5 L22 17 L12.5 17 L7 22.5 L7.5 17 L2 17Z M10.8 5 L13.2 5 L12.8 11.3 L11.2 11.3Z M10.9 12.6 L13.1 12.6 L13.1 14.8 L10.9 14.8Z" }, // 도발
            ["challenge"] = new[] { "S 5 19 20.5 3.5 2.4", "S 5.2 13.8 10.2 18.8 1.9", "S 2.5 21.5 5 19 3", "S 19 19 3.5 3.5 2.4", "S 18.8 13.8 13.8 18.8 1.9", "S 21.5 21.5 19 19 3" }, // 일기토 신청
            ["confusion"] = new[] { "L 2.1 12.9,12 13.06,12.48 12.94,13.07 12.49,13.62 11.75,13.94 10.83,13.89 9.94,13.38 9.29,12.45 9.09,11.23 9.46,9.93 10.42,8.84 11.86,8.2 13.54,8.24 15.14,9.03 16.34,10.5 16.83,12.45 16.45,14.53 15.16,16.35 13.14,17.53 10.7,17.76 8.28,16.92 6.35,15.08 5.32,12.49 5.46,9.61 6.84,6.94 9.29,5.02 12.43,4.26 15.7,4.89 18.51,6.89 20.3,9.97 20.66,13.62 19.43,17.19 16.77,20.02 13.06,21.54 8.95,21.38" }, // 혼란
            ["holdTheLine"] = new[] { "B 1.5 3 5 4", "B 9.5 3 5 4", "B 17.5 3 5 4", "B 1.5 8 9.8 4", "B 12.7 8 9.8 4", "B 1.5 13.2 5 4", "B 7.5 13.2 9 4", "B 17.5 13.2 5 4", "B 1.5 18.4 9.8 4", "B 12.7 18.4 9.8 4" }, // 철벽
            ["quickFormation"] = new[] { "A 2 5.5 22 5.5 2 6", "A 22 18.5 2 18.5 2 6", "B 3 10 4 4", "B 10 10 4 4", "B 17 10 4 4" }, // 진형 급변
            ["focusFire"] = new[] { "R 12 12 10.5 10.5 2", "R 12 12 6 6 1.8", "E 12 12 2 2" }, // 집중 사격
            ["fireVolley"] = new[] { "S 2.5 21.5 12 12 2", "S 2 16.5 7.5 22 1.6", "P@0.68,7.3,-0.5 M12 1 Q13 6 17 9 Q20 12 19 16 Q18 22 12 23 Q6 22 5 16 Q5 12 8 9.5 Q8.5 12 10 12.5 Q9.5 6 12 1Z M12 13 Q15 16 14.5 18.5 Q14 21 12 21 Q9.8 21 9.5 18.5 Q9.5 16 12 13Z" }, // 화전 일제사격
            ["scoutDispatch"] = new[] { "P M1.5 16.5 L4.5 21 L11.5 16.5 L8.5 12Z", "P M9.3 10.8 L13 16.2 L22.5 11 L17.5 2.5Z" }, // 척후 파견
            ["trap"] = new[] { "B 0.8 6.5 4.2 2.4", "B 19 6.5 4.2 2.4", "P M5.3 20 L7.8 9 L10.3 20Z", "P M9.5 20 L12 9 L14.5 20Z", "P M13.7 20 L16.2 9 L18.7 20Z", "B 3.5 19.5 17 2.6" }, // 함정
            ["rockfall"] = new[] { "P M7.5 10.5 L13.5 8 L19.5 11 L21.5 17 L16 22.5 L8 22.5 L3 17Z M9.5 12.5 L13 11 L10.5 16Z", "S 7 2 7 7 1.7", "S 12.5 1 12.5 5.5 1.7", "S 18 2 18 8 1.7" }, // 낙석
            ["decoy"] = new[] { "B 3.5 1.5 2.2 21", "P M5.7 2.5 L21.5 2.5 L18 8.2 L21.5 14 L5.7 14Z M7.6 4.5 L17.9 4.5 L15.7 8.2 L17.9 12 L7.6 12Z", "E 11.5 8.2 1.5 1.5" }, // 위장 깃발
            ["feignedRetreat"] = new[] { "L 2.6 18.5,21 18.5,9 17.4,5.9 14.5,4 11,4 8.1,5.9 7,9 7,13", "P M1.8 12.5 L12.2 12.5 L7 21Z" }, // 거짓 퇴각
            ["forcedMarch"] = new[] { "P M9 2 L15.5 2 L15.5 12.5 Q17 15 22.5 16 L22.5 20.5 L9 20.5Z", "S 1.5 5 6.5 5 1.8", "S 2.5 11 6.5 11 1.8", "S 1.5 17 6.5 17 1.8" }, // 강행군
            ["stealthMarch"] = new[] { "P M12.5 1.5 Q2 3.5 2 12 Q2 20.5 12.5 22.5 Q7.5 18.5 7.5 12 Q7.5 5.5 12.5 1.5Z", "A 11 12 22.5 12 2.2 6.5" }, // 은밀 행군
            ["spearhead"] = new[] { "P M12 0.8 L19 12.5 L14 10.8 L14 22.5 L10 22.5 L10 10.8 L5 12.5Z", "S 4 16 4 22.5 2", "S 20 16 20 22.5 2" }, // 선두 돌파
            ["discord"] = new[] { "P M10.5 2.5 Q1.5 2.5 1.5 12 Q1.5 21.5 10 21.5 L7.5 15.5 L11 11.5 L8 7.5Z", "P M14 2.5 Q22.5 2.5 22.5 12 Q22.5 21.5 13.2 21.5 L10.8 15.8 L14.3 11.5 L11.3 7.3Z" }, // 이간
            ["rumor"] = new[] { "P M1.5 2 L17 2 L17 13 L8.5 13 L4.5 17 L4.8 13 L1.5 13Z M5.4 6.3 Q6.6 6.3 6.6 7.5 Q6.6 8.7 5.4 8.7 Q4.2 8.7 4.2 7.5 Q4.2 6.3 5.4 6.3Z M9.3 6.3 Q10.5 6.3 10.5 7.5 Q10.5 8.7 9.3 8.7 Q8.1 8.7 8.1 7.5 Q8.1 6.3 9.3 6.3Z M13.2 6.3 Q14.4 6.3 14.4 7.5 Q14.4 8.7 13.2 8.7 Q12 8.7 12 7.5 Q12 6.3 13.2 6.3Z", "P M18.5 8 L22.5 8 L22.5 18 L20 18 L20.3 22 L16 18 L9.5 18 L9.5 14.8 L18.5 14.8Z" }, // 유언비어
            ["counterIntrigue"] = new[] { "R 12 12 10.5 10.5 1.8", "P M12 2 Q22 2 22 12 Q22 22 12 22Z M16 7.9 Q17.6 7.9 17.6 9.5 Q17.6 11.1 16 11.1 Q14.4 11.1 14.4 9.5 Q14.4 7.9 16 7.9Z", "E 8 9.5 1.6 1.6", "S 6.5 15.8 11.5 16.8 1.6" }, // 반간
            ["supplyRaid"] = new[] { "P M8 2 L16 2 L14.3 6.5 Q21.5 10.5 20.5 18 Q20 22.5 12 22.5 Q4 22.5 3.5 18 Q2.5 10.5 9.7 6.5Z M13.8 9 L8.2 15 L11.4 15 L10 20 L15.8 13.6 L12.6 13.6Z" }, // 군량 습격
            ["supplyDrop"] = new[] { "P M8 2 L16 2 L14.3 6.5 Q21.5 10.5 20.5 18 Q20 22.5 12 22.5 Q4 22.5 3.5 18 Q2.5 10.5 9.7 6.5Z M10.8 10 L13.2 10 L13.2 13.1 L16.3 13.1 L16.3 15.5 L13.2 15.5 L13.2 18.6 L10.8 18.6 L10.8 15.5 L7.7 15.5 L7.7 13.1 L10.8 13.1Z" }, // 군량 보급
            ["firstAid"] = new[] { "P M8.8 2 L15.2 2 L15.2 8.8 L22 8.8 L22 15.2 L15.2 15.2 L15.2 22 L8.8 22 L8.8 15.2 L2 15.2 L2 8.8 L8.8 8.8Z" }, // 응급 치료
            ["palisade"] = new[] { "P M1.5 6.5 L3.8 2 L6.1 6.5 L6.1 22 L1.5 22Z", "P M7 6.5 L9.3 2 L11.6 6.5 L11.6 22 L7 22Z", "P M12.5 6.5 L14.8 2 L17.1 6.5 L17.1 22 L12.5 22Z", "P M18 6.5 L20.3 2 L22.6 6.5 L22.6 22 L18 22Z", "B 0.5 10 23 1.8", "B 0.5 16 23 1.8" }, // 목책
            ["destroyBridge"] = new[] { "P M0.5 7.5 L10 7.5 L8 12 Q4.5 13 4.5 20 L0.5 20Z", "P M23.5 7.5 L14 7.5 L16 12 Q19.5 13 19.5 20 L23.5 20Z", "P M10.5 12.5 L13.5 11.5 L13 15Z", "P M9.5 17 L12 17.5 L10.5 20.5Z", "P M13 18.5 L15.5 19.5 L13.8 22Z" }, // 다리 파괴
            ["bombard"] = new[] { "P M12 0.5 L14.12 6.17 L19.39 3.19 L17.37 8.9 L23.33 10 L18.11 13.08 L21.96 17.75 L15.99 16.75 L15.93 22.81 L12 18.2 L8.07 22.81 L8.01 16.75 L2.04 17.75 L5.89 13.08 L0.67 10 L6.63 8.9 L4.61 3.19 L9.88 6.17Z M12 9.4 Q14.6 9.4 14.6 12 Q14.6 14.6 12 14.6 Q9.4 14.6 9.4 12 Q9.4 9.4 12 9.4Z" }, // 집중 포격
            ["floodAttack"] = new[] { "L 2.6 1.5,5.5 2.55,6.38 3.6,6.93 4.65,6.93 5.7,6.38 6.75,5.5 7.8,4.62 8.85,4.07 9.9,4.07 10.95,4.62 12,5.5 13.05,6.38 14.1,6.93 15.15,6.93 16.2,6.38 17.25,5.5 18.3,4.62 19.35,4.07 20.4,4.07 21.45,4.62 22.5,5.5", "L 2.6 1.5,12 2.55,12.88 3.6,13.43 4.65,13.43 5.7,12.88 6.75,12 7.8,11.12 8.85,10.57 9.9,10.57 10.95,11.12 12,12 13.05,12.88 14.1,13.43 15.15,13.43 16.2,12.88 17.25,12 18.3,11.12 19.35,10.57 20.4,10.57 21.45,11.12 22.5,12", "L 2.6 1.5,18.5 2.55,19.38 3.6,19.93 4.65,19.93 5.7,19.38 6.75,18.5 7.8,17.62 8.85,17.07 9.9,17.07 10.95,17.62 12,18.5 13.05,19.38 14.1,19.93 15.15,19.93 16.2,19.38 17.25,18.5 18.3,17.62 19.35,17.07 20.4,17.07 21.45,17.62 22.5,18.5" }, // 수공
            ["fireShip"] = new[] { "P M1 15.5 L23 15.5 L19 22.5 L5 22.5Z", "P@0.62,4.5,0 M12 1 Q13 6 17 9 Q20 12 19 16 Q18 22 12 23 Q6 22 5 16 Q5 12 8 9.5 Q8.5 12 10 12.5 Q9.5 6 12 1Z M12 13 Q15 16 14.5 18.5 Q14 21 12 21 Q9.8 21 9.5 18.5 Q9.5 16 12 13Z" }, // 화선
            ["ramming"] = new[] { "P M0.8 8 L11.5 8 L19.5 13 L11.5 18 L3 18Z M4.5 11 L10.5 11 L10.5 13 L4.5 13Z", "S 19 7.5 22 4 1.8", "S 21 13 23.8 13 1.8", "S 19 18.5 22 22 1.8" }, // 충각 돌격
        };

        private static Scene SkillScene(string skillId)
        {
            if (!SkillShapes.TryGetValue(skillId, out var shapes)) return null;
            var s = new Scene { W = 24, H = 24, Scale = 6 };
            foreach (var shape in shapes)
            {
                int cut = shape.IndexOf(' ');
                string kind = shape.Substring(0, cut), rest = shape.Substring(cut + 1);
                if (kind == "P") { Add(s, Ink.K, rest); continue; }
                if (kind.StartsWith("P@", System.StringComparison.Ordinal)) { var at = Numbers(kind.Substring(2)); Add(s, Ink.K, rest, at[0], at[1], at[2]); continue; }
                var n = Numbers(rest);
                switch (kind)
                {
                    case "B": AddRect(s, Ink.K, n[0], n[1], n[2], n[3]); break;
                    case "E": AddEllipse(s, Ink.K, n[0], n[1], n[2], n[3]); break;
                    case "R": AddRing(s, Ink.K, n[0], n[1], n[2], n[3], n[4]); break;
                    case "S": AddLine(s, new Vector2(n[0], n[1]), new Vector2(n[2], n[3]), n[4]); break;
                    case "A":
                        {
                            Vector2 a = new Vector2(n[0], n[1]), b = new Vector2(n[2], n[3]), d = (b - a).normalized, side = new Vector2(-d.y, d.x) * (n[5] * 0.55f);
                            var neck = b - d * n[5];
                            AddLine(s, a, neck, n[4]);
                            s.Shapes.Add(new Shape(Ink.K, new List<List<Vector2>> { new List<Vector2> { b, neck + side, neck - side } }));
                            break;
                        }
                    case "L":
                        for (int i = 1; i + 3 < n.Length; i += 2)
                        {
                            AddLine(s, new Vector2(n[i], n[i + 1]), new Vector2(n[i + 2], n[i + 3]), n[0]);
                            AddEllipse(s, Ink.K, n[i], n[i + 1], n[0] / 2f, n[0] / 2f);
                        }
                        AddEllipse(s, Ink.K, n[n.Length - 2], n[n.Length - 1], n[0] / 2f, n[0] / 2f);
                        break;
                }
            }
            return s;
        }

        private static void AddLine(Scene s, Vector2 a, Vector2 b, float width)
        {
            var d = (b - a).normalized;
            var side = new Vector2(-d.y, d.x) * (width / 2f);
            s.Shapes.Add(new Shape(Ink.K, new List<List<Vector2>> { new List<Vector2> { a + side, b + side, b - side, a - side } }));
        }

        private static float[] Numbers(string text)
        {
            var tok = text.Split(new[] { ' ', ',' }, System.StringSplitOptions.RemoveEmptyEntries);
            var n = new float[tok.Length];
            for (int i = 0; i < tok.Length; i++) n[i] = float.Parse(tok[i], CultureInfo.InvariantCulture);
            return n;
        }
    }
}
