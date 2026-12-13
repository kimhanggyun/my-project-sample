using System;
using System.Collections.Generic;
using Game.Economy;
using Game.Online;

namespace Game.Flow
{
    /// <summary>쿠폰 하나 (R-197): 관리자가 만든다. 코드는 대문자로 맞춘 글자 (<see cref="Coupons.Normalize"/>).</summary>
    public sealed class Coupon
    {
        public string Code { get; set; }
        public List<CouponReward> Rewards { get; set; } = new List<CouponReward>();
        /// <summary>이 시각부터 못 쓴다 (unix 초, 0 = 기한 없음).</summary>
        public long EndsAtUnixSeconds { get; set; }
        /// <summary>모든 계정을 합쳐 쓸 수 있는 횟수 (0 = 제한 없음).</summary>
        public long MaxUses { get; set; }
        /// <summary>지금까지 쓴 횟수 (서버가 센다 — 관리자가 고쳐도 그대로).</summary>
        public long Used { get; set; }
        /// <summary>관리자 메모 (유저에게 보이지 않음).</summary>
        public string Note { get; set; }
    }

    /// <summary>게임 하나의 쿠폰 목록 (서버 저장소, 세이브 밖).</summary>
    public sealed class CouponBook
    {
        public List<Coupon> Items { get; set; } = new List<Coupon>();
    }

    /// <summary>계정 하나가 쓴 쿠폰 코드 (서버 저장소, 세이브 밖: 기기가 고칠 수 없다).</summary>
    public sealed class CouponUse
    {
        public List<string> Codes { get; set; } = new List<string>();
    }

    /// <summary>
    /// 쿠폰 (R-197, 2026-12-13 사용자 "내 정보에 쿠폰 입력"): 코드를 넣으면 보상이 우편(kind coupon)으로 온다.
    /// 한 계정은 같은 코드를 한 번만, 쿠폰마다 기한 · 전체 횟수. 참고 서버와 기기 안 가짜 서버가 같은 코드를 쓴다.
    /// </summary>
    public static class Coupons
    {
        public const int MinLength = 4, MaxLength = 20, MaxRewards = 5;
        public const long MaxAmount = 1_000_000_000;

        /// <summary>코드 맞추기: 앞뒤 빈칸을 떼고 대문자로. 빈 글이면 null.</summary>
        public static string Normalize(string code)
        {
            if (code == null) return null;
            string t = code.Trim().ToUpperInvariant();
            return t.Length == 0 ? null : t;
        }

        /// <summary>쓸 수 있는 코드 모양: 맞춘 뒤 4 ~ 20자, 영문 대문자 · 숫자 · - · _.</summary>
        public static bool ValidCode(string code)
        {
            string c = Normalize(code);
            if (c == null || c.Length < MinLength || c.Length > MaxLength) return false;
            foreach (char ch in c)
                if (!((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_')) return false;
            return true;
        }

        public static Coupon Find(CouponBook book, string code)
        {
            string c = Normalize(code);
            if (book?.Items == null || c == null) return null;
            foreach (var x in book.Items) if (x != null && x.Code == c) return x;
            return null;
        }

        /// <summary>
        /// 쿠폰 쓰기: 모르는 코드 unknown → 이 계정이 이미 씀 used → 기한 지남 expired → 전체 횟수 다 참 soldOut → 되면 ok.
        /// 되면 쓴 기록을 남기고 보상마다 우편을 만들어 send로 보낸다.
        /// </summary>
        public static CouponResponse Redeem(CouponBook book, CouponUse use, string code, long nowUnixSeconds, Action<Mail> send)
        {
            var res = new CouponResponse { Result = CouponResults.Unknown };
            var cp = Find(book, code);
            if (cp == null || use == null) return res;
            if (use.Codes == null) use.Codes = new List<string>();
            if (use.Codes.Contains(cp.Code)) { res.Result = CouponResults.Used; return res; }
            if (cp.EndsAtUnixSeconds > 0 && nowUnixSeconds >= cp.EndsAtUnixSeconds) { res.Result = CouponResults.Expired; return res; }
            if (cp.MaxUses > 0 && cp.Used >= cp.MaxUses) { res.Result = CouponResults.SoldOut; return res; }
            use.Codes.Add(cp.Code);
            cp.Used++;
            foreach (var r in cp.Rewards ?? new List<CouponReward>())
            {
                if (r == null || r.Resource == null || r.Amount <= 0) continue;
                send?.Invoke(new Mail { Kind = MailKinds.Coupon, Resource = r.Resource, Amount = r.Amount, Note = cp.Code, CreatedAtUnixSeconds = nowUnixSeconds });
                res.Rewards.Add(new CouponReward { Resource = r.Resource, Amount = r.Amount });
            }
            res.Result = CouponResults.Ok;
            return res;
        }

        /// <summary>
        /// 관리자: 쿠폰 만들기 · 고치기 (같은 코드면 바꾸고 쓴 횟수는 그대로). 답 = ok · badCode · badReward.
        /// 보상은 곡식 · 엽전 · 금괴, 1 ~ 5가지, 양 1 이상.
        /// </summary>
        public static string Save(CouponBook book, Coupon c)
        {
            if (book == null || c == null || !ValidCode(c.Code)) return CouponResults.BadCode;
            if (c.Rewards == null || c.Rewards.Count == 0 || c.Rewards.Count > MaxRewards) return CouponResults.BadReward;
            var rewards = new List<CouponReward>();
            foreach (var r in c.Rewards)
            {
                if (r == null || r.Amount <= 0 || r.Amount > MaxAmount) return CouponResults.BadReward;
                if (r.Resource != ResourceIds.Supply && r.Resource != ResourceIds.Gold && r.Resource != ResourceIds.Gem) return CouponResults.BadReward;
                rewards.Add(new CouponReward { Resource = r.Resource, Amount = r.Amount });
            }
            string code = Normalize(c.Code);
            if (book.Items == null) book.Items = new List<Coupon>();
            var old = Find(book, code);
            long used = old?.Used ?? 0;
            if (old != null) book.Items.Remove(old);
            book.Items.Add(new Coupon
            {
                Code = code, Rewards = rewards, Used = used, Note = c.Note,
                EndsAtUnixSeconds = Math.Max(0, c.EndsAtUnixSeconds), MaxUses = Math.Max(0, c.MaxUses),
            });
            return CouponResults.Ok;
        }

        /// <summary>관리자: 쿠폰 지우기 (이미 쓴 계정의 기록은 남는다 — 같은 코드를 다시 만들어도 그 계정은 못 씀).</summary>
        public static bool Remove(CouponBook book, string code)
        {
            var old = Find(book, code);
            return old != null && book.Items.Remove(old);
        }
    }
}
