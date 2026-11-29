using System.Collections.Generic;
using Game.Data.Json;
using Newtonsoft.Json.Linq;

namespace Game.Territory
{
    /// <summary>지도 바탕 타일 하나 (10도 칸): 육지 · 호수 고리, 강 선. 좌표는 1e-4도 정수, [경도, 위도, 경도, 위도, …] (절대값).</summary>
    public sealed class GeoTile
    {
        public List<int[]> Land { get; } = new List<int[]>();
        public List<int[]> Lake { get; } = new List<int[]>();
        public List<int[]> River { get; } = new List<int[]>();
        /// <summary>세부 층 (tools/naturalearth_detail.js, 한국 근처 칸만): 시도 경계 선 · 큰 도로 · 그 밖 도로 · 도시 지역 고리 · 도시 이름.</summary>
        public List<int[]> Admin1 { get; } = new List<int[]>();
        public List<int[]> Road { get; } = new List<int[]>();
        public List<int[]> Road2 { get; } = new List<int[]>();
        public List<int[]> Urban { get; } = new List<int[]>();
        public List<GeoPlace> Places { get; } = new List<GeoPlace>();
    }

    /// <summary>도시 이름 점: 위치(1e-4도), 등급(0 큰 도시 ~ 10 작은), 이름 (Natural Earth, 로마자).</summary>
    public sealed class GeoPlace
    {
        public int Lon { get; internal set; }
        public int Lat { get; internal set; }
        public int Rank { get; internal set; }
        public string Name { get; internal set; }
    }

    /// <summary>
    /// 영토 지도 바탕 (Natural Earth 1:10m, data/Territory/geo, tools/naturalearth_tiles.js가 만든다). 그림에 쓰고, 규칙은 물 판정(R-173 강 · 호수 위 꽂기 금지)에만 쓴다 — 정수만.
    /// 칸 = 위도 · 경도 10도, 파일이 없으면 그 칸은 바다. 좌표는 정수(1e-4도, 약 11m)라 소수 없이 다룬다.
    /// </summary>
    public static class GeoTiles
    {
        public const string Folder = "Territory/geo/";
        /// <summary>좌표 단위: 1도 = 10,000.</summary>
        public const int Scale = 10_000;
        public const int TileDegrees = 10;

        public static string FileOf(int latIndex, int lonIndex) => Folder + "ne_" + latIndex + "_" + lonIndex + ".json";

        /// <summary>위도 · 경도(1e-6도) → 칸 번호.</summary>
        public static (int lat, int lon) IndexOf(long latE6, long lonE6) =>
            ((int)FloorDiv(latE6 + 90_000_000L, TileDegrees * 1_000_000L), (int)FloorDiv(lonE6 + 180_000_000L, TileDegrees * 1_000_000L));

        private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>칸 하나 (파일이 없으면 빈 칸 = 바다).</summary>
        public static GeoTile Load(IDataSource source, int latIndex, int lonIndex)
        {
            var t = new GeoTile();
            string file = FileOf(latIndex, lonIndex);
            if (source == null || !source.Exists(file)) return t;
            var o = JsonUtil.ParseObject(source.ReadText(file));
            Read(o["land"] as JArray, t.Land);
            Read(o["lake"] as JArray, t.Lake);
            Read(o["river"] as JArray, t.River);
            Read(o["admin1"] as JArray, t.Admin1);
            Read(o["road"] as JArray, t.Road);
            Read(o["road2"] as JArray, t.Road2);
            Read(o["urban"] as JArray, t.Urban);
            if (o["place"] is JArray places)
                foreach (var p in places)
                    if (p is JArray a && a.Count >= 4)
                        t.Places.Add(new GeoPlace { Lon = a[0].Value<int>(), Lat = a[1].Value<int>(), Rank = a[2].Value<int>(), Name = a[3].Value<string>() });
            return t;
        }

        /// <summary>보이는 범위(1e-6도)가 걸치는 칸들.</summary>
        public static List<GeoTile> ForView(IDataSource source, long minLatE6, long minLonE6, long maxLatE6, long maxLonE6)
        {
            var list = new List<GeoTile>();
            var (a0, b0) = IndexOf(minLatE6, minLonE6);
            var (a1, b1) = IndexOf(maxLatE6, maxLonE6);
            for (int a = System.Math.Max(0, a0); a <= System.Math.Min(17, a1); a++)
                for (int b = System.Math.Max(0, b0); b <= System.Math.Min(35, b1); b++)
                    list.Add(Load(source, a, b));
            return list;
        }

        /// <summary>그 점이 육지인가 (육지 고리 안이고 호수 고리 밖, 짝홀 규칙).</summary>
        public static bool OnLand(GeoTile t, long latE6, long lonE6)
        {
            long x = lonE6 / 100, y = latE6 / 100; // 1e-4도
            bool land = false;
            foreach (var r in t.Land) if (Inside(r, x, y)) land = !land;
            if (!land) return false;
            foreach (var r in t.Lake) if (Inside(r, x, y)) return false;
            return true;
        }

        /// <summary>그 점이 호수 고리 안인가 (R-173).</summary>
        public static bool InLake(GeoTile t, long latE6, long lonE6)
        {
            long x = lonE6 / 100, y = latE6 / 100;
            foreach (var r in t.Lake) if (Inside(r, x, y)) return true;
            return false;
        }

        /// <summary>
        /// 그 점에서 강 선까지 가장 가까운 거리가 bufferM 안인가 (R-173). 정수만: 점을 원점으로 둔 10m 단위 평면 (1도당 미터 = 깃발 데이터 값).
        /// 강 선 굵기는 자료에 없어 강 가운데 선에서 bufferM.
        /// </summary>
        public static bool NearRiver(GeoTile t, long latE6, long lonE6, long bufferM, long mPerDegLat, long mPerDegLon)
        {
            if (bufferM <= 0) return false;
            long x = lonE6 / 100, y = latE6 / 100;
            long b = (bufferM + 9) / 10; // 10m 단위
            long b2 = b * b;
            // 1e-4도 → 10m 단위: × 1도당 m ÷ 10,000 ÷ 10
            long Dx(long v) => (v - x) * mPerDegLon / 100_000;
            long Dy(long v) => (v - y) * mPerDegLat / 100_000;
            foreach (var r in t.River)
            {
                int n = r.Length / 2;
                for (int i = 0; i + 1 < n; i++)
                {
                    long ax = Dx(r[2 * i]), ay = Dy(r[2 * i + 1]), bx = Dx(r[2 * i + 2]), by = Dy(r[2 * i + 3]);
                    // 선분 상자가 점에서 b보다 멀면 건너뜀
                    if (System.Math.Min(ax, bx) > b || System.Math.Max(ax, bx) < -b || System.Math.Min(ay, by) > b || System.Math.Max(ay, by) < -b) continue;
                    long dx = bx - ax, dy = by - ay;
                    long num = -(ax * dx + ay * dy), den = dx * dx + dy * dy;
                    long d2;
                    if (den == 0 || num <= 0) d2 = ax * ax + ay * ay;
                    else if (num >= den) d2 = bx * bx + by * by;
                    else d2 = ax * ax + ay * ay - num * num / den;
                    if (d2 <= b2) return true;
                }
            }
            return false;
        }

        private static bool Inside(int[] ring, long x, long y)
        {
            bool inside = false;
            int n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                long xi = ring[2 * i], yi = ring[2 * i + 1], xj = ring[2 * j], yj = ring[2 * j + 1];
                if ((yi > y) == (yj > y)) continue;
                // x < xi + (y - yi) * (xj - xi) / (yj - yi), 정수로 (분모 부호 맞춤)
                long num = (y - yi) * (xj - xi), den = yj - yi;
                if (den < 0) { num = -num; den = -den; }
                if ((x - xi) * den < num) inside = !inside;
            }
            return inside;
        }

        private static void Read(JArray a, List<int[]> into)
        {
            if (a == null) return;
            foreach (JArray part in a)
            {
                var pts = new int[part.Count];
                int px = 0, py = 0;
                for (int i = 0; i + 1 < part.Count; i += 2)
                {
                    int dx = part[i].Value<int>(), dy = part[i + 1].Value<int>();
                    px = i == 0 ? dx : px + dx;
                    py = i == 0 ? dy : py + dy;
                    pts[i] = px;
                    pts[i + 1] = py;
                }
                into.Add(pts);
            }
        }
    }
}
