using System.Collections.Generic;
using System.Linq;
using Game.Flow;
using Game.Online;
using Xunit;

namespace Game.Tests.Campaign
{
    /// <summary>R-197 쿠폰: 코드를 넣으면 보상 우편, 한 계정은 같은 코드를 한 번만, 쿠폰마다 기한 · 전체 횟수.</summary>
    public class CouponTests
    {
        private const long Now = 1_800_000_000;

        private static Coupon Make(string code, long ends = 0, long max = 0) => new Coupon
        {
            Code = code, EndsAtUnixSeconds = ends, MaxUses = max,
            Rewards = { new CouponReward { Resource = "gem", Amount = 100 }, new CouponReward { Resource = "gold", Amount = 5000 } },
        };

        [Fact(DisplayName = "R-197 쿠폰 쓰기: 보상마다 우편(kind coupon), 같은 계정은 한 번만(used), 없는 코드 unknown, 기한 지나면 expired, 전체 횟수 다 차면 soldOut, 대소문자 · 빈칸 무시")]
        public void Redeem()
        {
            var book = new CouponBook();
            Assert.Equal(CouponResults.Ok, Coupons.Save(book, Make("welcome2026")));
            Assert.Equal(CouponResults.Ok, Coupons.Save(book, Make("OLD-ONE", ends: Now)));
            Assert.Equal(CouponResults.Ok, Coupons.Save(book, Make("FIRST_1", max: 1)));
            var a = new CouponUse();
            var b = new CouponUse();
            var mail = new List<Mail>();

            Assert.Equal(CouponResults.Unknown, Coupons.Redeem(book, a, "nope", Now, mail.Add).Result);
            Assert.Equal(CouponResults.Unknown, Coupons.Redeem(book, a, null, Now, mail.Add).Result);
            var ok = Coupons.Redeem(book, a, "  Welcome2026 ", Now, mail.Add);
            Assert.Equal(CouponResults.Ok, ok.Result);
            Assert.Equal(new[] { ("gem", 100L), ("gold", 5000L) }, ok.Rewards.Select(r => (r.Resource, r.Amount)));
            Assert.Equal(new[] { ("gem", 100L), ("gold", 5000L) }, mail.Select(m => (m.Resource, m.Amount)));
            Assert.All(mail, m => Assert.Equal((MailKinds.Coupon, "WELCOME2026", Now), (m.Kind, m.Note, m.CreatedAtUnixSeconds)));
            Assert.Equal(CouponResults.Used, Coupons.Redeem(book, a, "WELCOME2026", Now, mail.Add).Result);
            Assert.Equal(2, mail.Count);
            Assert.Equal(CouponResults.Ok, Coupons.Redeem(book, b, "welcome2026", Now, mail.Add).Result); // 다른 계정은 됨
            Assert.Equal(2, Coupons.Find(book, "WELCOME2026").Used);

            Assert.Equal(CouponResults.Expired, Coupons.Redeem(book, a, "old-one", Now, mail.Add).Result);
            Assert.Equal(CouponResults.Ok, Coupons.Redeem(book, a, "old-one", Now - 1, mail.Add).Result);
            Assert.Equal(CouponResults.Ok, Coupons.Redeem(book, a, "first_1", Now, mail.Add).Result);
            Assert.Equal(CouponResults.SoldOut, Coupons.Redeem(book, b, "first_1", Now, mail.Add).Result);
            Assert.Equal(CouponResults.Used, Coupons.Redeem(book, a, "first_1", Now, mail.Add).Result); // 이미 쓴 계정에게는 "이미 씀"이 먼저
        }

        [Fact(DisplayName = "R-197 쿠폰 만들기 (관리자): 코드 4 ~ 20자 영문 · 숫자 · - · _, 보상 1 ~ 5가지 곡식 · 엽전 · 금괴 양 1 이상, 같은 코드면 고치고 쓴 횟수는 그대로, 지워도 쓴 기록은 남음")]
        public void SaveAndRemove()
        {
            var book = new CouponBook();
            foreach (var bad in new[] { null, "", "abc", "한글쿠폰입니다", "has space", new string('A', 21) })
                Assert.Equal(CouponResults.BadCode, Coupons.Save(book, Make(bad)));
            Assert.Equal(CouponResults.BadReward, Coupons.Save(book, new Coupon { Code = "EMPTY" }));
            Assert.Equal(CouponResults.BadReward, Coupons.Save(book, new Coupon { Code = "WOOD", Rewards = { new CouponReward { Resource = "wood", Amount = 1 } } }));
            Assert.Equal(CouponResults.BadReward, Coupons.Save(book, new Coupon { Code = "ZERO", Rewards = { new CouponReward { Resource = "gem", Amount = 0 } } }));
            Assert.Equal(CouponResults.BadReward, Coupons.Save(book, new Coupon { Code = "HUGE", Rewards = { new CouponReward { Resource = "gem", Amount = Coupons.MaxAmount + 1 } } }));
            Assert.Empty(book.Items);

            Assert.Equal(CouponResults.Ok, Coupons.Save(book, Make("gift")));
            var me = new CouponUse();
            Assert.Equal(CouponResults.Ok, Coupons.Redeem(book, me, "GIFT", Now, null).Result);
            var edited = Make("Gift", max: 10);
            edited.Used = 99; // 관리자가 보낸 쓴 횟수는 무시
            edited.Rewards = new List<CouponReward> { new CouponReward { Resource = "supply", Amount = 7 } };
            Assert.Equal(CouponResults.Ok, Coupons.Save(book, edited));
            var now = Assert.Single(book.Items);
            Assert.Equal(("GIFT", 1L, 10L, "supply"), (now.Code, now.Used, now.MaxUses, now.Rewards.Single().Resource));

            Assert.False(Coupons.Remove(book, "none"));
            Assert.True(Coupons.Remove(book, "gift"));
            Assert.Empty(book.Items);
            Assert.Equal(CouponResults.Ok, Coupons.Save(book, Make("GIFT")));
            Assert.Equal(CouponResults.Used, Coupons.Redeem(book, me, "GIFT", Now, null).Result); // 다시 만들어도 받은 계정은 못 받음
        }

        [Fact(DisplayName = "R-197 쿠폰 (기기 안 가짜 서버): 같은 규칙 — 쓰면 우편함에 보상, 두 번째는 used, 화면 문구가 있다")]
        public void FakeServer()
        {
            var fake = new LocalOnlineService(Kit.D, Kit.Source, Kit.Clock());
            Assert.Equal(CouponResults.Ok, Coupons.Save(fake.TestCoupons, Make("TEST-1")));
            CouponResponse res = null;
            fake.RedeemCoupon("test-1", r => res = r);
            Assert.Equal(CouponResults.Ok, res.Result);
            MailListResponse box = null;
            fake.GetMail(r => box = r);
            Assert.Equal(2, box.Mail.Count(m => m.Kind == MailKinds.Coupon));
            fake.RedeemCoupon("TEST-1", r => res = r);
            Assert.Equal(CouponResults.Used, res.Result);
            fake.RedeemCoupon("x", r => res = r);
            Assert.Equal(CouponResults.Unknown, res.Result);
            foreach (var key in new[] { "ok", "unknown", "used", "expired", "soldOut" }) Assert.True(Kit.D.Strings.ContainsKey("ui.coupon." + key), key);
            Assert.True(Kit.D.Strings.ContainsKey("ui.mail.kind.coupon"));
        }
    }
}
