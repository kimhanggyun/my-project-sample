using Game.Foundation;
using Game.Unity.Boot;

namespace Game.Unity.UI
{
    /// <summary>
    /// 규칙이 돌려준 까닭 (<see cref="Why"/>: "코드|인자…") → 화면 문구 ui.why.코드. 인자가 장수 · 병종 · 자원 · 진형 id면 이름으로 바꿔 넣는다.
    /// 코드에 맞는 문구가 없으면 받은 글을 그대로 (예전 서버가 보낸 문장 등).
    /// </summary>
    public static class WhyText
    {
        private const string Prefix = "ui.why.";

        public static string Of(GameContext ctx, string why)
        {
            if (string.IsNullOrEmpty(why)) return why;
            string key = Prefix + Why.CodeOf(why);
            if (!ctx.Defs.Strings.ContainsKey(key)) return why;
            var args = Why.ArgsOf(why);
            var shown = new object[args.Length];
            for (int i = 0; i < args.Length; i++) shown[i] = Name(ctx, args[i]);
            try { return ctx.T(key, shown); }
            catch (System.FormatException) { return ctx.T(key); } // 문구의 칸 수가 인자보다 많음 (데이터 실수): 칸을 못 채워도 문장은 보인다
        }

        /// <summary>id → 화면 이름 (장수 · 병종 · 자원 · 진형). 아니면 그대로 (숫자 등).</summary>
        private static string Name(GameContext ctx, string arg)
        {
            if (string.IsNullOrEmpty(arg)) return arg;
            if (ctx.Defs.Generals.ContainsKey(arg) || ctx.State?.FindGeneral(arg) != null) return ctx.GeneralName(arg);
            if (ctx.Defs.TroopTypes.TryGetValue(arg, out var troop)) return ctx.T(troop.NameKey);
            foreach (var p in new[] { "resource.", "formation." })
                if (ctx.Defs.Strings.TryGetValue(p + arg, out var s)) return s;
            return arg;
        }
    }
}
