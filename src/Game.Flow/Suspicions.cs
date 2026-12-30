using System;
using System.Collections.Generic;
using Game.Territory;

namespace Game.Flow
{
    public static class SuspicionKinds
    {
        /// <summary>갈 수 없는 속도로 옮긴 위치에서 꽂으려 함 (R-199). A = km, B = 분.</summary>
        public const string Travel = "travel";
        /// <summary>가짜 위치 앱을 켠 채 꽂으려 함 (R-200). 기록만 — 켜 둔 동안은 늘 거절되므로 따로 막지 않는다.</summary>
        public const string Mock = "mock";
        /// <summary>분당 요청 수 · 전투 제출 수를 넘음 (server.md 5.1).</summary>
        public const string Requests = "requests";
        public const string Battles = "battles";
    }

    /// <summary>의심스러운 일 하나. 좌표 · 기기 주소는 남기지 않는다.</summary>
    public sealed class SuspicionEntry
    {
        public string Kind { get; set; }
        /// <summary>처음 일어난 시각. 짧은 사이에 되풀이되면 한 줄에 Count만 는다.</summary>
        public long AtUnixSeconds { get; set; }
        public int Count { get; set; }
        /// <summary>종류마다 뜻이 다른 수 (travel: km · 분).</summary>
        public long A { get; set; }
        public long B { get; set; }
    }

    /// <summary>계정 하나의 의심 기록 (R-199). 관리자만 본다.</summary>
    public sealed class SuspicionRecord
    {
        /// <summary>오래된 것 먼저.</summary>
        public List<SuspicionEntry> Entries { get; set; } = new List<SuspicionEntry>();
        /// <summary>마지막으로 일어난 시각 (목록 차례, 0 = 없음 · 지움).</summary>
        public long LastAtUnixSeconds { get; set; }
        /// <summary>이 시각까지 새 깃발을 꽂을 수 없다 (0 = 막지 않음).</summary>
        public long PlantBlockedUntilUnixSeconds { get; set; }
        /// <summary>마지막으로 막은 시각: 그 전 일은 다음 막기에 세지 않는다.</summary>
        public long BlockedAtUnixSeconds { get; set; }
    }

    /// <summary>의심 기록 더하기 · 막기 (R-199, 서버가 부른다).</summary>
    public static class Suspicions
    {
        /// <summary>종류마다 남기는 최대 줄 수 · 줄을 지우는 기한 (초).</summary>
        public const int KeepPerKind = 10;
        public const long KeepSeconds = 30 * 86400;

        /// <summary>한 번 더하기: 같은 종류의 마지막 줄이 gapSeconds 안이면 그 줄의 횟수만 늘린다 (연달아 누른 것 = 한 번).</summary>
        public static void Add(SuspicionRecord rec, string kind, long now, long gapSeconds, long a = 0, long b = 0)
        {
            if (rec.Entries == null) rec.Entries = new List<SuspicionEntry>();
            rec.Entries.RemoveAll(e => e == null || e.AtUnixSeconds < now - KeepSeconds);
            rec.LastAtUnixSeconds = now;
            var last = rec.Entries.FindLast(e => e.Kind == kind);
            if (last != null && now - last.AtUnixSeconds < gapSeconds) { last.Count++; return; }
            rec.Entries.Add(new SuspicionEntry { Kind = kind, AtUnixSeconds = now, Count = 1, A = a, B = b });
            if (rec.Entries.FindAll(e => e.Kind == kind).Count > KeepPerKind) rec.Entries.Remove(rec.Entries.Find(e => e.Kind == kind));
        }

        /// <summary>이동 속도에 걸림: 기록하고, travelStrikeHours 안에 travelStrikes번이면 travelBlockHours 동안 꽂기를 막는다.</summary>
        public static void AddTravel(FlagDefs fd, SuspicionRecord rec, Travel.Result travel, long now)
        {
            Add(rec, SuspicionKinds.Travel, now, fd.TravelStrikeGapSeconds, travel.Km, travel.Minutes);
            if (fd.TravelStrikes <= 0 || PlantBlocked(rec, now)) return;
            int strikes = rec.Entries.FindAll(e => e.Kind == SuspicionKinds.Travel && e.AtUnixSeconds > now - fd.TravelStrikeSeconds && e.AtUnixSeconds > rec.BlockedAtUnixSeconds).Count;
            if (strikes < fd.TravelStrikes) return;
            rec.BlockedAtUnixSeconds = now;
            rec.PlantBlockedUntilUnixSeconds = now + fd.TravelBlockSeconds;
        }

        public static bool PlantBlocked(SuspicionRecord rec, long now) => rec != null && rec.PlantBlockedUntilUnixSeconds > now;

        /// <summary>관리자: 기록을 지우고 막은 것을 푼다.</summary>
        public static void Clear(SuspicionRecord rec)
        {
            rec.Entries = new List<SuspicionEntry>();
            rec.LastAtUnixSeconds = rec.PlantBlockedUntilUnixSeconds = rec.BlockedAtUnixSeconds = 0;
        }
    }
}
