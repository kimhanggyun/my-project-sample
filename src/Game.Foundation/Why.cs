using System;
using System.Globalization;

namespace Game.Foundation
{
    /// <summary>
    /// 규칙이 "안 되는 까닭"을 돌려주는 모양 (dev-rules: 문구는 데이터): 영문 코드 + 인자를 "코드|인자|인자" 한 줄로.
    /// 화면은 문구 키 ui.why.코드 에 인자를 넣어 보여 준다 (장수 · 병종 id는 이름으로). 서버 기록 · 테스트는 코드를 본다.
    /// 예전에는 규칙 코드가 한국어 문장을 만들어 화면이 그대로 보여 줬다 (2026-12-06 검토 4-6).
    /// </summary>
    public static class Why
    {
        public const char Separator = '|';

        public static string Of(string code, params object[] args)
        {
            if (args == null || args.Length == 0) return code;
            var parts = new string[args.Length + 1];
            parts[0] = code;
            for (int i = 0; i < args.Length; i++) parts[i + 1] = (Convert.ToString(args[i], CultureInfo.InvariantCulture) ?? "").Replace(Separator, '/');
            return string.Join(Separator.ToString(), parts);
        }

        /// <summary>까닭의 코드 (인자를 뺀 앞부분).</summary>
        public static string CodeOf(string why)
        {
            if (why == null) return null;
            int i = why.IndexOf(Separator);
            return i < 0 ? why : why.Substring(0, i);
        }

        /// <summary>까닭의 인자 (없으면 빈 배열).</summary>
        public static string[] ArgsOf(string why)
        {
            if (why == null) return new string[0];
            int i = why.IndexOf(Separator);
            return i < 0 ? new string[0] : why.Substring(i + 1).Split(Separator);
        }

        public static bool Is(string why, string code) => why != null && CodeOf(why) == code;

        /// <summary>그 까닭이 이 id(장수 · 병종 …)를 인자로 들고 있나.</summary>
        public static bool Mentions(string why, string id) => id != null && Array.IndexOf(ArgsOf(why), id) >= 0;
    }
}
