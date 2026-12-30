using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Geo;
using Newtonsoft.Json.Linq;

namespace Game.Territory
{
    /// <summary>
    /// 영토 깃발 데이터 (data/Territory/flags.json, territory-v2.md 2장, verification R-96·R-97).
    /// 좌표 칸 맞추기 · 거리 계산은 정수만 (dev-rules: float/double 금지).
    /// </summary>
    public sealed class FlagDefs
    {
        public const string File = "Territory/flags.json";
        /// <summary>깃발 지역 키 앞머리: "flag:위도E6,경도E6" (칸 가운데).</summary>
        public const string KeyPrefix = "flag:";

        public long CellLatE6 { get; private set; }
        public long CellLonE6 { get; private set; }
        public long MetersPerDegreeLat { get; private set; }
        public long MetersPerDegreeLon { get; private set; }
        public long ProtectSeconds { get; private set; }
        public long IncomeCapHours { get; private set; }
        /// <summary>공성전 준비 (초, R-113). 0이면 준비 없이 바로.</summary>
        public long SiegePrepSeconds { get; private set; }
        /// <summary>준비가 끝난 뒤 공성전을 낼 수 있는 시간 (초).</summary>
        public long SiegeWindowSeconds { get; private set; }
        public IReadOnlyDictionary<string, long> IncomePerHour { get; private set; }
        /// <summary>공성전 전투 틀 (스텝 형식).</summary>
        public JObject Battle { get; private set; }
        /// <summary>꽂을 때 고르는 깃발전 전장 (첫째가 기본, R-168).</summary>
        public IReadOnlyList<string> Maps { get; private set; } = new List<string> { "crowd_plain" };
        public string DefaultMap => Maps.Count > 0 ? Maps[0] : "crowd_plain";
        public bool IsMap(string id) { if (id == null) return false; foreach (var m in Maps) if (m == id) return true; return false; }
        /// <summary>수비판 함정 최대 수 (R-167).</summary>
        public int BoardTrapsMax { get; private set; } = 4;
        /// <summary>수비판 매복 지점 최대 수 (R-188, 함정과 따로).</summary>
        public int BoardAmbushMax { get; private set; } = 3;
        /// <summary>깃발 맵을 다시 바꿀 수 있기까지 (초, R-187).</summary>
        public long MapChangeSeconds { get; private set; } = 86400;
        /// <summary>한 주인이 하루(UTC)에 잃는 깃발 최대 (0 = 끝 없음, R-168).</summary>
        public int DailyLossCap { get; private set; }
        /// <summary>공격자 계급 − 깃발 주인 계급이 이보다 크면 칠 수 없음 (0 = 끝 없음, R-168).</summary>
        public int RankGapMax { get; private set; }
        /// <summary>강 가운데 선에서 이 거리(m) 안에는 꽂을 수 없음 (R-173, 0 = 강 검사 없음). 호수 고리 안도 못 꽂음.</summary>
        public long RiverBufferM { get; private set; }

        /// <summary>이동 속도 검사 (R-199): 최대 속도 (km/h, 0 = 검사 끔) · 위치 오차 여유 (m).</summary>
        public long TravelMaxKmh { get; private set; }
        public long TravelSlackM { get; private set; }
        /// <summary>되풀이 (R-199): 이 간격(초) 안의 것은 한 번 · StrikeSeconds 안에 Strikes번이면 BlockSeconds 동안 꽂기를 막음 (Strikes 0 = 막지 않음).</summary>
        public long TravelStrikeGapSeconds { get; private set; }
        public int TravelStrikes { get; private set; }
        public long TravelStrikeSeconds { get; private set; }
        public long TravelBlockSeconds { get; private set; }

        private IDataSource _geo;
        private readonly Dictionary<long, GeoTile> _tiles = new Dictionary<long, GeoTile>();

        /// <summary>그 칸이 물(호수 안 · 강 가까이)인가 (R-173). 지도 자료(data/Territory/geo)가 없으면 늘 false. 그 점이 든 10도 칸의 자료만 본다.</summary>
        public bool IsWater(GeoPoint p)
        {
            if (_geo == null) return false;
            var (a, b) = GeoTiles.IndexOf(p.LatE6, p.LonE6);
            GeoTile t;
            lock (_tiles)
            {
                long k = a * 1000L + b;
                if (!_tiles.TryGetValue(k, out t)) _tiles[k] = t = GeoTiles.Load(_geo, a, b);
            }
            return GeoTiles.InLake(t, p.LatE6, p.LonE6) || GeoTiles.NearRiver(t, p.LatE6, p.LonE6, RiverBufferM, MetersPerDegreeLat, MetersPerDegreeLon);
        }

        public static FlagDefs Load(IDataSource source)
        {
            var o = JsonUtil.ParseObject(source.ReadText(File));
            var d = new FlagDefs
            {
                CellLatE6 = JsonUtil.RequireLong(o, "cellLatE6", File),
                CellLonE6 = JsonUtil.RequireLong(o, "cellLonE6", File),
                MetersPerDegreeLat = JsonUtil.RequireLong(o, "metersPerDegreeLat", File),
                MetersPerDegreeLon = JsonUtil.RequireLong(o, "metersPerDegreeLon", File),
                ProtectSeconds = (o.Value<long?>("protectMinutes") ?? 30) * 60,
                IncomeCapHours = o.Value<long?>("incomeCapHours") ?? 24,
                SiegePrepSeconds = o.Value<long?>("siegePrepSeconds") ?? 0,
                SiegeWindowSeconds = (o.Value<long?>("siegeWindowMinutes") ?? 30) * 60,
                Battle = JsonUtil.RequireObject(o, "battle", File),
                BoardTrapsMax = (int)(o.Value<long?>("boardTrapsMax") ?? 4),
                BoardAmbushMax = (int)(o.Value<long?>("boardAmbushMax") ?? 3),
                MapChangeSeconds = (o.Value<long?>("mapChangeHours") ?? 24) * 3600,
                DailyLossCap = (int)(o.Value<long?>("dailyLossCap") ?? 0),
                RankGapMax = (int)(o.Value<long?>("rankGapMax") ?? 0),
                RiverBufferM = o.Value<long?>("riverBufferM") ?? 0,
                _geo = source,
            };
            if (o["travel"] is JObject tr)
            {
                string at = File + ".travel";
                d.TravelMaxKmh = JsonUtil.RequireLong(tr, "maxKmh", at);
                d.TravelSlackM = JsonUtil.RequireLong(tr, "slackM", at);
                d.TravelStrikeGapSeconds = JsonUtil.RequireLong(tr, "strikeGapMinutes", at) * 60;
                d.TravelStrikes = (int)JsonUtil.RequireLong(tr, "strikes", at);
                d.TravelStrikeSeconds = JsonUtil.RequireLong(tr, "strikeHours", at) * 3600;
                d.TravelBlockSeconds = JsonUtil.RequireLong(tr, "blockHours", at) * 3600;
                if (d.TravelMaxKmh < 0 || d.TravelMaxKmh > 100000 || d.TravelSlackM < 0 || d.TravelStrikeGapSeconds < 0 || d.TravelStrikes < 0 || d.TravelStrikeSeconds < 0 || d.TravelBlockSeconds < 0)
                    throw new DataException($"{at}: 0 이상이어야 합니다 (maxKmh는 100000까지).");
            }
            if (o["maps"] is JArray maps && maps.Count > 0)
            {
                var ml = new List<string>();
                foreach (var m in maps) ml.Add((string)m);
                d.Maps = ml;
            }
            var inc = new Dictionary<string, long>();
            foreach (var p in (o["incomePerHour"] as JObject ?? new JObject()).Properties())
            {
                long v = JsonUtil.RequireLong((JObject)o["incomePerHour"], p.Name, File + ".incomePerHour");
                if (v < 0) throw new DataException($"{File}.incomePerHour.{p.Name}: 0 이상이어야 합니다.");
                inc[p.Name] = v;
            }
            d.IncomePerHour = inc;
            if (d.CellLatE6 < 1 || d.CellLonE6 < 1 || d.MetersPerDegreeLat < 1 || d.MetersPerDegreeLon < 1 || d.ProtectSeconds < 0 || d.IncomeCapHours < 1 || d.SiegePrepSeconds < 0 || d.SiegeWindowSeconds < 60)
                throw new DataException($"{File}: 칸 크기 · 1도당 미터 · 보호 시간 · 수입 상한 · 공성전 준비가 잘못되었습니다.");
            if (!(d.Battle["enemy"] is JArray en) || en.Count == 0) throw new DataException($"{File}.battle: 적(enemy)이 있어야 합니다.");
            return d;
        }

        /// <summary>좌표가 든 칸의 가운데 (음수 좌표도 아래로 내림해 같은 칸).</summary>
        public GeoPoint CellOf(GeoPoint p) => new GeoPoint(Center(p.LatE6, CellLatE6), Center(p.LonE6, CellLonE6));

        private static long Center(long v, long size)
        {
            long q = v / size;
            if (v % size != 0 && v < 0) q--;
            return q * size + size / 2;
        }

        /// <summary>칸 가운데 → 깃발 키.</summary>
        public static string KeyOf(GeoPoint cell) =>
            KeyPrefix + cell.LatE6.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + cell.LonE6.ToString(System.Globalization.CultureInfo.InvariantCulture); // 기기 언어 설정과 무관하게 (음수 기호, 2026-12-06 검토 7-19)

        public static bool IsFlagKey(string key) => key != null && key.StartsWith(KeyPrefix, System.StringComparison.Ordinal);

        /// <summary>깃발 키 → 칸 가운데. 틀리면 false.</summary>
        public static bool TryParseKey(string key, out GeoPoint cell)
        {
            cell = default;
            if (!IsFlagKey(key)) return false;
            var parts = key.Substring(KeyPrefix.Length).Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (parts.Length != 2 || !long.TryParse(parts[0], System.Globalization.NumberStyles.AllowLeadingSign, inv, out var lat)
                || !long.TryParse(parts[1], System.Globalization.NumberStyles.AllowLeadingSign, inv, out var lon)) return false;
            cell = new GeoPoint(lat, lon);
            return cell.IsValid;
        }

        /// <summary>두 점 사이 거리의 제곱 (m²). 짧은 거리라 평면 근사, 정수만.</summary>
        public long DistanceSquaredM(GeoPoint a, GeoPoint b)
        {
            long dy = (a.LatE6 - b.LatE6) * MetersPerDegreeLat / GeoPoint.Scale;
            long dx = (a.LonE6 - b.LonE6) * MetersPerDegreeLon / GeoPoint.Scale;
            return dx * dx + dy * dy;
        }

        /// <summary>b가 a에서 반지름 r(m) 안 (경계 포함).</summary>
        public bool Within(GeoPoint a, GeoPoint b, long radiusM) => DistanceSquaredM(a, b) <= radiusM * radiusM;

        /// <summary>깃발 하나의 쌓인 수입 (R-97): 자원마다 시간당 양 × 쌓인 초 ÷ 3600 (내림), 최대 incomeCapHours.</summary>
        public Dictionary<string, long> Accrued(long sinceUnixSeconds, long nowUnixSeconds)
        {
            var result = new Dictionary<string, long>();
            long seconds = System.Math.Max(0, System.Math.Min(nowUnixSeconds - sinceUnixSeconds, IncomeCapHours * 3600));
            foreach (var kv in IncomePerHour)
            {
                long v = kv.Value * seconds / 3600;
                if (v > 0) result[kv.Key] = v;
            }
            return result;
        }
    }
}
