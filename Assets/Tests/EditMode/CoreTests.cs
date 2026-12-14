using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace PinballRoguelite.Tests
{
    public sealed class CoreTests
    {
        [Test]
        public void PlayerLaunchIsNotBlockedByTheLegacyShotCount()
        {
            GameObject screenObject = new GameObject("GameplayScreenProbe");
            try
            {
                GameplayScreen screen = screenObject.AddComponent<GameplayScreen>();
                FieldInfo shotsUsed = typeof(GameplayScreen).GetField("<ShotsUsed>k__BackingField",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(shotsUsed, Is.Not.Null);
                shotsUsed.SetValue(screen, 99);

                Assert.That(screen.CanLaunchPlayerMarble, Is.True,
                    "Player input must remain available after the old per-battle shot count; only an active launch, reward, result, or non-player turn may lock it.");
            }
            finally
            {
                Object.DestroyImmediate(screenObject);
            }
        }

        [Test]
        public void LeftWallCoversTheEntireLeftMultiplierExit()
        {
            PinballBoard board = new PinballBoard();
            try
            {
                board.Build(LevelConfig.For(BattleLevelType.Normal), 9021);

                ScoringZone leftZone = null;
                foreach (ScoringZone zone in board.Root.GetComponentsInChildren<ScoringZone>())
                {
                    if (leftZone == null || zone.transform.position.x < leftZone.transform.position.x)
                        leftZone = zone;
                }

                BoxCollider2D leftWall = board.Root.Find("LeftWall").GetComponent<BoxCollider2D>();
                BoxCollider2D leftZoneCollider = leftZone.GetComponent<BoxCollider2D>();
                Assert.That(leftWall.bounds.min.y, Is.LessThanOrEqualTo(leftZoneCollider.bounds.min.y + .001f),
                    "The left rim must cover the full left multiplier exit, leaving no corner pocket beside the first divider.");
            }
            finally
            {
                if (board.Root != null) Object.DestroyImmediate(board.Root.gameObject);
            }
        }

        [Test]
        public void LegacyCatalogueStillContainsTheEliteAndFinalBoss()
        {
            var run = new RunState();
            run.StartNewRun();
            Assert.That(run.Progression.levels.Length, Is.EqualTo(5));
            for (int level = 1; level <= 5; level++)
            {
                BattleLevel active = run.ActiveLevel;
                Assert.That(active.Number, Is.EqualTo(level));
                Assert.That(active.Type, Is.EqualTo(level == 5 ? BattleLevelType.Boss : level == 3 ? BattleLevelType.Elite : BattleLevelType.Normal));
                Assert.That(run.CompleteLevel(active), Is.True);
                Assert.That(run.CompleteLevel(active), Is.False);
            }
            Assert.That(run.ActiveLevel, Is.Null);
        }

        [Test]
        public void ContinuousLevelIdsDoNotWrapAtThemeBoundaries()
        {
            for (int id = 1; id <= 1001; id++)
            {
                var level = BattleProgression.ForLevel(id);
                Assert.That(level.LevelId, Is.EqualTo(id));
                Assert.That(level.Encounter.normalMin, Is.Positive);
                Assert.That(level.Encounter.normalPool, Has.Length.EqualTo(level.Encounter.normalMin));
                foreach (var monster in level.Encounter.normalPool)
                    Assert.That(monster, Is.Not.Null.And.Not.Empty);
            }
        }

        [Test]
        public void SplitMarblesShareOneLaunchDamageBudget()
        {
            var score = new ScoreManager();
            score.Reset();
            score.BeginLaunch(8, 3f);
            score.RegisterMarble(1);
            score.AddBumperScore(1, 12);
            score.DetachMarble(1);
            score.RegisterMarble(2);
            score.RegisterMarble(3);
            score.AddBumperScore(2, 12);
            score.AddBumperScore(3, 12);
            score.SettleMarble(2, 1f);
            score.SettleMarble(3, 2f);
            Assert.That(score.FinishLaunch(), Is.EqualTo(34));
        }

        [Test]
        public void EachEffectiveBumperCollisionAddsDamage()
        {
            var score = new ScoreManager();
            score.BeginLaunch(8, 3f);
            score.RegisterMarble(1);
            score.RegisterMarble(2);

            score.AddBumperScore(1, 10);
            score.AddBumperScore(1, 30);
            score.AddBumperScore(2, 20);

            score.SettleMarble(1, 1f);
            score.SettleMarble(2, 1f);
            Assert.That(score.FinishLaunch(), Is.EqualTo(17));
        }

        [Test]
        public void MarbleBuildCatalogProvidesSixBalancedVariants()
        {
            Assert.That(MarbleCatalog.All.Count, Is.EqualTo(6));
            Assert.That(MarbleCatalog.Get(MarbleCatalog.Normal).EnhancedCollisionCount, Is.EqualTo(6));
            Assert.That(MarbleCatalog.Get(MarbleCatalog.Split).CanSplit, Is.True);
            Assert.That(MarbleCatalog.Get(MarbleCatalog.Gravity).GravityScaleMultiplier, Is.GreaterThan(1f));
            Assert.That(MarbleCatalog.Get(MarbleCatalog.Pierce).PierceNormalBumperCount, Is.EqualTo(2));
            Assert.That(MarbleCatalog.Get(MarbleCatalog.Bounce).BaseCollisionMultiplier, Is.LessThan(1f));
            Assert.That(MarbleCatalog.Get(MarbleCatalog.Lucky).ExtraStarRewards, Is.EqualTo(1));

            var score = new ScoreManager();
            score.BeginLaunch(8, 3f);
            score.RegisterMarble(1);
            for (var index = 0; index < 10; index++) score.AddBumperScore(1, 1.2f);
            score.SettleMarble(1, 1f);
            Assert.That(score.EffectiveCollisionCount, Is.EqualTo(CombatBalanceConfig.MaximumEffectiveCollisions));
            Assert.That(score.FinishLaunch(), Is.EqualTo(37));
        }

        [Test]
        public void RunStateKeepsTwoChosenMarblesUntilANewRun()
        {
            var runState = new RunState();
            runState.StartNewRun();
            Assert.That(runState.SetEquippedMarbles(new[] { MarbleCatalog.Gravity, MarbleCatalog.Lucky }), Is.True);
            Assert.That(runState.EquippedMarbleIds, Is.EqualTo(new[] { MarbleCatalog.Gravity, MarbleCatalog.Lucky }));
            runState.StartNewRun();
            Assert.That(runState.EquippedMarbleIds, Is.EqualTo(new[] { MarbleCatalog.Normal, MarbleCatalog.Normal }));
        }

        [Test]
        public void OpeningCoreAndTriggerLevelsRespectRunRules()
        {
            RunState runState = new RunState();
            runState.StartNewRun();

            Assert.That(runState.ChooseOpeningCore(TriggerId.Explosion), Is.True);
            Assert.That(runState.ChooseOpeningCore(TriggerId.Lifesteal), Is.False);
            Assert.That(runState.Triggers.TryConsumePendingCore(out TriggerId pendingCore), Is.True);
            Assert.That(pendingCore, Is.EqualTo(TriggerId.Explosion));
            Assert.That(runState.ChooseOpeningCore(TriggerId.Chain), Is.False);

            RunTriggerState triggerState = new RunTriggerState();
            Assert.That(triggerState.TryInstall("R0C0", TriggerId.Explosion, 6), Is.True);
            Assert.That(triggerState.TryUpgrade(TriggerId.Explosion, 3, out InstalledTrigger firstUpgrade), Is.True);
            Assert.That(firstUpgrade.Level, Is.EqualTo(2));
            Assert.That(triggerState.TryUpgrade(TriggerId.Explosion, 3, out InstalledTrigger secondUpgrade), Is.True);
            Assert.That(secondUpgrade.Level, Is.EqualTo(3));
            Assert.That(triggerState.CanUpgrade(TriggerId.Explosion, 3), Is.False);
        }

        [Test]
        public void BehaviorStatsUseRecentLaunchesAndObservedSlotHeat()
        {
            LaunchBehaviorStats behavior = new LaunchBehaviorStats();
            for (int index = 0; index < 20; index++)
            {
                behavior.RecordLaunch(index % 2 == 0 ? MarbleCatalog.Normal : MarbleCatalog.Gravity, .6f);
                if (index < 10) behavior.RecordBumperHit(MarbleCatalog.Normal, "R2C2");
            }

            Assert.That(behavior.CompletedLaunches, Is.EqualTo(20));
            Assert.That(behavior.GetMarbleUsage(MarbleCatalog.Normal), Is.EqualTo(.5f));
            Assert.That(behavior.GetSlotHeat("R2C2", .1f), Is.EqualTo(.5f));
            Assert.That(behavior.GetEquippedSlotHeat("R2C2", new[] { MarbleCatalog.Normal }, .1f), Is.EqualTo(.85f).Within(.0001f));
        }

        [Test]
        public void NewRunActivatesItsOpeningBattle()
        {
            var runState = new RunState();
            runState.StartNewRun();

            var openingNode = runState.ActiveLevel;
            Assert.That(openingNode.Type, Is.EqualTo(BattleLevelType.Normal));
            Assert.That(runState.ActiveLevel, Is.SameAs(openingNode));
        }

        [Test]
        public void RunEffectsApplyOncePerAttackAndResetForNewRun()
        {
            var effects = new RunEffects();
            effects.Apply(RunEffectId.AttackUp);
            effects.Apply(RunEffectId.StarNextAttack);
            Assert.That(effects.ResolvePlayerDamage(100), Is.EqualTo(130));
            Assert.That(effects.ResolvePlayerDamage(100), Is.EqualTo(110));
            effects.Apply(RunEffectId.CurseOverload);
            Assert.That(effects.MaximumHealth, Is.EqualTo(85));
            effects.Reset();
            Assert.That(effects.CurrentHealth, Is.EqualTo(100));
            Assert.That(effects.PermanentDamageMultiplier, Is.EqualTo(1f));
        }

        [Test]
        public void ExistingCombatEffectPoolStillOffersThreeUpgrades()
        {
            Assert.That(RunEffects.ChooseUpgrades(false, 90), Has.Count.EqualTo(3));
        }

        [Test]
        public void CombatBalanceUsesSharedCollisionCapAndLayeredHealth()
        {
            var score = new ScoreManager();
            score.BeginLaunch(CombatBalanceConfig.PlayerBaseAttack, CombatBalanceConfig.BaseCollisionDamage);
            for (var index = 0; index < 10; index++)
            {
                score.RegisterMarble(index);
                score.AddBumperScore(index, 3);
            }
            score.SettleMarble(0, 1.5f);
            Assert.That(score.EffectiveCollisionCount, Is.EqualTo(8));
            Assert.That(score.FinishLaunch(), Is.EqualTo(48));
            Assert.That(CombatBalanceConfig.CreateLevel(BattleLevelType.Normal, 0, 8).TargetScore, Is.EqualTo(100));
            Assert.That(CombatBalanceConfig.CreateLevel(BattleLevelType.Elite, 2, 8).TargetScore, Is.EqualTo(190));
            Assert.That(CombatBalanceConfig.CreateLevel(BattleLevelType.Boss, 7, 8).TargetScore, Is.EqualTo(400));
        }

        [TestCase(750, 1334)]
        [TestCase(780, 1688)]
        [TestCase(1080, 2400)]
        [TestCase(1440, 3200)]
        public void PortraitCameraFitsTheFullBoardAtSupportedResolutions(int width, int height)
        {
            var size = PortraitBoardCameraFitter.CalculateOrthographicSize(width, height);
            var visibleHalfWidth = size * width / height;

            Assert.That(size, Is.GreaterThanOrEqualTo(PortraitBoardCameraFitter.MinimumOrthographicSize));
            Assert.That(visibleHalfWidth, Is.GreaterThanOrEqualTo(PortraitBoardCameraFitter.BoardHalfWidth));
        }

        [Test]
        public void SafeAreaAnchorsKeepNotchAndGestureInsetsInsideTheCanvas()
        {
            SafeAreaFitter.CalculateAnchors(new Rect(0f, 72f, 780f, 1516f), new Vector2(780f, 1688f),
                out var anchorMin, out var anchorMax);

            Assert.That(anchorMin, Is.EqualTo(new Vector2(0f, 72f / 1688f)));
            Assert.That(anchorMax, Is.EqualTo(new Vector2(1f, 1588f / 1688f)));
        }
    }
}
