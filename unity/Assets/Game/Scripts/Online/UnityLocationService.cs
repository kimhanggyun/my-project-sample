using System;
using System.Collections;
using Game.Foundation.Geo;
using Game.Services;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace Game.Unity.Online
{
    /// <summary>
    /// 기기 위치 (서비스 설정 location = device, territory.md 3장). 한 번만 묻고 바로 끈다 (계속 추적하지 않음).
    /// Android: 처음에 위치 권한(정밀)을 묻는다. iOS: 시작할 때 시스템이 묻는다 (Player Settings의 Location Usage Description 문구).
    /// 위경도는 여기(엔진 경계)에서 한 번만 백만분의 1도 정수로 바꾼다. 규칙 계산에는 소수가 들어가지 않는다.
    /// </summary>
    public sealed class UnityLocationService : ILocationService
    {
        public const string ImplName = "device";
        private const float TimeoutSeconds = 20f;
        private const float AccuracyMeters = 100f;

        private readonly MonoBehaviour _host;
        private bool _busy;

        public UnityLocationService(MonoBehaviour host) { _host = host; }

        /// <summary>에디터에서 쓸 좌표 (에디터에는 GPS가 없음 — 설정 fakeLocation). 없으면 에디터도 기기처럼 시도.</summary>
        public GeoPoint? EditorPoint { get; set; }

        public bool IsAvailable => true;

        public void Request(Action<LocationResult> done)
        {
#if UNITY_EDITOR
            if (EditorPoint != null) { done?.Invoke(new LocationResult { Ok = true, Point = EditorPoint.Value }); return; }
#endif
            if (_busy) { done?.Invoke(new LocationResult { Ok = false, Reason = LocationReasons.Unavailable }); return; }
            _busy = true;
            _host.StartCoroutine(Run(r => { _busy = false; done?.Invoke(r); }));
        }

        private static IEnumerator Run(Action<LocationResult> done)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.FineLocation))
            {
                bool? granted = null;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => granted = true;
                callbacks.PermissionDenied += _ => granted = false;
                callbacks.PermissionDeniedAndDontAskAgain += _ => granted = false;
                Permission.RequestUserPermission(Permission.FineLocation, callbacks);
                float waited = 0f;
                while (granted == null && waited < 60f) { waited += Time.unscaledDeltaTime; yield return null; }
                if (granted != true) { done(Fail(LocationReasons.Denied)); yield break; }
            }
            if (!Input.location.isEnabledByUser) { done(Fail(LocationReasons.Denied)); yield break; } // 기기의 위치 설정이 꺼짐
#endif
            Input.location.Start(AccuracyMeters, AccuracyMeters);
            float t = 0f;
            while (Input.location.status == LocationServiceStatus.Initializing && t < TimeoutSeconds)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            var status = Input.location.status;
            if (status != LocationServiceStatus.Running)
            {
                Input.location.Stop();
                done(Fail(status == LocationServiceStatus.Failed ? LocationReasons.Denied : LocationReasons.Unavailable));
                yield break;
            }
            var d = Input.location.lastData;
            bool mock = IsMock();
            Input.location.Stop();
            var point = new GeoPoint((long)Math.Round((double)d.latitude * GeoPoint.Scale), (long)Math.Round((double)d.longitude * GeoPoint.Scale));
            done(point.IsValid ? new LocationResult { Ok = true, Point = point, Mock = mock } : Fail(LocationReasons.Unavailable));
        }

        /// <summary>이보다 오래된 위치의 표시는 보지 않는다 (가짜 위치 앱을 끈 뒤에도 옛 위치가 남아 있을 수 있음).</summary>
        private const long MockFreshNanos = 120L * 1_000_000_000L;

        /// <summary>
        /// 방금 받은 위치를 가짜 위치 앱이 만들었나 (R-200). Unity의 위치에는 이 표시가 없어 Android에 직접 묻는다: 방법(GPS · 통신망 · 합침)마다 마지막 위치 가운데
        /// 2분 안의 것이 하나라도 모의 위치면 true. 물어보지 못하면 false (정상 사용자를 막지 않는 쪽). iOS · 에디터는 늘 false.
        /// </summary>
        private static bool IsMock()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var manager = activity.Call<AndroidJavaObject>("getSystemService", "location");
                using var clock = new AndroidJavaClass("android.os.SystemClock");
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                string method = version.GetStatic<int>("SDK_INT") >= 31 ? "isMock" : "isFromMockProvider"; // 31부터 이름이 바뀜
                long now = clock.CallStatic<long>("elapsedRealtimeNanos");
                foreach (var provider in new[] { "gps", "network", "fused" })
                {
                    try
                    {
                        using var at = manager.Call<AndroidJavaObject>("getLastKnownLocation", provider);
                        if (at == null || at.GetRawObject() == IntPtr.Zero) continue;
                        if (now - at.Call<long>("getElapsedRealtimeNanos") <= MockFreshNanos && at.Call<bool>(method)) return true;
                    }
                    catch (AndroidJavaException) { } // 그 방법이 없는 기기 (fused는 31부터)
                }
            }
            catch (Exception e) { Debug.LogWarning("가짜 위치 확인 실패: " + e.Message); }
#endif
            return false;
        }

        private static LocationResult Fail(string reason) => new LocationResult { Ok = false, Reason = reason };
    }
}
