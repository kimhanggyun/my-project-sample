using System;
using System.Collections.Generic;
using System.Globalization;
using Game.Flow;
using Game.Online;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Game.Server
{
    /// <summary>
    /// 입력 크기 · 요청 수 제한 (docs/impl/server.md 5.1, 검토 보고서 7-18). 설정 Game:Limits:* — 0이면 그 제한을 끈다.
    /// MaxBodyBytes = 요청 몸 크기 (넘으면 413), PerMinute = 한 토큰(없으면 한 주소)의 분당 요청 수,
    /// GuestSignInsPerHour = 한 주소가 시간당 만드는 게스트 계정 수, BattlesPerMinute = 한 토큰의 분당 전투 제출 (서버가 전투를 다시 돌리므로 따로 셈).
    /// 요청 수를 넘으면 429 + Retry-After(초). 세는 곳은 이 서버 인스턴스의 메모리라 인스턴스가 여럿이면 따로 센다 (대략의 방어선).
    /// 수치는 예시.
    /// </summary>
    public sealed class RequestLimits
    {
        public long MaxBodyBytes { get; set; } = 1024 * 1024;
        public int PerMinute { get; set; } = 300;
        /// <summary>한 주소의 분당 요청 수 (토큰과 상관없이 모두 더함): 요청마다 가짜 토큰을 바꿔 토큰별 제한을 피하는 것을 막는다. 통신사는 여러 사람이 한 주소를 쓰므로 넉넉하게.</summary>
        public int PerAddressPerMinute { get; set; } = 3000;
        public int GuestSignInsPerHour { get; set; } = 60;
        public int BattlesPerMinute { get; set; } = 20;
        /// <summary>의심 기록 (R-199)에서 이 간격(초) 안에 되풀이된 것은 한 줄로 센다.</summary>
        public const long SuspicionGapSeconds = 600;
        /// <summary>
        /// 기기 주소를 X-Forwarded-For의 오른쪽에서 몇 번째에서 읽는지 (Cloud Run에 바로 붙으면 1 = 마지막 값, 앞에 부하 분산기를 두면 2).
        /// 0이면 그 머리말을 보지 않고 연결 주소를 쓴다.
        /// </summary>
        public int ForwardedFromRight { get; set; } = 1;

        public static RequestLimits FromConfig(IConfiguration c)
        {
            var d = new RequestLimits();
            long L(string key, long fallback) => long.TryParse(c["Game:Limits:" + key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : fallback;
            return new RequestLimits
            {
                MaxBodyBytes = L("MaxBodyBytes", d.MaxBodyBytes),
                PerMinute = (int)Math.Min(int.MaxValue, L("PerMinute", d.PerMinute)),
                PerAddressPerMinute = (int)Math.Min(int.MaxValue, L("PerAddressPerMinute", d.PerAddressPerMinute)),
                GuestSignInsPerHour = (int)Math.Min(int.MaxValue, L("GuestSignInsPerHour", d.GuestSignInsPerHour)),
                BattlesPerMinute = (int)Math.Min(int.MaxValue, L("BattlesPerMinute", d.BattlesPerMinute)),
                ForwardedFromRight = (int)Math.Min(8, L("ForwardedFromRight", d.ForwardedFromRight)),
            };
        }

        /// <summary>요청 앞에 끼운다 (경로 등록보다 먼저 부른다).</summary>
        /// <param name="onOver">토큰별 제한을 넘은 때 창마다 한 번 (토큰, 경로, 의심 종류) — 의심 기록 (R-199). 거절마다 부르지 않는다 (저장소에 부담).</param>
        public static void Use(WebApplication app, RequestLimits limits, Func<long> now, Action<string, string, string> onOver = null)
        {
            var counter = new RateCounter();
            app.Use(async (ctx, next) =>
            {
                var req = ctx.Request;
                if (limits.MaxBodyBytes > 0)
                {
                    if (req.ContentLength > limits.MaxBodyBytes) { ctx.Response.StatusCode = StatusCodes.Status413PayloadTooLarge; return; }
                    // 길이를 안 적은 요청(chunked)은 읽는 중에 서버가 끊는다
                    var size = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
                    if (size != null && !size.IsReadOnly) size.MaxRequestBodySize = limits.MaxBodyBytes;
                }
                long t = now();
                string ip = ClientIp(ctx, limits.ForwardedFromRight);
                string token = BearerOf(req);
                string who = token != null ? "t:" + token : "ip:" + ip;
                bool post = HttpMethods.IsPost(req.Method);
                string path = req.Path.Value ?? "";
                int wait;
                string address = "addr|" + ip;
                // 주소 전체 제한: 이미 찬 주소면 먼저 거절하고 (가짜 토큰마다 세는 칸이 늘지 않게), 토큰별 제한을 지난 요청만 센다
                // (한 사람이 마구 보내도 같은 주소를 쓰는 다른 사람의 몫을 다 쓰지 않게)
                bool ok = !counter.Full(address, limits.PerAddressPerMinute, t, out wait, out bool addressFirst);
                if (ok)
                {
                    string over = null;
                    bool first = false;
                    if (!counter.Allow("all|" + who, limits.PerMinute, 60, t, out wait, out first)) over = SuspicionKinds.Requests;
                    else if (post && path == OnlineRoutes.GuestSignIn && !counter.Allow("guest|" + ip, limits.GuestSignInsPerHour, 3600, t, out wait)) ok = false;
                    else if (post && path.EndsWith("/battles", StringComparison.Ordinal) && !counter.Allow("battle|" + who, limits.BattlesPerMinute, 60, t, out wait, out first)) over = SuspicionKinds.Battles;
                    if (over != null) ok = false;
                    if (ok) ok = counter.Allow(address, limits.PerAddressPerMinute, 60, t, out wait, out addressFirst);
                    if (over != null && first && token != null)
                    {
                        try { onOver?.Invoke(token, path, over); }
                        catch (Exception e) { app.Logger.LogWarning(e, "요청 수 의심 기록을 남기지 못함"); } // 기록이 안 돼도 거절은 그대로
                    }
                }
                if (addressFirst) app.Logger.LogWarning("한 주소의 분당 요청 수({Max})를 넘음: {Ip}", limits.PerAddressPerMinute, ip); // 주소는 서버 기록에만 (저장소에는 남기지 않음)
                if (!ok)
                {
                    ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    ctx.Response.Headers.RetryAfter = wait.ToString(CultureInfo.InvariantCulture);
                    return;
                }
                await next();
            });
        }

        private static string BearerOf(HttpRequest req)
        {
            string h = req.Headers.Authorization.ToString();
            const string prefix = "Bearer ";
            return h.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && h.Length > prefix.Length && h.Length < 300 ? h.Substring(prefix.Length).Trim() : null;
        }

        public static string ClientIp(HttpContext ctx, int forwardedFromRight)
        {
            if (forwardedFromRight > 0)
            {
                var parts = ctx.Request.Headers["X-Forwarded-For"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length >= forwardedFromRight) return parts[parts.Length - forwardedFromRight];
            }
            return ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        }
    }

    /// <summary>고정 창 세기: 키마다 창이 끝나는 시각과 그 창의 요청 수. 창이 끝난 키는 가끔 훑어 지운다.</summary>
    public sealed class RateCounter
    {
        private const int SweepAbove = 20000;
        private readonly Dictionary<string, (long until, int count)> _hits = new Dictionary<string, (long until, int count)>();

        /// <summary>이 요청을 받아도 되면 true (센다). 아니면 false와 다시 해 볼 때까지 남은 초. max가 0 이하면 늘 true.</summary>
        public bool Allow(string key, int max, int windowSeconds, long now, out int retryAfterSeconds) => Allow(key, max, windowSeconds, now, out retryAfterSeconds, out _);

        /// <summary>first = 이 창에서 처음 거절된 요청인가.</summary>
        public bool Allow(string key, int max, int windowSeconds, long now, out int retryAfterSeconds, out bool first)
        {
            retryAfterSeconds = 0;
            first = false;
            if (max <= 0) return true;
            lock (_hits)
            {
                if (_hits.Count > SweepAbove)
                {
                    var old = new List<string>();
                    foreach (var kv in _hits) if (kv.Value.until <= now) old.Add(kv.Key);
                    foreach (var k in old) _hits.Remove(k);
                }
                if (!_hits.TryGetValue(key, out var h) || h.until <= now) h = (now + windowSeconds, 0);
                if (h.count >= max) { first = Refuse(key, h, max, now, out retryAfterSeconds); return false; }
                _hits[key] = (h.until, h.count + 1);
                return true;
            }
        }

        /// <summary>세지 않고 보기만: 이 창이 이미 다 찼나.</summary>
        public bool Full(string key, int max, long now, out int retryAfterSeconds, out bool first)
        {
            retryAfterSeconds = 0;
            first = false;
            if (max <= 0) return false;
            lock (_hits)
            {
                if (!_hits.TryGetValue(key, out var h) || h.until <= now || h.count < max) return false;
                first = Refuse(key, h, max, now, out retryAfterSeconds);
                return true;
            }
        }

        /// <summary>거절: 남은 초, 이 창의 첫 거절이면 true (수를 max + 1로 한 번만 올려 표시).</summary>
        private bool Refuse(string key, (long until, int count) h, int max, long now, out int retryAfterSeconds)
        {
            retryAfterSeconds = (int)Math.Max(1, h.until - now);
            if (h.count > max) return false;
            _hits[key] = (h.until, h.count + 1);
            return true;
        }
    }
}
