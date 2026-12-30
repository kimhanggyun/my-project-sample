using System;
using System.Collections.Generic;
using Game.Foundation.Geo;
using Game.Online;
using Game.Territory;

namespace Game.Flow
{
    /// <summary>
    /// 이동 속도 검사 (R-199, territory.md 3장): 내가 **직접 꽂아 지금 서 있는 깃발**에서 지금 위치까지, 꽂은 뒤 흐른 시간에 갈 수 없는 거리면 위치 조작으로 본다.
    /// 위치를 따로 저장하지 않는다 — 깃발 칸과 꽂은 시각(<see cref="TerritoryOwner.PlantedUnixSeconds"/>)만 쓴다. 뺏은 깃발 · 마스터가 범위 밖에 꽂은 깃발은 0이라 보지 않는다.
    /// 정수만 쓴다 (dev-rules). 거리는 의심스러우면 짧게 잡는다 (정상 사용자를 막지 않는 쪽).
    /// </summary>
    public static class Travel
    {
        /// <summary>위도 10도 띠마다 경도 1도의 미터 (띠의 먼 쪽 끝 = 가장 짧은 값): |위도| 0~10, 10~20 … 80~90.</summary>
        private static readonly long[] LonMeters = { 109630, 104600, 96400, 85270, 71550, 55660, 38070, 19330, 0 };
        private const long LatMeters = 110570;
        /// <summary>이보다 오래된 깃발은 시간 계산을 여기서 멈춘다 (지구 반대편도 하루면 간다, 큰 수 막기).</summary>
        private const long MaxSeconds = 7 * 86400;

        public readonly struct Result
        {
            /// <summary>갈 수 없는 거리 (깃발마다 보고 하나라도 그러면).</summary>
            public bool TooFast { get; }
            /// <summary>그 깃발에서 지금 위치까지 (km, 내림)와 꽂은 뒤 흐른 시간 (분, 내림). 의심 기록용 — 좌표는 남기지 않는다.</summary>
            public long Km { get; }
            public long Minutes { get; }
            public Result(bool tooFast, long km, long minutes) { TooFast = tooFast; Km = km; Minutes = minutes; }
        }

        /// <summary>갈 수 있는 거리 = 깃발 반지름(꽂을 때 그만큼 떨어져 있을 수 있음) + 오차 여유 + 최대 속도 × 흐른 시간.</summary>
        public static Result Check(FlagDefs fd, IReadOnlyDictionary<string, TerritoryOwner> owners, string accountId, GeoPoint here, long now)
        {
            if (fd == null || fd.TravelMaxKmh <= 0 || owners == null) return default;
            foreach (var o in owners.Values)
            {
                if (o.OwnerAccountId != accountId || o.PlantedUnixSeconds <= 0 || !FlagDefs.TryParseKey(o.RegionId, out var cell)) continue;
                long seconds = Math.Min(MaxSeconds, Math.Max(0, now - o.PlantedUnixSeconds));
                long allowed = o.RadiusM + fd.TravelSlackM + fd.TravelMaxKmh * 1000 * seconds / 3600;
                long d2 = DistanceSquaredM(cell, here);
                if (d2 > allowed * allowed) return new Result(true, Sqrt(d2) / 1000, seconds / 60);
            }
            return default;
        }

        /// <summary>먼 거리의 제곱 (m²): 경도는 짧은 쪽으로 돌고(날짜 변경선), 위도가 높은 쪽 띠의 길이로 잰다 (실제보다 짧거나 비슷하게).</summary>
        public static long DistanceSquaredM(GeoPoint a, GeoPoint b)
        {
            long lon = Math.Abs(a.LonE6 - b.LonE6);
            if (lon > 180 * GeoPoint.Scale) lon = 360 * GeoPoint.Scale - lon;
            long lat = Math.Max(Math.Abs(a.LatE6), Math.Abs(b.LatE6));
            long band = LonMeters[(int)Math.Min(LonMeters.Length - 1, lat / (10 * GeoPoint.Scale))];
            long dx = lon * band / GeoPoint.Scale, dy = Math.Abs(a.LatE6 - b.LatE6) * LatMeters / GeoPoint.Scale;
            return dx * dx + dy * dy;
        }

        private static long Sqrt(long v)
        {
            if (v <= 0) return 0;
            long x = v, y = v / 2 + 1; // 정수 뉴턴법 (내림)
            while (y < x) { x = y; y = (x + v / x) / 2; }
            return x;
        }
    }
}
