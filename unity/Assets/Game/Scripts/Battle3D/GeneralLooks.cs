using System.Collections.Generic;
using Game.Data.Defs;
using Game.Unity.Boot;
using UnityEngine;

namespace Game.Unity.Battle3D
{
    /// <summary>
    /// 장수마다 다른 생김새 (2026-12-03 사용자 "장수 1000명 얼굴 — 3D 모형으로 찍기"). 장수 id로 정해져 늘 같다 (겉모습만 — 규칙 계산과 무관, 그래서 시드 난수 대신 id 해시).
    /// - 등급 → 부품 등급: 일반 basic · coin, 고급 coin · basic, 희귀 coin · gem, 영웅 gem · cash, 전설 cash · general, 신화 general.
    /// - 성향 (무력 ≥ 지력 + 10 = 무장 · 지력 ≥ 무력 + 10 = 책사 · 그 밖 = 장수): 무장 = 창 · 큰 칼, 장수 = 칼 + 방패, 책사 = 두건 · 도포 · (영웅 이상) 깃털 부채.
    /// - 색: 등급이 오를수록 짙고 귀한 색 (일반 = 베 · 가죽색, 전설 = 금 · 진홍 · 검정).
    /// - 얼굴 (초상만): 눈썹 = 기질 (용맹 · 오만 = 매서움, 차분 · 신중 = 순함), 수염 6가지, 살색 4가지, 머리색 (영웅 이상 · 책사는 흰 수염도).
    /// 초상(<see cref="Game.Unity.UI.GeneralPortraits"/>)과 일기토 장수(투구 · 갑옷 · 망토)가 같은 것을 쓴다.
    /// </summary>
    public static class GeneralLooks
    {
        public sealed class Face
        {
            public int Brow, Beard;
            public Color Skin, Hair;
        }

        private static readonly string[] StrategistHats = { "H01", "H02", "H08", "H09", "H10", "H13" };
        private static readonly string[] StrategistArmors = { "A01", "A07", "A09", "A10", "A12" };
        private static readonly string[] Capes = { "C02", "C03", "C04", "C05", "C09", "C11", "C13", "C14", "C15", "C17", "C18", "C19", "C20" };

        private static readonly Color[] Skins =
        {
            new Color(0.93f, 0.78f, 0.62f), new Color(0.88f, 0.71f, 0.55f), new Color(0.8f, 0.62f, 0.46f), new Color(0.95f, 0.83f, 0.7f),
        };
        private static readonly Color Black = new Color(0.1f, 0.09f, 0.08f), Brown = new Color(0.27f, 0.18f, 0.11f), Gray = new Color(0.52f, 0.5f, 0.47f), White = new Color(0.9f, 0.89f, 0.86f);

        /// <summary>등급마다 옷 색 (CosmeticLooks 색 이름).</summary>
        private static string[] MainColors(int rank)
        {
            switch (rank)
            {
                case 0: return new[] { "leather", "brown", "tan", "olive", "gray", "navy" };
                case 1: return new[] { "leather", "olive", "navy", "green", "teal", "steel" };
                case 2: return new[] { "navy", "steel", "teal", "blue", "green", "black" };
                case 3: return new[] { "crimson", "purple", "black", "darkred", "navy", "steel" };
                case 4: return new[] { "gold", "crimson", "black", "darkred", "purple", "white" };
                default: return new[] { "crimson", "gold", "white", "black" };
            }
        }

        private static string[] HatColors(int rank) =>
            rank <= 1 ? new[] { "leather", "iron", "brown", "black" } : rank == 2 ? new[] { "iron", "steel", "black", "navy" }
            : rank == 3 ? new[] { "iron", "steel", "black", "gold" } : new[] { "gold", "silver", "black" };

        private static string[] TrimColors(int rank) =>
            rank <= 1 ? new[] { "black", "brown", "leather" } : rank == 2 ? new[] { "black", "iron", "white" } : new[] { "gold", "black", "white" };

        private static readonly string[] PlumeColors = { "red", "white", "black", "gold", "crimson" };

        /// <summary>등급 → 고를 부품 등급.</summary>
        private static string[] PartGrades(int rank)
        {
            switch (rank)
            {
                case 0: return new[] { "basic", "coin" };
                case 1: return new[] { "coin", "basic" };
                case 2: return new[] { "coin", "gem" };
                case 3: return new[] { "gem", "cash" };
                case 4: return new[] { "cash", "general" };
                default: return new[] { "general" };
            }
        }

        /// <summary>등급 순서 (일반 0 · 고급 1 · 희귀 2 · 영웅 3 · 전설 4 · 신화 5).</summary>
        public static int Rank(string grade) => Game.Unity.UI.Portrait.RankOf(grade);

        /// <summary>성향: warrior · standard · strategist (일기토 장수와 같은 기준).</summary>
        public static string Preset(long might, long intel) => might >= intel + 10 ? "warrior" : intel >= might + 10 ? "strategist" : "standard";

        public static string Preset(GeneralDef d) =>
            d == null ? "standard" : Preset(d.Stats.Get("might").FloorToLong(), d.Stats.Get("intellect").FloorToLong());

        /// <summary>
        /// 그 장수의 차림 (선 모습, 장수 · 탄 것 아님): 투구 · 갑옷 · 등 · 손 무기 + 제 색. 장수 정의가 없으면 null.
        /// </summary>
        public static SoldierLook For(GameContext ctx, string generalId)
        {
            if (ctx?.Defs == null || generalId == null || !ctx.Defs.Generals.TryGetValue(generalId, out var d)) return null;
            var look = new SoldierLook { Library = LookPartLibrary.Of(ctx.Data), Person = true, General = true };
            if (look.Library.Empty) return null;
            int rank = Rank(d.Grade);
            string preset = Preset(d);
            Dress(look, generalId, rank, preset, true);
            Paint(look, generalId, rank);
            return look;
        }

        /// <summary>일기토 장수: 성향 기본 차림 위에 그 장수의 투구 · 갑옷 (망토는 등이 비었을 때). 색은 편 색 그대로 (부르는 쪽).</summary>
        public static void DressShape(GameContext ctx, string generalId, SoldierLook look, bool cape)
        {
            if (ctx?.Defs == null || look?.Library == null || look.Library.Empty || generalId == null || !ctx.Defs.Generals.TryGetValue(generalId, out var d)) return;
            int rank = Rank(d.Grade);
            string preset = Preset(d);
            look.Set(LookPartLibrary.SlotHat, PickPart(look.Library, generalId, "hat", LookPartLibrary.SlotHat, rank, preset == "strategist" ? StrategistHats : null, preset == "strategist" ? null : new[] { "H08" }));
            look.Set(LookPartLibrary.SlotArmor, PickPart(look.Library, generalId, "armor", LookPartLibrary.SlotArmor, rank, preset == "strategist" ? StrategistArmors : null, preset == "strategist" ? null : new[] { "A07" }));
            if (cape && look.Of(LookPartLibrary.SlotBack) == null && Hash(generalId, "cape?") % 10 < 6)
                look.Set(LookPartLibrary.SlotBack, PickPart(look.Library, generalId, "cape", LookPartLibrary.SlotBack, rank, Capes, null));
        }

        /// <summary>
        /// 전투 장수 (말 탄 모습, 2026-12-06 사용자 "전투에서도 초상과 같게"): 초상과 같은 투구 · 갑옷 · 망토 · 손 무기,
        /// paint면 옷 색도 초상과 같게 (우리 편). 적은 차림만 같고 색은 부르는 쪽이 적 색으로 (편 구별).
        /// </summary>
        public static void DressBattle(GameContext ctx, string generalId, SoldierLook look, bool paint)
        {
            if (ctx?.Defs == null || look?.Library == null || look.Library.Empty || generalId == null || !ctx.Defs.Generals.TryGetValue(generalId, out var d)) return;
            int rank = Rank(d.Grade);
            Dress(look, generalId, rank, Preset(d), true);
            if (paint) Paint(look, generalId, rank);
        }

        /// <summary>얼굴 (초상만).</summary>
        public static Face FaceOf(GameContext ctx, string generalId)
        {
            GeneralDef d = null;
            if (ctx?.Defs != null && generalId != null) ctx.Defs.Generals.TryGetValue(generalId, out d);
            int rank = Rank(d?.Grade);
            string temper = d?.Temperament;
            string preset = Preset(d);
            var f = new Face
            {
                Brow = temper == "brave" || temper == "arrogant" ? 1 : temper == "calm" || temper == "cautious" ? 2 : (int)(Hash(generalId, "brow") % 3),
                Skin = Skins[Hash(generalId, "skin") % (uint)Skins.Length],
            };
            uint beard = Hash(generalId, "beard") % 100;
            // 책사 · 높은 등급은 긴 수염이 많고, 낮은 등급은 수염 없는 젊은이가 많다
            f.Beard = preset == "strategist" ? (beard < 45 ? 4 : beard < 70 ? 2 : beard < 85 ? 1 : 0)
                : rank >= 3 ? (beard < 30 ? 3 : beard < 55 ? 4 : beard < 75 ? 1 : beard < 90 ? 5 : 2)
                : (beard < 25 ? 0 : beard < 50 ? 1 : beard < 65 ? 2 : beard < 80 ? 3 : beard < 90 ? 5 : 4);
            uint hair = Hash(generalId, "hair") % 100;
            bool old = (preset == "strategist" || rank >= 3) && hair < 22;
            f.Hair = old ? (hair < 10 ? White : Gray) : hair < 70 ? Black : Brown;
            return f;
        }

        private static void Dress(SoldierLook look, string id, int rank, string preset, bool weapons)
        {
            var lib = look.Library;
            bool strat = preset == "strategist";
            look.Set(LookPartLibrary.SlotHat, PickPart(lib, id, "hat", LookPartLibrary.SlotHat, rank, strat ? StrategistHats : null, strat ? null : new[] { "H08" }));
            look.Set(LookPartLibrary.SlotArmor, PickPart(lib, id, "armor", LookPartLibrary.SlotArmor, rank, strat ? StrategistArmors : null, strat ? null : new[] { "A07" }));
            if (Hash(id, "cape?") % 10 < (strat ? 3u : 6u)) look.Set(LookPartLibrary.SlotBack, PickPart(lib, id, "cape", LookPartLibrary.SlotBack, rank, Capes, null));
            if (!weapons) return;
            if (strat)
            {
                if (rank >= 3) look.Set(LookPartLibrary.SlotRight, "S07"); // 깃털 부채
                return;
            }
            if (preset == "warrior")
            {
                bool spear = Hash(id, "spear?") % 10 < 6;
                look.Set(LookPartLibrary.SlotRight, PickPart(lib, id, "right", LookPartLibrary.SlotRight, rank, null, new[] { "S07", "S09" }, spear ? 'P' : 'S'));
                return;
            }
            look.Set(LookPartLibrary.SlotRight, PickPart(lib, id, "right", LookPartLibrary.SlotRight, rank, null, new[] { "S07" }, 'S'));
            look.Set(LookPartLibrary.SlotLeft, PickPart(lib, id, "left", LookPartLibrary.SlotLeft, rank, null, null, 'D'));
        }

        private static void Paint(SoldierLook look, string id, int rank)
        {
            void Put(string slot, string[] names, string salt)
            {
                if (CosmeticLooks.TryNamed(names[Hash(id, salt) % (uint)names.Length], out var c)) look.Colors[slot] = c;
            }
            var mains = MainColors(rank);
            Put("main", mains, "main");
            Put("cape", mains, "capeColor");
            Put("legs", mains, "legs");
            Put("hat", HatColors(rank), "hatColor");
            Put("trim", TrimColors(rank), "trim");
            Put("plume", PlumeColors, "plume");
            Put("shield", rank >= 3 ? new[] { "gold", "crimson", "black", "iron" } : new[] { "leather", "brown", "iron", "navy" }, "shieldColor");
        }

        /// <summary>
        /// 부위의 부품 하나: 등급이 맞는 것 (only가 있으면 그 안에서, 없으면 등급을 낮춰 가며), first = 번호 첫 글자 (P 창 · S 칼 · D 방패).
        /// </summary>
        private static string PickPart(LookPartLibrary lib, string id, string salt, string slot, int rank, string[] only, string[] except, char first = '\0')
        {
            var grades = PartGrades(rank);
            int maxRank = 0;
            foreach (var g in grades) maxRank = Mathf.Max(maxRank, LookPartLibrary.GradeRank(g));
            var pool = new List<string>();
            foreach (var p in lib.Ordered)
            {
                if (LookPartLibrary.SlotOf(p.Id) != slot || first != '\0' && p.Id[0] != first) continue;
                if (only != null && System.Array.IndexOf(only, p.Id) < 0) continue;
                if (except != null && System.Array.IndexOf(except, p.Id) >= 0) continue;
                if (System.Array.IndexOf(grades, p.Grade) >= 0) pool.Add(p.Id);
            }
            if (pool.Count == 0)
            {
                // 그 등급이 없으면 (책사 두건 · 망토 …) 그보다 낮은 것 중에서
                foreach (var p in lib.Ordered)
                {
                    if (LookPartLibrary.SlotOf(p.Id) != slot || first != '\0' && p.Id[0] != first) continue;
                    if (only != null && System.Array.IndexOf(only, p.Id) < 0) continue;
                    if (except != null && System.Array.IndexOf(except, p.Id) >= 0) continue;
                    if (LookPartLibrary.GradeRank(p.Grade) <= maxRank) pool.Add(p.Id);
                }
            }
            return pool.Count == 0 ? null : pool[(int)(Hash(id, salt) % (uint)pool.Count)];
        }

        /// <summary>FNV-1a (id + 쓰임) — 같은 장수면 늘 같은 값.</summary>
        public static uint Hash(string id, string salt)
        {
            uint h = 2166136261;
            foreach (char c in id ?? "") { h ^= c; h *= 16777619; }
            h ^= '|'; h *= 16777619;
            foreach (char c in salt) { h ^= c; h *= 16777619; }
            h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12;
            return h;
        }
    }
}
