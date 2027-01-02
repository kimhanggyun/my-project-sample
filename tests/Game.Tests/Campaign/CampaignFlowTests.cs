using System;
using System.Collections.Generic;
using System.Linq;
using Game.Battle.Model.Simulation;
using Game.Campaign;
using Game.Campaign.Captivity;
using Game.Campaign.Roster;
using Game.Campaign.Save;
using Game.Campaign.Troops;
using Game.Data.Defs;
using Game.Data.Json;
using Game.Data.Validation;
using Game.Economy;
using Game.Flow;
using Game.Foundation.Math;
using Game.Foundation.Random;
using Game.Foundation.Save;
using Game.Foundation.Time;
using Game.Progression;
using Xunit;
using static Game.Tests.TestData;

namespace Game.Tests.Campaign
{
    internal static class Kit
    {
        private static DefinitionSet _d;
        public static DefinitionSet D => _d ?? (_d = Real());
        public static FileDataSource Source => new FileDataSource(DataRoot);
        public static ManualTimeProvider Clock() => new ManualTimeProvider(new DateTimeOffset(2026, 11, 4, 0, 0, 0, TimeSpan.Zero));

        /// <summary>
        /// 예전 처음 지급과 같은 규모의 군대 (army-v2.md 이전 테스트용): 대장군(Lv21)으로 군단 3개 × 병종 4칸,
        /// 병종 묶음 병력 = 예전 부대 13개를 병종별로 더한 것. 처음 편성(십부장 · 보병 한 칸)을 따로 보는 테스트는 CreateNewGame을 그대로 쓴다.
        /// </summary>
        public static CampaignState Veteran()
        {
            var s = Game.Campaign.StartingKitService.CreateNewGame(D);
            s.LordLevel = 21;
            foreach (var (type, n) in new[] { ("infantry", 10500L), ("spearman", 8500L), ("archer", 9000L), ("cavalry", 6000L) })
                Game.Campaign.Roster.Army.EnsurePool(D, s, type).Troops = n;
            s.Compositions.Clear();
            void Corps(string g, string f, string role, params (string, long)[] picks)
            {
                var c = new Game.Campaign.Roster.CorpsComposition { GeneralId = g, Formation = f, Role = role };
                foreach (var (u, n) in picks) c.Picks.Add(new Game.Campaign.Roster.TroopPick { UnitId = u, Troops = n });
                s.Compositions.Add(c);
            }
            // R-159: 군단마다 병종 하나 (대장군 = 군단 9개까지). 상성 시험이 쓰는 창병 · 보병 · 궁병 (합 26,500 — 예전 3칸 × 3군단 27,500과 비슷한 힘)
            Corps("general_a", "fishScale", "vanguard", ("spearman", 8500));
            Corps("general_b", "craneWing", "flank", ("infantry", 9000));
            Corps("general_c", "square", "rear", ("archer", 9000));
            foreach (var f in new[] { "fishScale", "craneWing" }) if (!s.LearnedFormations.Contains(f)) s.LearnedFormations.Add(f); // 처음엔 방진 · 장사만 (R-218)
            return s;
        }
    }

    /// <summary>스텝 데이터·해금 (story.md 1장, 2장).</summary>
    public class StepTests
    {
    }

    /// <summary>출진 → 전투 → 결과 반영 (story.md 4·5장, flow.md 3장).</summary>
    public class StoryFlowTests
    {
        private static StoryFlow Flow(ManualTimeProvider clock = null) => new StoryFlow(Kit.D, Kit.Source, clock ?? Kit.Clock());

    }

    /// <summary>포로·구출·등용 (captivity.md).</summary>
    public class CaptivityTests
    {
        private static CaptivityService Svc(ManualTimeProvider clock, string flags = null) => new CaptivityService(Kit.D, Flags(Kit.D, flags), clock);

        [Fact(DisplayName = "포로 스위치(capture)를 끄면 잡히지 않는다")]
        public void CaptureOff()
        {
            var state = Kit.Veteran();
            Svc(Kit.Clock(), "{\"capture\": false}").CaptureOwn(state, "general_a", "camp_north");
            Assert.Equal(GeneralStatus.Available, state.FindGeneral("general_a").Status);
        }

        [Fact(DisplayName = "등용 성공률 = 기본 + 성향 + 세뇌 보너스")]
        public void RecruitChance()
        {
            var svc = Svc(Kit.Clock());
            var r = Kit.D.Campaign;
            var p = new PrisonerState { GeneralId = "enemy_general_01" }; // 오만
            Assert.Equal(r.RecruitBaseChance + r.TemperamentRecruitBonus["arrogant"], svc.RecruitChance(p));
            p.BrainwashBonus = true;
            Assert.Equal(r.RecruitBaseChance + r.TemperamentRecruitBonus["arrogant"] + r.BrainwashBonus, svc.RecruitChance(p));
        }

        [Fact(DisplayName = "등용: 실패하면 계속 감금되고 재시도 대기 3시간, 성공하면 아군 장수(기본 스킬 포함)")]
        public void RecruitRetry()
        {
            var clock = Kit.Clock();
            var state = Kit.Veteran();
            var svc = Svc(clock);
            svc.AddPrisoner(state, "enemy_general_01", false);
            var rng = new SeededRandom(1);
            int attempts = 0;
            RecruitOutcome o;
            do
            {
                o = svc.TryRecruit(state, "enemy_general_01", rng);
                attempts++;
                if (o == RecruitOutcome.FailedKept)
                {
                    Assert.False(svc.CanAttemptRecruit(state, "enemy_general_01"));
                    Assert.Equal(RecruitOutcome.NotAllowed, svc.TryRecruit(state, "enemy_general_01", rng));
                    clock.Advance(TimeSpan.FromHours(3));
                }
            } while (o != RecruitOutcome.Recruited && attempts < 100);
            Assert.Equal(RecruitOutcome.Recruited, o);
            var g = state.FindGeneral("enemy_general_01");
            Assert.NotNull(g);
            Assert.Contains("warCry", g.LearnedSkills);
            Assert.Null(state.FindPrisoner("enemy_general_01"));
        }

        [Fact(DisplayName = "등용 불가 장수·등용 스위치 꺼짐 → 시도할 수 없고 해방만")]
        public void NotRecruitable()
        {
            var state = Kit.Veteran();
            var svc = Svc(Kit.Clock());
            svc.AddPrisoner(state, "enemy_general_03", false); // recruitable: false
            Assert.Equal(RecruitOutcome.NotAllowed, svc.TryRecruit(state, "enemy_general_03", new SeededRandom(1)));
            var off = Svc(Kit.Clock(), "{\"recruitment\": false}");
            off.AddPrisoner(state, "enemy_general_01", false);
            Assert.Equal(RecruitOutcome.NotAllowed, off.TryRecruit(state, "enemy_general_01", new SeededRandom(1)));
        }

        [Fact(DisplayName = "재시도 스위치를 끄면 실패 시 해방, 해방하면 보상 (스위치를 끄면 보상 없음)")]
        public void ReleaseAndReward()
        {
            var state = Kit.Veteran();
            long gold = state.Wallet[ResourceIds.Gold];
            var svc = Svc(Kit.Clock(), "{\"recruitRetry\": false}");
            svc.AddPrisoner(state, "enemy_general_01", false);
            var rng = new SeededRandom(3);
            RecruitOutcome o;
            do
            {
                if (state.FindPrisoner("enemy_general_01") == null) svc.AddPrisoner(state, "enemy_general_01", false);
                if (state.FindGeneral("enemy_general_01") != null) state.Generals.RemoveAll(x => x.GeneralId == "enemy_general_01");
                o = svc.TryRecruit(state, "enemy_general_01", rng);
            } while (o != RecruitOutcome.FailedReleased);
            Assert.Null(state.FindPrisoner("enemy_general_01"));
            Assert.True(state.Wallet[ResourceIds.Gold] > gold);

            var s2 = Kit.Veteran();
            var noReward = Svc(Kit.Clock(), "{\"releaseReward\": false}");
            noReward.AddPrisoner(s2, "enemy_general_02", false);
            Assert.Empty(noReward.Release(s2, "enemy_general_02"));
            Assert.Equal(Kit.Veteran().Wallet[ResourceIds.Gold], s2.Wallet[ResourceIds.Gold]);
        }
    }

    /// <summary>장수 부상·부상병 (battle.md 2.5.3, R-9).</summary>
    public class InjuryCasualtyTests
    {
        [Fact(DisplayName = "중상은 출전 불가, 경상은 능력치 × 0.9, 시간이 지나면 회복, 돈으로 즉시 치료")]
        public void Injuries()
        {
            var clock = Kit.Clock();
            var state = Kit.Veteran();
            var svc = new InjuryService(Kit.D, Flags(Kit.D), clock);
            var a = state.FindGeneral("general_a");
            Fix lead = CorpsValidator.EffectiveStat(Kit.D, a, "leadership");
            svc.Apply(state, "general_a", InjuryKinds.Light);
            Assert.True(GeneralStatus.CanDeploy(a.Status));
            Assert.Equal(lead * Kit.D.Balance.LightInjuryStatMultiplier, CorpsValidator.EffectiveStat(Kit.D, a, "leadership"));
            svc.Apply(state, "general_a", InjuryKinds.Heavy);
            Assert.False(GeneralStatus.CanDeploy(a.Status));
            svc.Apply(state, "general_a", InjuryKinds.Light); // 중상을 경상으로 덮어쓰지 않음
            Assert.Equal(GeneralStatus.SeriousInjury, a.Status);
            Assert.Equal(6 * Kit.D.Campaign.HealGoldPerHourLeft, svc.HealCost(a));
            clock.Advance(TimeSpan.FromHours(6));
            svc.Recover(state);
            Assert.Equal(GeneralStatus.Available, a.Status);

            svc.Apply(state, "general_b", InjuryKinds.Heavy);
            long gold = state.Wallet[ResourceIds.Gold];
            Assert.True(svc.HealNow(state, "general_b"));
            Assert.Equal(GeneralStatus.Available, state.FindGeneral("general_b").Status);
            Assert.Equal(gold - 6 * Kit.D.Campaign.HealGoldPerHourLeft, state.Wallet[ResourceIds.Gold]);
        }

        [Fact(DisplayName = "부상 스위치를 끄면 부상 없음")]
        public void InjuryOff()
        {
            var state = Kit.Veteran();
            new InjuryService(Kit.D, Flags(Kit.D, "{\"generalInjury\": false}"), Kit.Clock()).Apply(state, "general_a", InjuryKinds.Heavy);
            Assert.Equal(GeneralStatus.Available, state.FindGeneral("general_a").Status);
        }

        [Fact(DisplayName = "N-9 손실 1,000 → 부상 400·사망 600, 치료하면 병력으로 돌아온다")]
        public void Casualties()
        {
            var unit = new UnitState { UnitId = "u", TroopType = "infantry", Troops = 3000 };
            var (wounded, dead) = CasualtyService.Apply(Kit.D.Balance, Flags(Kit.D), unit, 1000);
            Assert.Equal((400L, 600L), (wounded, dead));
            Assert.Equal(2000, unit.Troops);
            Assert.Equal(400, unit.Wounded);
            Assert.Equal(400, CasualtyService.Heal(unit, 1000));
            Assert.Equal(2400, unit.Troops);
            Assert.Equal(0, unit.Wounded);
        }
    }

    /// <summary>성장: 기록 카운터·보상 규칙 엔진, 부대 결속 (general-growth.md 2.3, battle.md 2.19.1).</summary>
    public class GrowthTests
    {
        [Fact(DisplayName = "일기토 100점마다 무력 +1 (기본 1승 = 1점), 승패 차 50 이상이면 특성 한 번만")]
        public void Rewards()
        {
            var counters = new Dictionary<string, long>();
            var granted = new Dictionary<string, long>();
            var flags = Flags(Kit.D);
            for (int i = 0; i < 99; i++) GrowthEngine.RecordContest(counters, "duel", "win");
            var at99 = GrowthEngine.Evaluate(Kit.D.GrowthTracks, flags, counters, granted);
            Assert.DoesNotContain(at99, r => r.Stat == "might");
            Assert.Single(at99, r => r.Trait == "fierce"); // 승패 차 99 ≥ 50
            GrowthEngine.RecordContest(counters, "duel", "win");
            var rewards = GrowthEngine.Evaluate(Kit.D.GrowthTracks, flags, counters, granted);
            Assert.Single(rewards, r => r.Stat == "might" && r.Add == Fix.FromInt(1));
            Assert.DoesNotContain(rewards, r => r.Trait == "fierce"); // 한 번만
            Assert.Empty(GrowthEngine.Evaluate(Kit.D.GrowthTracks, flags, counters, granted)); // 두 번 주지 않음
            Assert.Equal(100, counters["duelStreak"]);
            GrowthEngine.RecordContest(counters, "duel", "loss");
            Assert.Equal(0, counters["duelStreak"]);
            Assert.Equal(99, counters["duelWinLossDiff"]);
        }

        [Fact(DisplayName = "성장 스위치(duelGrowth)를 끄면 보상 없음")]
        public void GrowthOff()
        {
            var counters = new Dictionary<string, long> { ["duelPoints"] = 300 };
            Assert.Empty(GrowthEngine.Evaluate(Kit.D.GrowthTracks, Flags(Kit.D, "{\"duelGrowth\": false}"), counters, new Dictionary<string, long>()));
        }

        [Fact(DisplayName = "R-210 부대 사기: 승리 +2, 패배 −1, 70 ~ 100, 스위치를 끄면 그대로")]
        public void UnitMoraleRules()
        {
            var r = Kit.D.Campaign;
            var on = Flags(Kit.D);
            Assert.Equal((Fix.FromInt(70), Fix.FromInt(100)), (r.MoraleBase, r.MoraleMax));
            Assert.Equal(Fix.FromInt(82), UnitMorale.After(r, on, Fix.FromInt(80), true));
            Assert.Equal(Fix.FromInt(79), UnitMorale.After(r, on, Fix.FromInt(80), false));
            Assert.Equal(r.MoraleBase, UnitMorale.After(r, on, r.MoraleBase, false));
            Assert.Equal(r.MoraleMax, UnitMorale.After(r, on, r.MoraleMax, true));
            Assert.Equal(Fix.FromInt(77), UnitMorale.After(r, Flags(Kit.D, "{\"moraleGain\": false}"), Fix.FromInt(77), true));
        }
    }

    public class SaveV2Tests
    {
    }
}
