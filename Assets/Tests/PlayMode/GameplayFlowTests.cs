using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.TestTools;
using Toolkit = UnityEngine.UIElements;

namespace PinballRoguelite.Tests
{
    public sealed class GameplayFlowTests
    {
        [Test]
        public void DefenseVolleyCarriesUnusedProjectilesToTheNextLivingEnemy()
        {
            DefenseVolleyState volley = new DefenseVolleyState();
            volley.Configure(new[] { 2, 3, 5 });

            Assert.That(volley.ApplyProjectile(1, out int firstTarget, out bool firstDefeat), Is.EqualTo(1));
            Assert.That(firstTarget, Is.EqualTo(0));
            Assert.That(firstDefeat, Is.False);
            Assert.That(volley.ApplyProjectile(1, out int secondTarget, out bool secondDefeat), Is.EqualTo(1));
            Assert.That(secondTarget, Is.EqualTo(0));
            Assert.That(secondDefeat, Is.True);
            Assert.That(volley.ApplyProjectile(1, out int thirdTarget, out bool thirdDefeat), Is.EqualTo(1));
            Assert.That(thirdTarget, Is.EqualTo(1));
            Assert.That(thirdDefeat, Is.False);
            Assert.That(volley.TotalCurrentHealth, Is.EqualTo(7));
        }

        [TestCase(10, 3)]
        [TestCase(30, 7)]
        [TestCase(60, 10)]
        [TestCase(100, 10)]
        public void ParallelVolleyTimingKeepsProjectilesVisibleAndCapsConcurrentVisuals(int projectileCount, int expectedMaximumVisible)
        {
            DefenseVolleySettings settings = new DefenseVolleySettings();
            float interval = settings.GetShotInterval(projectileCount);
            float estimatedSeconds = projectileCount * interval + settings.ProjectileFlightSeconds;
            int estimatedConcurrent = Mathf.Min(settings.MaximumSimultaneousProjectiles,
                Mathf.CeilToInt(settings.ProjectileFlightSeconds / interval));

            Assert.That(settings.ProjectileFlightSeconds, Is.InRange(0.4f, 0.6f));
            Assert.That(estimatedConcurrent, Is.LessThanOrEqualTo(settings.MaximumSimultaneousProjectiles));
            Assert.That(estimatedConcurrent, Is.EqualTo(expectedMaximumVisible));
            Assert.That(estimatedSeconds, Is.InRange(2f, 4.1f));
            Assert.That(settings.SettlementQueueTimeoutSeconds, Is.GreaterThanOrEqualTo(1f));
        }

        [TestCase(10)]
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(100)]
        public void SupplementaryVolleyUsesAFasterIntervalWithoutChangingProjectileFlight(int projectileCount)
        {
            DefenseVolleySettings settings = new DefenseVolleySettings();
            float realtimeInterval = settings.GetShotInterval(projectileCount);
            float supplementaryInterval = settings.GetSupplementaryShotInterval(projectileCount);
            int supplementaryConcurrent = Mathf.Min(settings.SupplementaryMaximumSimultaneousProjectiles,
                Mathf.CeilToInt(settings.ProjectileFlightSeconds / supplementaryInterval));

            Assert.That(supplementaryInterval / realtimeInterval, Is.InRange(0.60f, 0.70f));
            Assert.That(settings.ProjectileFlightSeconds, Is.InRange(0.4f, 0.6f));
            Assert.That(settings.SupplementaryMaximumSimultaneousProjectiles,
                Is.GreaterThanOrEqualTo(settings.MaximumSimultaneousProjectiles));
            Assert.That(supplementaryConcurrent, Is.LessThanOrEqualTo(settings.SupplementaryMaximumSimultaneousProjectiles));
            Assert.That(projectileCount * supplementaryInterval + settings.ProjectileFlightSeconds,
                Is.LessThan(projectileCount * realtimeInterval + settings.ProjectileFlightSeconds));
        }

        [Test]
        public void FullEnemyWaveConsumesExactlyOneDamagePerProjectileUntilAllTargetsAreDefeated()
        {
            DefenseVolleyState volley = new DefenseVolleyState();
            volley.Configure(new[] { 20, 30, 50 });
            int appliedDamage = 0;

            for (int index = 0; index < 100; index++)
                appliedDamage += volley.ApplyProjectile(1, out _, out _);

            Assert.That(appliedDamage, Is.EqualTo(100));
            Assert.That(volley.TotalCurrentHealth, Is.Zero);
            Assert.That(volley.AllDefeated, Is.True);
        }

        [Test]
        public void ProjectileCountUsesEffectiveCollisionsTimesExitMultiplier()
        {
            ScoreManager score = new ScoreManager();
            score.BeginLaunch();
            score.RegisterMarble(41);
            score.AddBumperScore(41, 1f);
            score.AddBumperScore(41, 1f);
            score.AddBumperScore(41, 1f);
            score.SettleMarble(41, 3f);

            Assert.That(score.EffectiveCollisionCount, Is.EqualTo(3));
            Assert.That(score.PendingProjectileCount(), Is.EqualTo(9));
        }

        [Test]
        public void RealtimeAndSettlementShellsFollowTheConfiguredSupplementFormula()
        {
            ScoreManager score = new ScoreManager();
            score.BeginLaunch();
            score.RegisterMarble(77);
            for (int index = 0; index < CombatBalanceConfig.MaximumEffectiveCollisions; index++) score.AddBumperScore(77, 1f);
            score.SettleMarble(77, 3f);

            int realtimeShells = score.EffectiveCollisionCount;
            int supplementaryShells = score.PendingProjectileCount();
            Assert.That(realtimeShells, Is.EqualTo(CombatBalanceConfig.MaximumEffectiveCollisions));
            Assert.That(supplementaryShells, Is.EqualTo(CombatBalanceConfig.MaximumEffectiveCollisions * 3));
            Assert.That(realtimeShells + supplementaryShells, Is.EqualTo(CombatBalanceConfig.MaximumEffectiveCollisions * 4));
        }

        [UnityTest]
        public IEnumerator MarbleSelectionScreenRequiresTwoDistinctChoices()
        {
            var canvasObject = new GameObject("MarbleSelectionCanvas", typeof(RectTransform), typeof(Canvas));
            var screenObject = new GameObject("MarbleSelectionScreen", typeof(RectTransform));
            screenObject.transform.SetParent(canvasObject.transform, false);
            var screen = screenObject.AddComponent<MarbleSelectionScreen>();
            IReadOnlyList<string> confirmedSelection = null;
            screen.SelectionConfirmed += selection => confirmedSelection = selection;
            screen.Setup();

            var confirm = screen.transform.Find("ConfirmButton").GetComponent<Button>();
            Assert.That(confirm.interactable, Is.False);
            screen.transform.Find("Marble_gravity").GetComponent<Button>().onClick.Invoke();
            screen.transform.Find("Marble_lucky").GetComponent<Button>().onClick.Invoke();
            Assert.That(confirm.interactable, Is.True);
            confirm.onClick.Invoke();
            Assert.That(confirmedSelection, Is.EqualTo(new[] { MarbleCatalog.Gravity, MarbleCatalog.Lucky }));

            Object.Destroy(canvasObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ChargedImpulseProducesDistinctPhysicalLaunchSpeeds()
        {
            var settings = new LaunchPhysicsSettings();
            var lowImpulse = settings.EvaluateImpulse(0f);
            var mediumImpulse = settings.EvaluateImpulse(50f);
            var highImpulse = settings.EvaluateImpulse(100f);
            Assert.That(mediumImpulse, Is.GreaterThan(lowImpulse * 1.5f));
            Assert.That(highImpulse, Is.GreaterThan(mediumImpulse * 1.5f));

            var lowObject = new GameObject("LowChargeMarble");
            var lowMarble = lowObject.AddComponent<Marble>();
            lowObject.transform.position = Vector2.up * 20f;
            lowMarble.Configure("normal", Vector2.up * lowImpulse, false);
            lowMarble.Body.gravityScale = 0f;

            var mediumObject = new GameObject("MediumChargeMarble");
            var mediumMarble = mediumObject.AddComponent<Marble>();
            mediumObject.transform.position = Vector2.right + Vector2.up * 20f;
            mediumMarble.Configure("normal", Vector2.up * mediumImpulse, false);
            mediumMarble.Body.gravityScale = 0f;

            var highObject = new GameObject("HighChargeMarble");
            var highMarble = highObject.AddComponent<Marble>();
            highObject.transform.position = Vector2.right * 2f + Vector2.up * 20f;
            highMarble.Configure("normal", Vector2.up * highImpulse, false);
            highMarble.Body.gravityScale = 0f;

            yield return new WaitForFixedUpdate();

            Assert.That(highMarble.Body.linearVelocity.y, Is.GreaterThan(lowMarble.Body.linearVelocity.y * 1.5f));
            Assert.That(mediumMarble.Body.linearVelocity.y, Is.GreaterThan(lowMarble.Body.linearVelocity.y * 1.5f));
            Assert.That(highMarble.Body.linearVelocity.y, Is.GreaterThan(mediumMarble.Body.linearVelocity.y * 1.5f));
            Object.Destroy(lowObject);
            Object.Destroy(mediumObject);
            Object.Destroy(highObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MarbleStallRecoveryAttemptsEscapeThenSettles()
        {
            GameObject marbleObject = new GameObject("StallRecoveryMarble");
            marbleObject.transform.position = Vector2.up * 20f;
            Marble marble = marbleObject.AddComponent<Marble>();
            marble.Configure("normal", Vector2.zero, false);
            marble.Body.gravityScale = 0f;
            marble.ConfigureRecovery(new MarbleRecoverySettings(0.1f, 0.001f, 0.08f, 0.08f, 1f));
            bool settled = false;
            marble.Settled += (_, _) => settled = true;

            for (int step = 0; step < 6; step++) yield return new WaitForFixedUpdate();
            Assert.That(marble.Body.linearVelocity.magnitude, Is.GreaterThan(0.1f),
                "A stalled playfield marble should receive one recovery impulse before settlement.");

            marble.Body.linearVelocity = Vector2.zero;
            for (int step = 0; step < 8 && !settled; step++) yield return new WaitForFixedUpdate();
            Assert.That(settled, Is.True, "A marble that remains stalled after its one recovery attempt must settle safely.");
            Object.Destroy(marbleObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllMarbleTypesUseContinuousBoundedPhysics()
        {
            foreach (var definition in MarbleCatalog.All)
            {
                var marbleObject = new GameObject("PhysicsProbe_" + definition.Id);
                marbleObject.transform.position = Vector2.up * 20f;
                var marble = marbleObject.AddComponent<Marble>();
                marble.Configure(definition.Id, Vector2.up * 100f, false);
                yield return new WaitForFixedUpdate();

                Assert.That(marble.Body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode2D.Continuous));
                Assert.That(marble.Body.linearVelocity.magnitude, Is.LessThanOrEqualTo(26f));
                Assert.That(marble.GetComponent<CircleCollider2D>().sharedMaterial.bounciness, Is.LessThanOrEqualTo(0.82f));
                Object.Destroy(marbleObject);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator TriggerInstallationsRestoreBySlotAndResolveAllFiveEffects()
        {
            PinballBoard board = new PinballBoard();
            board.Build(LevelConfig.For(BattleLevelType.Normal), 3901);
            RunTriggerState state = new RunTriggerState();
            TriggerTuning tuning = TriggerCatalog.Tuning;
            TriggerId[] triggerIds = { TriggerId.Explosion, TriggerId.Lightning, TriggerId.Burn, TriggerId.Lifesteal, TriggerId.Chain };
            for (int index = 0; index < triggerIds.Length; index++)
                Assert.That(state.TryInstall(board.Bumpers[index].SlotId, triggerIds[index], tuning.MaximumInstalledTriggers), Is.True);

            TriggerManager manager = new TriggerManager(board, state, 81);
            manager.RestoreInstalledTriggers();
            manager.BeginPlayerLaunch();

            TriggerResolution explosion = manager.Execute(board.Bumpers[0]);
            CollectionAssert.AreEqual(new[] { 5 }, explosion.DamageEvents.Select(eventData => eventData.Amount).ToArray());
            TriggerResolution lightning = manager.Execute(board.Bumpers[1]);
            CollectionAssert.AreEqual(new[] { 2, 2, 2 }, lightning.DamageEvents.Select(eventData => eventData.Amount).ToArray());
            TriggerResolution burn = manager.Execute(board.Bumpers[2]);
            Assert.That(burn.AddedBurnStacks, Is.EqualTo(1));
            Assert.That(manager.ConsumeBurnAfterPlayerLaunch(out Color burnColor), Is.EqualTo(1));
            Assert.That(burnColor, Is.Not.EqualTo(Color.clear));
            TriggerResolution lifesteal = manager.Execute(board.Bumpers[3]);
            Assert.That(lifesteal.DamageEvents.Single().Amount, Is.EqualTo(2));
            Assert.That(lifesteal.Healing, Is.EqualTo(2));
            TriggerResolution chain = manager.Execute(board.Bumpers[4]);
            Assert.That(chain.ChainTarget, Is.Not.Null);
            Assert.That(chain.ChainTarget.Trigger.Id, Is.Not.EqualTo(TriggerId.Chain));

            PinballBoard nextBoard = new PinballBoard();
            nextBoard.Build(LevelConfig.For(BattleLevelType.Normal), 3902);
            TriggerManager nextManager = new TriggerManager(nextBoard, state, 82);
            nextManager.RestoreInstalledTriggers();
            Assert.That(nextBoard.Bumpers.Count(bumper => bumper.Trigger != null), Is.EqualTo(triggerIds.Length));
            Assert.That(nextBoard.Bumpers.Select(bumper => bumper.SlotId).Distinct().Count(), Is.EqualTo(nextBoard.Bumpers.Count));

            RunState run = new RunState();
            Assert.That(run.Triggers.TryInstall("R0C0", TriggerId.Explosion, tuning.MaximumInstalledTriggers), Is.True);
            run.StartNewRun();
            Assert.That(run.Triggers.Installed, Is.Empty);

            board.Dispose();
            nextBoard.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator SplitMarbleOnlyRequestsItsSingleExitSplit()
        {
            var marbleObject = new GameObject("SplitExitProbe");
            marbleObject.transform.position = Vector2.up * 20f;
            var marble = marbleObject.AddComponent<Marble>();
            marble.Configure(MarbleCatalog.Split, Vector2.zero, true);
            var splitRequests = 0;
            marble.SplitRequested += _ => splitRequests++;

            Assert.That(marble.RequestSplit(), Is.True);
            Assert.That(marble.RequestSplit(), Is.False);
            Assert.That(splitRequests, Is.EqualTo(1));

            Object.Destroy(marbleObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LauncherGateAdmitsLauncherTravelAndBlocksBoardReturn()
        {
            PinballBoard board = new PinballBoard();
            board.Build(LevelConfig.For(BattleLevelType.Normal), 9017);
            var bounds = board.PlayfieldBounds;
            var gateY = Mathf.Lerp(bounds.min.y, bounds.max.y, 0.94f);
            var inbound = board.SpawnMarble(MarbleCatalog.Normal, new Vector2(bounds.max.x + 0.45f, gateY), Vector2.left * 12f, false);
            inbound.Body.gravityScale = 0f;
            for (var step = 0; step < 16; step++) yield return new WaitForFixedUpdate();
            Assert.That(inbound.transform.position.x, Is.LessThan(bounds.max.x - 0.10f), "The launcher must be able to enter the playfield.");

            var outbound = board.SpawnMarble(MarbleCatalog.Normal, new Vector2(bounds.max.x - 0.65f, gateY), Vector2.right * 12f, false);
            outbound.Body.gravityScale = 0f;
            for (var step = 0; step < 16; step++) yield return new WaitForFixedUpdate();
            Assert.That(outbound.transform.position.x, Is.LessThanOrEqualTo(bounds.max.x + 0.20f), "A playfield marble must not return into the launcher lane.");

            board.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator GuidedLauncherEjectsFourConsecutiveMarblesIntoThePlayfield()
        {
            PinballBoard board = new PinballBoard();
            board.Build(LevelConfig.For(BattleLevelType.Normal), 9020);

            for (var shot = 0; shot < 4; shot++)
            {
                Marble marble = board.SpawnMarble(MarbleCatalog.Normal, PinballBoard.LaunchOrigin,
                    Vector2.up * 22f, false, 1f, true);
                var enteredPlayfield = false;
                var timeout = 5f;
                while (marble != null && marble.IsActive && timeout > 0f)
                {
                    Vector2 position = marble.transform.position;
                    if (position.x < PinballBoard.LaunchExitX && position.y > PinballBoard.LaunchExitY)
                    {
                        enteredPlayfield = true;
                        break;
                    }

                    timeout -= Time.fixedDeltaTime;
                    yield return new WaitForFixedUpdate();
                }

                Assert.That(enteredPlayfield, Is.True, $"Launch {shot + 1} stalled in the launcher channel.");
                marble.Settle(1f);
                board.Forget(marble);
                yield return new WaitForFixedUpdate();
            }

            board.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator BounceMarbleStaysInsideClosedPlayfieldAtMaximumLaunchImpulse()
        {
            var board = new PinballBoard();
            board.Build(LevelConfig.For(BattleLevelType.Normal), 9018);
            var settings = new LaunchPhysicsSettings();
            var marble = board.SpawnMarble(MarbleCatalog.Bounce, new Vector2(0f, 2.2f),
                new Vector2(16f, settings.EvaluateImpulse(100f)), false);
            var bounds = board.PlayfieldBounds;
            var escaped = false;
            var settled = false;
            marble.Settled += (_, _) => settled = true;
            var timeout = 16f;
            while (marble != null && marble.IsActive && timeout > 0f)
            {
                var position = marble.transform.position;
                escaped |= position.x < bounds.min.x - 0.22f || position.x > bounds.max.x + 0.22f || position.y > bounds.max.y + 0.22f;
                timeout -= Time.deltaTime;
                yield return null;
            }

            Assert.That(escaped, Is.False, "The high-bounce marble escaped through a top or side boundary.");
            Assert.That(settled, Is.True, "The high-bounce marble did not reach a settlement path before its safety timeout.");
            board.Dispose();
        }

        [UnityTest]
        public IEnumerator LeftExitChannelSettlesThroughTheLeftMultiplierSlot()
        {
            BattleArtCatalog artCatalog = Resources.Load<BattleArtCatalog>("UI/Battle/BattleArtCatalog");
            Assert.That(artCatalog, Is.Not.Null, "The runtime board must use the same authored art mapping as battle.");

            PinballBoard board = new PinballBoard(null, artCatalog);
            board.Build(LevelConfig.For(BattleLevelType.Normal), 9021);
            ScoringZone leftZone = board.Root.GetComponentsInChildren<ScoringZone>()
                .OrderBy(zone => zone.transform.position.x)
                .First();
            BoxCollider2D leftZoneCollider = leftZone.GetComponent<BoxCollider2D>();
            BoxCollider2D leftWallCollider = board.Root.Find("LeftWall").GetComponent<BoxCollider2D>();
            Assert.That(leftWallCollider.bounds.min.y, Is.LessThanOrEqualTo(leftZoneCollider.bounds.min.y + .001f),
                "The left rim must cover the entire left multiplier slot so its end cannot form a corner trap with BinDivider.");
            Vector2 launchPosition = new Vector2(leftZoneCollider.bounds.min.x + .38f,
                leftZoneCollider.bounds.max.y + .48f);
            Marble marble = board.SpawnMarble(MarbleCatalog.Normal, launchPosition,
                new Vector2(-2f, -1.5f), false);
            float resolvedMultiplier = -1f;
            marble.Settled += (_, multiplier) => resolvedMultiplier = multiplier;

            float timeout = 4f;
            while (marble != null && marble.IsActive && timeout > 0f)
            {
                timeout -= Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }

            Assert.That(timeout, Is.GreaterThan(0f), "The left exit route must not leave a live marble trapped beside the rim.");
            Assert.That(resolvedMultiplier, Is.EqualTo(leftZone.Multiplier).Within(.001f),
                "A marble entering the left channel must settle in the visible left multiplier slot, not by the stuck fallback.");
            board.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator UniformRoundBumperLayoutIsSeededAndSafe()
        {
            var config = LevelConfig.For(BattleLevelType.Normal);
            var first = new PinballBoard();
            first.Build(config, 1104);
            var firstPositions = new List<Vector2>(first.BumperPositions);

            Assert.That(first.LayoutSeed, Is.EqualTo(1104));
            Assert.That(firstPositions.Count, Is.EqualTo(BumperLayoutSettings.DefaultNormalBumperCount + BumperLayoutSettings.DefaultSpecialBumperCount));
            Assert.That(first.Root.GetComponentsInChildren<Bumper2D>().Length, Is.EqualTo(BoardLayout.PegLayout.DefaultRoundPegCount));
            Assert.That(first.Root.GetComponentsInChildren<Bumper2D>().Count(bumper => bumper.SplitTrigger), Is.Zero);
            Assert.That(first.SlopeBafflePositions, Is.Empty);
            Assert.That(first.LayoutTemplateIndex, Is.Zero);
            Assert.That(first.LayoutTemplateName, Is.EqualTo("UniformStaggered"));
            Assert.That(first.LayoutRowCount, Is.EqualTo(4));
            Assert.That(first.LayoutColumnCount, Is.EqualTo(5));
            var scoringZones = first.Root.GetComponentsInChildren<ScoringZone>();
            Assert.That(scoringZones.Length, Is.EqualTo(8));
            Assert.That(scoringZones.Count(zone => zone.IsStarExit), Is.EqualTo(1));
            float[] multipliers = scoringZones.Select(zone => zone.Multiplier).ToArray();
            Assert.That(multipliers[0], Is.EqualTo(3f));
            CollectionAssert.Contains(new[] { 1f, 2f, 3f }, multipliers[1]);
            CollectionAssert.AreEqual(new[] { 1f, 2f, 0f, 2f, 1f, 3f }, multipliers.Skip(2).ToArray());
            Assert.That(scoringZones[4].IsStarExit, Is.True);
            Assert.That(scoringZones.Where((zone, index) => index != 4).All(zone => !zone.IsStarExit), Is.True);
            Assert.That(first.Root.Cast<Transform>().Count(child => child.name == "BinDivider"), Is.EqualTo(7));
            for (var left = 0; left < firstPositions.Count; left++)
            for (var right = left + 1; right < firstPositions.Count; right++)
                Assert.That(Vector2.Distance(firstPositions[left], firstPositions[right]), Is.GreaterThanOrEqualTo(first.LayoutSettings.MinimumSpacing));
            var rows = firstPositions.GroupBy(position => position.y).OrderByDescending(group => group.Key)
                .Select(group => group.OrderBy(position => position.x).ToList()).ToList();
            Assert.That(rows.Count, Is.EqualTo(4));
            CollectionAssert.AreEqual(new[] { 4, 5, 4, 5 }, rows.Select(row => row.Count).ToArray());
            var verticalSpacing = rows[0][0].y - rows[1][0].y;
            Assert.That(verticalSpacing, Is.GreaterThanOrEqualTo(first.LayoutSettings.MinimumSpacing));
            var baseHorizontalSpacing = rows[0][1].x - rows[0][0].x;
            for (var row = 0; row < rows.Count; row++)
            {
                var horizontalSpacing = rows[row][1].x - rows[row][0].x;
                Assert.That(horizontalSpacing, Is.GreaterThanOrEqualTo(first.LayoutSettings.MinimumSpacing));
                Assert.That(horizontalSpacing, Is.EqualTo(baseHorizontalSpacing).Within(0.001f));
                for (var column = 1; column < rows[row].Count - 1; column++)
                    Assert.That(rows[row][column + 1].x - rows[row][column].x, Is.EqualTo(horizontalSpacing).Within(0.001f));
                if (row == 0) continue;
                float rowStartOffset = Mathf.Abs(rows[row][0].x - rows[row - 1][0].x);
                Assert.That(rowStartOffset, Is.GreaterThan(baseHorizontalSpacing * 0.10f),
                    "Adjacent rows must be visibly staggered instead of reopening a vertical drop lane.");
                Assert.That(rowStartOffset, Is.LessThan(baseHorizontalSpacing),
                    "Adjacent rows must remain part of one even staggered grid.");
                Assert.That(rows[row].Any(position => rows[row - 1]
                        .Any(previous => Mathf.Abs(position.x - previous.x) <= 0.001f)),
                    Is.False, "Adjacent rows must not reopen a vertical straight-drop column.");
            }
            foreach (var position in firstPositions) Assert.That(PinballBoard.IsBumperLayoutPositionAllowed(position), Is.True);
            Assert.That(first.Bumpers.All(bumper => !bumper.SlotId.StartsWith("R0")), Is.True,
                "The removed top row must not create visual or physical bumpers.");
            foreach (Bumper2D bumper in first.Bumpers)
            {
                CircleCollider2D collider = bumper.GetComponent<CircleCollider2D>();
                SpriteRenderer visual = bumper.GetComponentInChildren<SpriteRenderer>();
                Assert.That(collider.radius, Is.EqualTo(Bumper2D.Radius).Within(0.001f));
                Assert.That(visual.bounds.size.x, Is.EqualTo(Bumper2D.Radius * 2f).Within(0.001f),
                    "The normal-peg art width and CircleCollider2D diameter must stay aligned.");
            }
            Assert.That(firstPositions.Min(position => position.x), Is.LessThanOrEqualTo(PinballBoard.BumperLayoutLeft + 0.50f));
            Assert.That(firstPositions.Max(position => position.x), Is.GreaterThanOrEqualTo(PinballBoard.BumperLayoutRight - 0.50f));

            Assert.That(firstPositions.Min(position => position.y), Is.LessThanOrEqualTo(PinballBoard.BumperLayoutBottom + Bumper2D.Radius * .8f));
            Assert.That(firstPositions.Max(position => position.y), Is.GreaterThanOrEqualTo(PinballBoard.BumperLayoutTop - Bumper2D.Radius * .8f));

            first.Dispose();
            yield return null;

            var second = new PinballBoard();
            second.Build(config, 2208);
            CollectionAssert.AreEqual(firstPositions, second.BumperPositions,
                "The authored all-round layout must not vary into a baffle template at runtime.");
            Assert.That(second.SlopeBafflePositions, Is.Empty);

            foreach (var totalCount in new[] { 14, 16, 18, 20 })
            {
                BumperLayoutSettings settings = new BumperLayoutSettings { NormalBumperCount = totalCount, SpecialBumperCount = 0 };
                var board = new PinballBoard(settings);
                board.Build(config, 8000 + totalCount);
                Assert.That(board.BumperPositions.Count, Is.EqualTo(totalCount));
                Assert.That(board.Root.GetComponentsInChildren<Bumper2D>().Count(bumper => bumper.SplitTrigger), Is.Zero);
                Assert.That(board.SlopeBafflePositions, Is.Empty);
                Assert.That(board.BumperPositions.Min(position => position.x), Is.LessThanOrEqualTo(PinballBoard.BumperLayoutLeft + 0.50f));
                Assert.That(board.BumperPositions.Max(position => position.x), Is.GreaterThanOrEqualTo(PinballBoard.BumperLayoutRight - 0.50f));
                board.Dispose();
            }

            BumperLayoutSettings customSettings = new BumperLayoutSettings { NormalBumperCount = 10, SpecialBumperCount = 0 };
            PinballBoard customBoard = new PinballBoard(customSettings);
            customBoard.Build(config, 7719);
            Assert.That(customBoard.Root.GetComponentsInChildren<Bumper2D>().Length, Is.EqualTo(10));
            Assert.That(customBoard.Root.GetComponentsInChildren<Bumper2D>().Count(bumper => bumper.SplitTrigger), Is.Zero);
            Assert.That(customBoard.SlopeBafflePositions, Is.Empty);
            customBoard.Dispose();

            second.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator MarbleRaisesOneDamageEventPerBumper()
        {
            var firstBumperPosition = new Vector2(0f, 20f);
            var secondBumperPosition = firstBumperPosition + Vector2.up;
            var bumperObject = new GameObject("DamageGateBumper");
            bumperObject.transform.position = firstBumperPosition;
            var bumper = bumperObject.AddComponent<Bumper2D>();
            bumper.Configure(10, false);
            var secondBumperObject = new GameObject("SecondDamageGateBumper");
            secondBumperObject.transform.position = secondBumperPosition;
            var secondBumper = secondBumperObject.AddComponent<Bumper2D>();
            secondBumper.Configure(10, false);

            var marbleObject = new GameObject("DamageGateMarble");
            marbleObject.transform.position = firstBumperPosition + Vector2.left * 2f;
            var marble = marbleObject.AddComponent<Marble>();
            marble.Configure("normal", Vector2.right * 12f, false);
            marble.Body.gravityScale = 0f;
            var damageEvents = 0;
            marble.BumperHit += (hitMarble, points) => damageEvents++;

            for (var step = 0; step < 25; step++) yield return new WaitForFixedUpdate();
            Assert.That(damageEvents, Is.EqualTo(1));

            marble.Body.position = firstBumperPosition + Vector2.left * 2f;
            marble.Body.linearVelocity = Vector2.right * 12f;
            for (var step = 0; step < 25; step++) yield return new WaitForFixedUpdate();
            Assert.That(damageEvents, Is.EqualTo(1));

            marble.Body.position = secondBumperPosition + Vector2.left * 2f;
            marble.Body.linearVelocity = Vector2.right * 12f;
            for (var step = 0; step < 25; step++) yield return new WaitForFixedUpdate();
            Assert.That(damageEvents, Is.EqualTo(2));

            Object.Destroy(marbleObject);
            Object.Destroy(bumperObject);
            Object.Destroy(secondBumperObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CardShopPurchasePersistsAndAddsSplitCoreToTheBattleDraw()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "v4-card-test-" + System.Guid.NewGuid());
            string file = System.IO.Path.Combine(folder, "collection.json");
            float timeScale = Time.timeScale;
            AsyncOperation unload = null;
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                var catalog = V4CardCatalog.Load();
                var collection = new V4CardCollection(catalog, file);
                Assert.That(catalog.cards.Count(card => collection.IsUnlocked(card)), Is.EqualTo(8));
                Assert.That(catalog.cards.Count(card => card.implemented), Is.EqualTo(32));
                V4ShopCard splitCore = catalog.cards.First(card => card.id == "CARD_01");
                Assert.That(collection.TryPurchase(splitCore, out _), Is.False);
                Assert.That(collection.Gold, Is.Zero);
                Assert.That(collection.Credit(500), Is.True);

                yield return SceneManager.LoadSceneAsync("Main");
                GameRoot root = Object.FindFirstObjectByType<GameRoot>();
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, collection);
                Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                Assert.That(Object.FindFirstObjectByType<GameplayScreen>(), Is.Null);
                root.ShowHome();
                yield return null;
                Assert.That(FindScreenLabel(root, "HomeGold").text, Is.EqualTo("金币  500"));
                SubmitScreenButton(root, "Home_Button_CardShop");
                yield return null;
                var shop = (V4CardShopScreen)root.CurrentScreen;
                var doc = shop.GetComponent<UnityEngine.UIElements.UIDocument>();
                foreach (V4ShopCard card in catalog.cards)
                    Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(doc.rootVisualElement, card.id), Is.Not.Null);
                typeof(V4CardShopScreen).GetMethod("Open", priv).Invoke(shop, new object[] { splitCore });
                yield return null;
                SubmitScreenButton(root, "ShopBuy");
                Assert.That(collection.Gold, Is.EqualTo(280));
                Assert.That(collection.TryPurchase(splitCore, out _), Is.False);
                Assert.That(collection.TryPurchase(catalog.cards.First(card => card.id == "CARD_02"), out string failure), Is.False);
                Assert.That(failure, Is.EqualTo("金币不足"));

                var reloaded = new V4CardCollection(catalog, file);
                Assert.That(reloaded.IsUnlocked(splitCore), Is.True);
                Assert.That(reloaded.Gold, Is.EqualTo(280));
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, reloaded);
                SubmitScreenButton(root, "ShopCloseDetails");
                yield return null;
                SubmitScreenButton(root, "Shop_BackButton");
                yield return null;
                Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                Assert.That(FindScreenLabel(root, "HomeGold").text, Is.EqualTo("金币  280"));
                var homeTree = root.CurrentScreen.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
                var start = UnityEngine.UIElements.UQueryExtensions.Q(homeTree, "Home_Button_Start");
                foreach (string layer in new[] { "Home_Button_Start_Base", "Home_Button_Start_Icon" })
                {
                    var art = UnityEngine.UIElements.UQueryExtensions.Q(homeTree, layer);
                    Assert.That(art.resolvedStyle.backgroundImage.texture, Is.Not.Null);
                    Assert.That(homeTree.panel.Pick(art.worldBound.center), Is.SameAs(start), layer);
                }
                SubmitScreenButton(root, "Home_Button_Start");
                yield return null;
                var screen = (GameplayScreen)root.CurrentScreen;
                Assert.That(Object.FindObjectsByType<GameplayScreen>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
                Assert.That(Time.timeScale, Is.EqualTo(timeScale));
                var board = (V4PinballBoard)typeof(GameplayScreen).GetField("v4Board", priv).GetValue(screen);
                var runCards = root.RunState.V4Cards;
                foreach (V4ShopCard card in catalog.cards)
                    if (card.defaultUnlocked) Assert.That(runCards.Choose(card), Is.True);

                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var marble), Is.True);
                var coin = board.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>();
                board.HandlePegHit(marble, coin);
                Assert.That(board.Gold, Is.GreaterThan(0));
                Assert.That(new V4CardCollection(catalog, file).Gold, Is.EqualTo(280 + board.Gold));
                var green = board.Root.Find("SpecialPeg_CardCharge").GetComponent<V4BoardPeg>();
                for (int i = 0; i < board.CardChargeRequired && !board.HasPendingCardReward; i++)
                    board.HandlePegHit(marble, green);
                typeof(GameplayScreen).GetMethod("RequestV4CardReward", priv).Invoke(screen, null);
                Assert.That(Time.timeScale, Is.EqualTo(timeScale));
                Assert.That(board.HasPendingCardReward, Is.True);
                board.RecycleMarble(marble);
                yield return null;
                yield return null;
                Assert.That(Time.timeScale, Is.Zero);
                var offers = (V4ShopCard[])typeof(GameplayScreen).GetField("v4CardOffers", priv).GetValue(screen);
                Assert.That(offers, Has.Length.EqualTo(1));
                Assert.That(offers[0].id, Is.EqualTo(splitCore.id));
                typeof(GameplayScreen).GetMethod("ChooseV4Card", priv).Invoke(screen, new object[] { offers[0] });
                Assert.That(Time.timeScale, Is.EqualTo(timeScale));
                Assert.That(board.CardCharge, Is.Zero);
                Assert.That(runCards.Rank(splitCore.id), Is.EqualTo(1));
                board.SetReloadProgress(1f);
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out marble), Is.True);
                var split = board.Root.Find("SplitRound_01").GetComponent<V4BoardPeg>();
                board.HandlePegHit(marble, split);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(1 + split.SplitMultiplier));
                Assert.That(runCards.Draw(reloaded, new System.Random(9)), Is.Empty);
                for (int i = 0; i < board.CardChargeRequired && !board.HasPendingCardReward; i++)
                    board.HandlePegHit(marble, green);
                foreach (var active in board.ActiveMarbles.ToArray()) board.RecycleMarble(active);
                yield return null;
                yield return null;
                Assert.That(board.HasPendingCardReward, Is.True, "An exhausted pool must not consume an earned choice.");
                Assert.That(Time.timeScale, Is.EqualTo(timeScale));
                root.RunState.StartNewRun();
                Assert.That(runCards.Rank(splitCore.id), Is.Zero);
                Assert.That(reloaded.IsUnlocked(splitCore), Is.True);
                root.ShowHome();
                yield return null;
                Assert.That(screen == null, Is.True);
                Assert.That(board.Root == null, Is.True);
                Assert.That(FindScreenLabel(root, "HomeGold").text, Is.EqualTo($"金币  {reloaded.Gold}"));
            }
            finally
            {
                Time.timeScale = timeScale;
                Scene main = SceneManager.GetSceneByName("Main");
                if (main.IsValid() && main.isLoaded)
                {
                    SceneManager.SetActiveScene(SceneManager.CreateScene("V4CardTestCleanup"));
                    unload = SceneManager.UnloadSceneAsync(main);
                }
                if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder);
            }
            if (unload != null) yield return unload;
        }

        [UnityTest]
        public IEnumerator GrowthSkillTreeSpendsPointsAndDirectDamageAndBattleXpApply()
        {
            string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "growth-play-" + System.Guid.NewGuid() + ".json");
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            int originalChance = AccountGrowth.Config.criticalChance;
            try
            {
                var wallet = new V4CardCollection(V4CardCatalog.Load(), file);
                Assert.That(wallet.DebugAwardGrowthXp(127), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("SKILL_05"), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("TALENT_01"), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("TALENT_02"), Is.True);
                AccountGrowth.Config.criticalChance = 100;
                yield return SceneManager.LoadSceneAsync("Main");
                var root = Object.FindFirstObjectByType<GameRoot>();
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, wallet);
                root.ShowHome();
                yield return null;
                SubmitScreenButton(root, "Home_Button_SkillUpgrade");
                yield return null;
                SubmitScreenButton(root, "SKILL_01");
                yield return null;
                SubmitScreenButton(root, "TalentBuy");
                Assert.That(wallet.GrowthRank("SKILL_01"), Is.EqualTo(1));
                Assert.That(wallet.AvailableSkillPoints, Is.Zero);
                SubmitScreenButton(root, "TalentBack");
                yield return null;
                SubmitScreenButton(root, "Home_Button_Start");
                yield return null;
                var game = (GameplayScreen)root.CurrentScreen;
                var board = (V4PinballBoard)typeof(GameplayScreen).GetField("v4Board", priv).GetValue(game);
                Assert.That(board.Ammo, Is.EqualTo(6));
                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, 1f, out var marble), Is.True);
                var target = board.Monsters[0];
                float health = target.CurrentHealth;
                board.HandleMonsterHit(marble, target);
                Assert.That(health - target.CurrentHealth, Is.EqualTo(1.03f * 1.5f).Within(.001f));
                var split = board.Root.Find("SplitFixed_Left").GetComponent<V4BoardPeg>();
                board.HandlePegHit(marble, split);
                var child = board.ActiveMarbles.First(item => item.SplitGeneration > 0);
                health = target.CurrentHealth;
                board.HandleMonsterHit(child, target);
                Assert.That(health - target.CurrentHealth, Is.EqualTo(1.03f * 1.5f).Within(.001f));

                target = board.Monsters[1];
                health = target.CurrentHealth;
                var explosion = board.Root.GetComponentsInChildren<V4BoardPeg>()
                    .First(peg => peg.Kind == V4PegKind.Explosion);
                board.HandlePegHit(marble, explosion);
                Assert.That(health - target.CurrentHealth, Is.EqualTo(8f).Within(.001f));
                if (!board.Monsters[0].IsDefeated) board.Monsters[0].ApplyDamage(1000f);
                health = target.CurrentHealth;
                board.HandleMonsterHit(marble, target);
                Assert.That(health - target.CurrentHealth, Is.EqualTo(1.15f * 1.5f).Within(.001f));
                Assert.That(wallet.AccountTotalXP, Is.EqualTo(127));
                foreach (var enemy in board.Monsters) enemy.ApplyDamage(10000f);
                foreach (var active in board.ActiveMarbles.ToArray()) active.Marble.Settle(1f);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(wallet.AccountTotalXP, Is.EqualTo(127));
                int expectedXp = 127 + Mathf.RoundToInt(1.05f * (15 + board.Monsters.Count * 3));
                game.transform.Find("BattleUI/SafeArea/ResultOverlay/VictoryPanel").GetComponentInChildren<Button>().onClick.Invoke();
                Assert.That(wallet.AccountTotalXP, Is.EqualTo(expectedXp));
                var reloaded = new V4CardCollection(wallet.Catalog, file);
                Assert.That(reloaded.AccountTotalXP, Is.EqualTo(expectedXp));
                Assert.That(reloaded.GrowthRank("SKILL_01"), Is.EqualTo(1));
            }
            finally
            {
                AccountGrowth.Config.criticalChance = originalChance;
                Time.timeScale = 1f;
                System.IO.File.Delete(file);
            }
        }

        [UnityTest]
        public IEnumerator GrowthPrecisionShieldAndAmmoUseExistingBoard()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            try
            {
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                Assert.That(wallet.DebugAwardGrowthXp(917), Is.True);
                foreach (var id in new[] { "SKILL_02", "SKILL_03", "SKILL_04" })
                    Assert.That(wallet.TrySpendSkillPoint(id), Is.True);
                using var board = new V4PinballBoard(new V4PinballSettings(), null, 205);
                board.ApplyPermanentTalents(wallet);
                board.Build(null, false, 1);
                var target = board.Monsters[0];
                typeof(V4Monster).GetMethod("ConfigureChapterMonster", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(target, new object[] { new ChapterMonster { kind = BattleLevelType.Elite, shield = 3 } });
                board.SetInventory(12, 0);
                Assert.That(board.Ammo, Is.EqualTo(9));
                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, 0f, out var ball), Is.True);
                float health = target.CurrentHealth;
                board.HandleMonsterHit(ball, target);
                Assert.That(target.CurrentHealth, Is.EqualTo(health));
                Assert.That(target.CurrentShield, Is.EqualTo(3f - 1.04f * 1.05f).Within(.001f));
                float shield = target.CurrentShield;
                target.ApplyDamage(3f, default, 1.05f);
                Assert.That(target.CurrentHealth, Is.EqualTo(health - (3f - shield / 1.05f)).Within(.001f));
                Assert.That(target.CurrentShield, Is.Zero);
                yield return null;
            }
            finally { System.IO.File.Delete(path); }
        }

        [UnityTest]
        public IEnumerator GrowthTreeFitsBothPortraitViewports()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            var root = Object.FindFirstObjectByType<GameRoot>();
            var panel = root.CurrentScreen.GetComponent<UnityEngine.UIElements.UIDocument>().panelSettings;
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
            foreach (var size in new[] { new Vector2Int(750, 1334), new Vector2Int(780, 1688) })
            {
                var host = new GameObject("GrowthPortrait");
                var target = new RenderTexture(size.x, size.y, 24);
                var clone = Object.Instantiate(panel);
                Assert.That(target.Create(), Is.True);
                clone.targetTexture = target;
                try
                {
                    host.AddComponent<V4SkillUpgradeScreen>().Setup(clone, wallet, () => { });
                    var tree = host.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
                    var frame = UnityEngine.UIElements.UQueryExtensions.Q(tree, "TalentArtboard");
                    var viewport = UnityEngine.UIElements.UQueryExtensions.Q(tree, "TalentViewport");
                    var scroll = UnityEngine.UIElements.UQueryExtensions.Q(tree, "TalentScroll");
                    for (int i = 0; i < 15 && viewport.worldBound.height <= 0; i++) yield return null;
                    yield return null;
                    Assert.That(frame.worldBound.width / frame.worldBound.height, Is.EqualTo(750f / 1334f).Within(.002f));
                    Assert.That(frame.worldBound.width, Is.LessThanOrEqualTo(viewport.worldBound.width + 1));
                    Assert.That(frame.worldBound.height, Is.LessThanOrEqualTo(viewport.worldBound.height + 1));
                    Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(scroll, "TALENT_05"), Is.Not.Null);
                    var skill = UnityEngine.UIElements.UQueryExtensions.Q(scroll, "SKILL_01");
                    Assert.That(skill.worldBound.width, Is.Positive);
                    Assert.That(tree.panel.Pick(skill.worldBound.center), Is.SameAs(skill));
                }
                finally
                {
                    Object.Destroy(host);
                    Object.Destroy(clone);
                    Object.Destroy(target);
                }
                yield return null;
            }
        }

        private static UnityEngine.UIElements.Label FindScreenLabel(GameRoot root, string name) =>
            UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(
                root.CurrentScreen.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement, name);

        private static void SubmitScreenButton(GameRoot root, string name)
        {
            var tree = root.CurrentScreen.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            var button = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(tree, name);
            Assert.That(button, Is.Not.Null, name);
            Assert.That(tree.panel.Pick(button.worldBound.center), Is.SameAs(button), name);
            using var submit = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [Test]
        public void CorePegInstallationRejectsOccupiedAndOutOfBoundsSlots()
        {
            var settings = new V4PinballSettings
            {
                corePegSlots = new[] { new Vector2(347.04f, 601f), new Vector2(705f, 157f), new Vector2(300f, 148f) }
            };
            var board = new V4PinballBoard(settings, null, 174);
            board.Build(null, false);
            try
            {
                Assert.That(board.TryInstallOpeningCore(V4PegKind.Lightning), Is.False);
                Assert.That(board.InstalledCoreCount, Is.Zero);
                Assert.That(board.Root.Find("RotatingSlashPeg"), Is.Not.Null);
            }
            finally { board.Dispose(); }
        }

        [TestCase(0, 145, 608, 600)]
        [TestCase(1, 485, 610, 250)]
        public void LegacyUpperCoreSlotMovesWithoutLosingTheInstalledPeg(int slot, int oldX, int newX, int newY)
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            var run = new RunState();
            run.StartNewRun();
            string json = "{\"territory\":\"" + run.Progression.territoryId +
                "\",\"level\":1,\"cores\":[{\"slot\":" + slot + ",\"kind\":" + (int)V4PegKind.CardCharge +
                ",\"designPosition\":{\"x\":" + oldX + ",\"y\":148}}]}";
            var restore = typeof(RunState).GetMethod("TryRestoreV4Checkpoint", priv);
            var checkpoint = JsonUtility.FromJson(json, restore.GetParameters()[0].ParameterType);
            Assert.That(restore.Invoke(run, new[] { checkpoint, V4CardCatalog.Load() }), Is.EqualTo(true));
            var cores = (IEnumerable)typeof(RunState).GetProperty("V4CoreInstallations", priv).GetValue(run);
            object migrated = cores.Cast<object>().Single();
            Assert.That(migrated.GetType().GetField("slot").GetValue(migrated), Is.EqualTo(slot));
            Assert.That(migrated.GetType().GetField("kind").GetValue(migrated), Is.EqualTo(V4PegKind.CardCharge));
            Assert.That(migrated.GetType().GetField("designPosition").GetValue(migrated),
                Is.EqualTo(new Vector2(newX, newY)));
        }

        [Test]
        public void CardChargeReadsWholePointsFromLegacyCheckpoints()
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            var run = new RunState();
            run.StartNewRun();
            string territory = run.Progression.territoryId;
            string json = "{\"territory\":\"" + territory +
                "\",\"level\":1,\"cardChargePoints\":5,\"cores\":[{\"slot\":0,\"kind\":" + (int)V4PegKind.Explosion + "}]}";
            var restore = typeof(RunState).GetMethod("TryRestoreV4Checkpoint", priv);
            var checkpoint = JsonUtility.FromJson(json, restore.GetParameters()[0].ParameterType);
            Assert.That(restore.Invoke(run, new[] { checkpoint, V4CardCatalog.Load() }), Is.EqualTo(true));

            var board = new V4PinballBoard(new V4PinballSettings(), null, 117);
            board.AttachRunCards(run.V4Cards);
            Assert.That(board.TryConsumeCardCharge(), Is.True);
            Assert.That(board.CardCharge, Is.EqualTo(1f));
            board.Dispose();
        }

        [Test]
        public void CardChargeKeepsPartialProgressAndMultipleEarnedChoicesAcrossBoardRebuild()
        {
            var settings = new V4PinballSettings();
            var run = new RunState();
            run.StartNewRun();
            var board = new V4PinballBoard(settings, null, 117);
            var rebuilt = new V4PinballBoard(settings, null, 118);
            var addCharge = typeof(V4PinballBoard).GetMethod("AddCardChargeUnits", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                board.AttachRunCards(run.V4Cards);
                board.Build(null, false);
                addCharge.Invoke(board, new object[] { 4L });
                Assert.That(board.CardCharge, Is.EqualTo(1));
                addCharge.Invoke(board, new object[] { 18L });
                Assert.That(board.CardCharge, Is.EqualTo(5.5f));
                rebuilt.AttachRunCards(run.V4Cards);
                rebuilt.Build(null, false);
                Assert.That(rebuilt.CardChargeRequired, Is.EqualTo(6));
                Assert.That(rebuilt.CardCharge, Is.EqualTo(5.5f));
                Assert.That(rebuilt.HasPendingCardReward, Is.False);
                addCharge.Invoke(rebuilt, new object[] { 4L });
                Assert.That(rebuilt.TryConsumeCardCharge(), Is.True);
                Assert.That(rebuilt.CardCharge, Is.EqualTo(.5f));
                addCharge.Invoke(rebuilt, new object[] { 46L });
                Assert.That(rebuilt.TryConsumeCardCharge(), Is.True);
                Assert.That(rebuilt.HasPendingCardReward, Is.True);
                Assert.That(rebuilt.TryConsumeCardCharge(), Is.True);
                Assert.That(rebuilt.HasPendingCardReward, Is.False);
                Assert.That(rebuilt.CardCharge, Is.Zero);
                addCharge.Invoke(rebuilt, new object[] { 3L });
                run.StartNewRun();
                Assert.That(rebuilt.CardCharge, Is.Zero);
            }
            finally { board.Dispose(); rebuilt.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ContinuousLevelLayoutsAreSeededAndSafe()
        {
            string previous = null;
            foreach (int id in Enumerable.Range(1, 25).Concat(new[] { 29, 30, 31, 1000, 1001 }))
            {
                int band = Mathf.Min(3, (id - 1) / 5);
                string first = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var stage = BattleProgression.ForLevel(id);
                    using var board = new V4PinballBoard(new V4PinballSettings(), null, attempt, stage);
                    bool boss = id % 10 == 0;
                    Assert.That(stage.IsBossBattle, Is.EqualTo(boss), $"Level {id}");
                    board.Build(null, stage.IsBossBattle, id);
                    var bosses = board.Monsters.Where(m => m.ChapterDefinition.kind == BattleLevelType.Boss).ToArray();
                    Assert.That(bosses.Length, Is.EqualTo(boss ? 1 : 0), $"Level {id}");
                    if (boss)
                        Assert.That(bosses[0].ChapterDefinition.id, Is.EqualTo(id == 10 ? "clockwork-lord" :
                            id == 20 ? "illusionist" : "final-demon"));
                    var pegs = board.Root.GetComponentsInChildren<V4BoardPeg>();
                    int normals = pegs.Count(peg => peg.Kind == V4PegKind.Normal);
                    Assert.That(normals, Is.InRange(new[] {8,10,11,12}[band], new[] {12,14,16,18}[band]));
                    Assert.That(board.Monsters.Count - bosses.Length, Is.InRange(new[] {2,3,3,4}[band], new[] {3,4,5,6}[band]));
                    Assert.That(pegs.Count(peg => peg.name.StartsWith("SplitFixed_")), Is.EqualTo(3));
                    foreach (var kind in new[] { V4PegKind.Coin, V4PegKind.AmmoPickup, V4PegKind.CardCharge,
                        V4PegKind.Burn, V4PegKind.Explosion, V4PegKind.Lightning, V4PegKind.Recycle })
                        Assert.That(pegs.Any(peg => peg.Kind == kind), Is.True, $"Level {id}: {kind}");
                    var objects = pegs.Select(peg => peg.transform).Concat(board.Monsters.Select(m => m.transform)).ToArray();
                    foreach (var item in objects)
                    {
                        Assert.That(item.position.x, Is.InRange(-4f, 3f));
                        Assert.That(item.position.y, Is.InRange(-4f, 4.5f));
                        foreach (var other in objects)
                            if (item != other) Assert.That(Vector2.Distance(item.position, other.position), Is.GreaterThan(.9f));
                    }
                    string signature = string.Join(";", objects.Select(t => t.name + t.position.ToString("F3")));
                    if (attempt == 0)
                    {
                        Assert.That(signature, Is.Not.EqualTo(previous));
                        first = previous = signature;
                    }
                    else Assert.That(signature, Is.EqualTo(first));
                    board.Root.gameObject.SetActive(false);
                }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator DefeatPaysOnceAndReloadDoesNotPayTheSameKillAgain()
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "v4-defeat-" + System.Guid.NewGuid());
            var path = System.IO.Path.Combine(folder, "wallet.json");
            float previousScale = Time.timeScale;
            var catalog = V4CardCatalog.Load();
            var wallet = new V4CardCollection(catalog, path);
            var walletField = typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv);
            var boardField = typeof(GameplayScreen).GetField("v4Board", priv);
            var choose = typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", priv);
            var fire = typeof(GameplayScreen).GetMethod("FireV4", priv);
            var evaluate = typeof(GameplayScreen).GetMethod("EvaluateV4Outcome", priv);
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                var root = Object.FindFirstObjectByType<GameRoot>();
                walletField.SetValue(root, wallet);
                SubmitScreenButton(root, "Home_Button_Start");
                var screen = (GameplayScreen)root.CurrentScreen;
                var board = (V4PinballBoard)boardField.GetValue(screen);
                board.SetInventory(2, board.Gold);
                float deadline = Time.realtimeSinceStartup + 3f;
                while (!screen.CanLaunchPlayerMarble && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(screen.CanLaunchPlayerMarble, Is.True);
                fire.Invoke(screen, new object[] { 20f });
                Assert.That(board.Ammo, Is.EqualTo(1));
                var peg = board.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>();
                board.HandlePegHit(board.ActiveMarbles[0], peg);
                int coinGold = wallet.Gold;
                Assert.That(coinGold, Is.InRange(1, 3));
                board.Monsters[0].ApplyDamage(board.Monsters[0].CurrentHealth);
                Assert.That(new V4CardCollection(catalog, path).Gold, Is.EqualTo(coinGold + 2));

                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                root = Object.FindFirstObjectByType<GameRoot>();
                wallet = new V4CardCollection(catalog, path);
                walletField.SetValue(root, wallet);
                SubmitScreenButton(root, "Home_Button_Start");
                screen = (GameplayScreen)root.CurrentScreen;
                board = (V4PinballBoard)boardField.GetValue(screen);
                board.Monsters[0].ApplyDamage(board.Monsters[0].CurrentHealth);
                Assert.That(wallet.Gold, Is.EqualTo(coinGold + 2));
                Assert.That(board.Gold, Is.EqualTo(coinGold + 2));
                Assert.That(board.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>().Kind, Is.EqualTo(V4PegKind.Normal));

                deadline = Time.realtimeSinceStartup + 3f;
                while (!screen.CanLaunchPlayerMarble && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(screen.CanLaunchPlayerMarble, Is.True);
                board.SetInventory(1, board.Gold);
                fire.Invoke(screen, new object[] { 20f });
                Assert.That(board.Ammo, Is.Zero);
                var charge = typeof(V4PinballBoard).GetMethod("AddCardChargeUnits", priv);
                charge.Invoke(board, new object[] { 24L });
                var offerField = typeof(GameplayScreen).GetField("v4CardOffers", priv);
                var pickReward = typeof(GameplayScreen).GetMethod("ChooseV4Card", priv);
                yield return null;
                Assert.That(offerField.GetValue(screen), Is.Null, "A live shot cannot pause for the pending card.");
                var survivor = board.Monsters.First(enemy => !enemy.IsDefeated);
                float health = survivor.CurrentHealth;
                survivor.ApplyBurn(1, 1, .2f);
                board.RecycleMarble(board.ActiveMarbles[0]);
                yield return null;
                Assert.That(offerField.GetValue(screen), Is.Null, "Burn ticks are part of the shot settlement.");
                deadline = Time.realtimeSinceStartup + 3f;
                while (offerField.GetValue(screen) == null && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(survivor.CurrentHealth, Is.EqualTo(health - 1f));
                Assert.That(Time.timeScale, Is.Zero);
                var offers = (V4ShopCard[])offerField.GetValue(screen);
                Assert.That(offers, Has.Length.EqualTo(3));
                var selected = offers.First(entry => entry.id != "CARD_26");
                pickReward.Invoke(screen, new object[] { selected });
                Assert.That(board.HasPendingCardReward, Is.False);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(screen.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.Result));
                Assert.That(root.RunState.ActiveLevel, Is.Null);
                Assert.That(wallet.Gold, Is.EqualTo(coinGold + 7));
                Assert.That(board.Gold, Is.EqualTo(coinGold + 7));
                evaluate.Invoke(screen, null);
                Assert.That(new V4CardCollection(catalog, path).Gold, Is.EqualTo(coinGold + 7));
                TestContext.WriteLine($"[GoldAudit] LV1 defeat peg={coinGold} kills=2 defeat=5 total={wallet.Gold}");

                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                root = Object.FindFirstObjectByType<GameRoot>();
                wallet = new V4CardCollection(catalog, path);
                walletField.SetValue(root, wallet);
                SubmitScreenButton(root, "Home_Button_Start");
                screen = (GameplayScreen)root.CurrentScreen;
                board = (V4PinballBoard)boardField.GetValue(screen);
                board.SetInventory(0, 0);
                evaluate.Invoke(screen, null);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(wallet.Gold, Is.EqualTo(coinGold + 7), "An unplayed battle cannot grant failure gold.");
            }
            finally
            {
                Time.timeScale = previousScale;
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, false);
            }
        }

        [UnityTest]
        public IEnumerator ContinuousLevelHomeFitsBothPortraitTargets()
        {
            var catalog = V4CardCatalog.Load();
            var wallet = new V4CardCollection(catalog,
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json"));
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null;
            var root = Object.FindFirstObjectByType<GameRoot>();
            var runtimePanel = root.CurrentScreen.GetComponent<UnityEngine.UIElements.UIDocument>().panelSettings;
            foreach (var size in new[] { new Vector2Int(750, 1334), new Vector2Int(780, 1688) })
            {
                var host = new GameObject("ChapterHomePortraitTest");
                var target = new RenderTexture(size.x, size.y, 24);
                Assert.That(target.Create(), Is.True);
                var panel = Object.Instantiate(runtimePanel);
                panel.targetTexture = target;
                var home = host.AddComponent<HomeScreenController>();
                try
                {
                    home.Setup(panel, wallet, () => false, null, null);
                    var tree = host.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
                    var viewport = UnityEngine.UIElements.UQueryExtensions.Q(tree, "HomeViewport");
                    var artboard = UnityEngine.UIElements.UQueryExtensions.Q(tree, "HomeArtboard");
                    for (int i = 0; i < 12 && viewport.worldBound.height <= 0; i++) yield return null;
                    yield return null;
                    Rect bounds = artboard.worldBound;
                    Assert.That(bounds.width, Is.GreaterThan(0f));
                    Assert.That(bounds.width / bounds.height, Is.EqualTo(750f / 1334f).Within(.002f));
                    Assert.That(bounds.width, Is.LessThanOrEqualTo(viewport.worldBound.width + 1f));
                    Assert.That(bounds.height, Is.LessThanOrEqualTo(viewport.worldBound.height + 1f));
                    var next = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_Button_ChapterNext");
                    Assert.That(next.resolvedStyle.display, Is.EqualTo(UnityEngine.UIElements.DisplayStyle.None));
                    var previous = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_Button_ChapterPrevious");
                    Assert.That(previous.resolvedStyle.display, Is.EqualTo(UnityEngine.UIElements.DisplayStyle.None));
                    var artwork = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_ChapterMonsterPreview_Enemy02");
                    Assert.That(artwork.resolvedStyle.display, Is.EqualTo(UnityEngine.UIElements.DisplayStyle.None));
                    var start = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_Button_Start");
                    Assert.That(tree.panel.Pick(start.worldBound.center), Is.SameAs(start));

                    string destination = System.Environment.GetEnvironmentVariable("PINBALL_CHAPTER_CAPTURE");
                    if (!string.IsNullOrEmpty(destination))
                    {
                        RenderTexture previousTarget = RenderTexture.active;
                        var capture = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                        try
                        {
                            RenderTexture.active = target;
                            capture.ReadPixels(new Rect(0f, 0f, size.x, size.y), 0, 0);
                            capture.Apply();
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(destination,
                                $"Home-{size.x}x{size.y}.png"), capture.EncodeToPNG());
                        }
                        finally
                        {
                            RenderTexture.active = previousTarget;
                            Object.Destroy(capture);
                        }
                    }
                }
                finally
                {
                    Object.Destroy(host);
                    Object.Destroy(panel);
                    Object.Destroy(target);
                }
                yield return null;
            }
        }

        private static void SubmitBattleButton(Toolkit.VisualElement tree, string name)
        {
            var button = Toolkit.UQueryExtensions.Q<Toolkit.Button>(tree, name);
            Assert.That(button.enabledInHierarchy, Is.True, name);
            Assert.That(tree.panel.Pick(button.worldBound.center), Is.SameAs(button), name);
            using var submit = Toolkit.NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator RapidFireStopsOnReleasePauseAndEmptyMagazine() => ExerciseRapidFire(false);

        [UnityTest]
        public IEnumerator RapidFireFullMagazineSettlesEachSplitFamilyOnce() => ExerciseRapidFire(true);

        private static IEnumerator ExerciseRapidFire(bool controlledDrains)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null;
            var root = Object.FindFirstObjectByType<GameRoot>();
            try
            {
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", flags).SetValue(root, wallet);
                root.ShowHome();
                yield return null;
                SubmitScreenButton(root, "Home_Button_Start");
                var screen = (GameplayScreen)root.CurrentScreen;
                var board = (V4PinballBoard)typeof(GameplayScreen).GetField("v4Board", flags).GetValue(screen);
                var tree = screen.GetComponentInChildren<V4BattleUIController>().GetComponent<Toolkit.UIDocument>().rootVisualElement;
                var rapid = Toolkit.UQueryExtensions.Q<Toolkit.Button>(tree, "rapid-fire-button");
                void Press(bool down)
                {
                    var mouse = new Event { type = down ? EventType.MouseDown : EventType.MouseUp,
                        mousePosition = rapid.worldBound.center, button = 0, clickCount = 1 };
                    if (down)
                    {
                        Assert.That(tree.panel.Pick(rapid.worldBound.center), Is.SameAs(rapid));
                        using var evt = Toolkit.PointerDownEvent.GetPooled(mouse);
                        evt.target = rapid;
                        rapid.SendEvent(evt);
                    }
                    else
                    {
                        using var evt = Toolkit.PointerUpEvent.GetPooled(mouse);
                        evt.target = rapid;
                        rapid.SendEvent(evt);
                    }
                }

                // Exercise guaranteed per-ball returns in the drain test and a fixed magazine in the input test.
                var tuning = (V4PinballSettings)typeof(GameplayScreen).GetField("v4Settings", flags).GetValue(screen);
                tuning.drainAmmoReturnPercent = controlledDrains ? 100 : 0;
                board.Root.Find("AmmoPickupPeg")?.GetComponent<V4BoardPeg>().RestoreNormalAfterPickup();
                foreach (var m in board.Monsters)
                    typeof(V4Monster).GetField("currentHealth", flags).SetValue(m, 100000f);
                yield return new WaitForSeconds(.65f);
                int ammo = board.Ammo;
                Assert.That(ammo, Is.GreaterThanOrEqualTo(4));
                if (controlledDrains)
                {
                    Press(true);
                    float timeout = Time.realtimeSinceStartup + 12f;
                    // Hold each base marble at the lane exit to control the eventual drain order.
                    while (Time.realtimeSinceStartup < timeout)
                    {
                        yield return new WaitForFixedUpdate();
                        foreach (var state in board.ActiveMarbles)
                            if (state.HasExitedLauncher) state.Marble.Body.simulated = false;
                        if (board.Ammo == 0 && board.ActiveMarbles.All(state => state.HasExitedLauncher)) break;
                    }
                    Press(false);
                    var parents = board.ActiveMarbles.ToArray();
                    Assert.That(board.Ammo, Is.Zero);
                    Assert.That(parents.Length, Is.EqualTo(ammo));
                    Assert.That(parents.All(state => state.HasExitedLauncher && state.SplitGeneration == 0));
                    board.HandlePegHit(parents[0], board.Root.Find("SplitFixed_Left").GetComponent<V4BoardPeg>());
                    var child = board.ActiveMarbles.Single(state => state.SplitGeneration > 0);
                    child.Marble.Body.simulated = false;
                    var exit = board.Root.GetComponentInChildren<V4ExitOpening>();
                    void Drain(V4MarbleState ball) =>
                        exit.SendMessage("OnTriggerEnter2D", ball.GetComponent<CircleCollider2D>());
                    Drain(parents[0]);
                    Drain(parents[1]);
                    yield return new WaitForSeconds(.3f);
                    Assert.That(board.CardCharge, Is.EqualTo(.25f), "First family still has a child.");
                    Drain(child);
                    for (int i = 2; i < parents.Length; ++i) Drain(parents[i]);
                    yield return new WaitForSeconds(.3f);
                    Assert.That(board.UnresolvedMarbleCount, Is.Zero);
                    Assert.That(board.CardCharge, Is.EqualTo(ammo * .25f));
                    Assert.That(board.IsBoardResolved, Is.True);
                    Assert.That(board.Ammo, Is.EqualTo(ammo + 1), "Every base marble and the split child return one ammo.");
                    Assert.That(screen.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.PlayerInput));
                    yield break;
                }
                Press(true);
                Press(false);
                yield return new WaitForSeconds(.35f);
                Assert.That(board.Ammo, Is.EqualTo(ammo));
                Press(true);
                float deadline = Time.realtimeSinceStartup + 3f;
                while (board.Ammo == ammo && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(board.Ammo, Is.EqualTo(ammo - 1));
                Press(false);
                yield return new WaitForSeconds(1.2f);
                Assert.That(board.Ammo, Is.EqualTo(ammo - 1));
                Press(true);
                SubmitBattleButton(tree, "v4-pause");
                yield return null;
                yield return null;
                SubmitBattleButton(tree, "v4-pause-resume");
                yield return new WaitForSeconds(.8f);
                Assert.That(board.Ammo, Is.EqualTo(ammo - 1));
                Press(false);
                var speeds = new List<float>();
                int simultaneous = 0;
                board.AmmoChanged += _ =>
                {
                    if (speeds.Count == ammo - 1) return;
                    var shots = board.ActiveMarbles.Where(s => s.SplitGeneration == 0).ToArray();
                    simultaneous = Mathf.Max(simultaneous, shots.Length);
                    speeds.Add(shots.Last().Marble.Body.linearVelocity.y);
                };
                Press(true);
                deadline = Time.realtimeSinceStartup + 14f;
                while (board.Ammo > 0 && Time.realtimeSinceStartup < deadline)
                {
                    Assert.That(board.UnresolvedMarbleCount, Is.LessThanOrEqualTo(40));
                    Assert.That(board.ActiveMarbles.Count(s => s.SplitGeneration == 0 && !s.HasExitedLauncher), Is.LessThanOrEqualTo(1));
                    yield return null;
                }
                Assert.That(board.Ammo, Is.Zero);
                Assert.That(speeds.Count, Is.EqualTo(ammo - 1));
                Assert.That(speeds.Distinct().Count(), Is.GreaterThan(1));
                Assert.That(simultaneous, Is.GreaterThan(1));
                Assert.That(screen.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.PlayerLaunch));
                Assert.That(rapid.enabledInHierarchy, Is.False);
                Debug.Log($"[RapidFireTest] speeds={string.Join(",", speeds)} simultaneous={simultaneous}");
                board.SetInventory(1, board.Gold);
                yield return new WaitForSeconds(1.2f);
                Assert.That(board.Ammo, Is.EqualTo(1), "An empty magazine must end the hold even if ammo returns.");
                Press(false);
            }
            finally
            {
                Time.timeScale = 1;
                root.ShowHome();
                System.IO.File.Delete(path);
            }
        }

        [UnityTest]
        public IEnumerator PauseFreezesShotAndResetsOnlyCurrentLevel()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            var boardField = typeof(GameplayScreen).GetField("v4Board", flags);
            string[] Layout(V4PinballBoard board) => board.Root.GetComponentsInChildren<V4BoardPeg>()
                .Select(p => $"{p.Kind}/{p.SplitMultiplier}/{p.transform.position:F4}").OrderBy(id => id).ToArray();
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                var root = Object.FindFirstObjectByType<GameRoot>();
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", flags).SetValue(root, wallet);
                root.ShowHome();
                yield return null;
                SubmitScreenButton(root, "Home_Button_Start");
                var screen = (GameplayScreen)root.CurrentScreen;
                var board = (V4PinballBoard)boardField.GetValue(screen);
                var tree = screen.GetComponentInChildren<V4BattleUIController>().GetComponent<Toolkit.UIDocument>().rootVisualElement;
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!screen.CanLaunchPlayerMarble && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(screen.CanLaunchPlayerMarble, Is.True);
                var initialPegs = Layout(board);
                var positions = board.Monsters.Select(m => m.transform.position).ToArray();
                int initialAmmo = board.Ammo;
                int xp = wallet.AccountTotalXP;
                int gold = wallet.Gold;

                typeof(GameplayScreen).GetMethod("StartCharging", flags).Invoke(screen, null);
                SubmitBattleButton(tree, "v4-pause");
                typeof(GameplayScreen).GetMethod("OpenPauseMenu", flags).Invoke(screen, null);
                yield return null;
                yield return null;
                var launch = Toolkit.UQueryExtensions.Q(tree, "launch-button");
                Assert.That(tree.panel.Pick(launch.worldBound.center), Is.Not.SameAs(launch));
                Assert.That(launch.enabledInHierarchy, Is.False);
                Assert.That(screen.CanLaunchPlayerMarble, Is.False);
                typeof(GameplayScreen).GetMethod("ReleaseLaunch", flags).Invoke(screen, null);
                Assert.That(board.Ammo, Is.EqualTo(initialAmmo));
                SubmitBattleButton(tree, "v4-pause-resume");
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                yield return null;
                yield return null;
                typeof(GameplayScreen).GetMethod("FireV4", flags).Invoke(screen, new object[] { 50f });
                var parent = board.ActiveMarbles.Single();
                deadline = Time.realtimeSinceStartup + 4f;
                while (!parent.HasExitedLauncher && Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();
                Assert.That(parent.HasExitedLauncher, Is.True);
                board.HandlePegHit(parent, board.Root.Find("SplitFixed_Left").GetComponent<V4BoardPeg>());
                var child = board.ActiveMarbles.First(item => item.SplitGeneration > 0);
                board.HandlePegHit(child, board.Root.Find("MarbleRecycleVortex").GetComponent<V4BoardPeg>());
                var coinPeg = board.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>();
                board.HandlePegHit(parent, coinPeg);
                Assert.That(wallet.Gold - gold, Is.InRange(1, 3));
                gold = wallet.Gold;
                var monster = board.Monsters[0];
                monster.ApplyBurn(1, 2, .12f);
                float hp = monster.CurrentHealth;
                var body = parent.Marble.Body;
                Vector2 position = body.position, velocity = body.linearVelocity;
                Assert.That(velocity.sqrMagnitude, Is.Positive);
                SubmitBattleButton(tree, "v4-pause");
                yield return new WaitForSecondsRealtime(.65f);
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(body.position, Is.EqualTo(position));
                Assert.That(body.linearVelocity, Is.EqualTo(velocity));
                Assert.That(child.IsVortexRecycling, Is.True);
                Assert.That(monster.CurrentHealth, Is.EqualTo(hp));
                Assert.That(board.Ammo, Is.EqualTo(initialAmmo - 1));
                Assert.That(screen.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.PlayerLaunch));
                SubmitBattleButton(tree, "v4-pause-resume");
                Assert.That(body.linearVelocity, Is.EqualTo(velocity));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                yield return new WaitForFixedUpdate();
                Assert.That(body.position, Is.Not.EqualTo(position));
                monster.ApplyDamage(10000);
                Assert.That(wallet.Gold, Is.EqualTo(gold + 2));
                yield return null;
                yield return null;
                SubmitBattleButton(tree, "v4-pause");
                yield return null;
                yield return null;
                SubmitBattleButton(tree, "v4-pause-restart");
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(root.CurrentScreen, Is.Not.SameAs(screen));
                yield return null;
                yield return null;
                Assert.That(board.Root, Is.Null);
                var retry = (V4PinballBoard)boardField.GetValue(root.CurrentScreen);
                Assert.That(retry.Ammo, Is.EqualTo(initialAmmo));
                Assert.That(retry.UnresolvedMarbleCount, Is.Zero);
                Assert.That(retry.CardCharge, Is.Zero);
                Assert.That(retry.Monsters.All(m => !m.IsBurning && m.CurrentHealth == m.MaximumHealth), Is.True);
                Assert.That(retry.Monsters.Select(m => m.transform.position), Is.EqualTo(positions));
                Assert.That(Layout(retry), Is.EqualTo(initialPegs));
                Assert.That(root.RunState.ActiveLevel.LevelId, Is.EqualTo(1));
                deadline = Time.realtimeSinceStartup + 3f;
                while (!((GameplayScreen)root.CurrentScreen).CanLaunchPlayerMarble && Time.realtimeSinceStartup < deadline)
                    yield return null;
                typeof(GameplayScreen).GetMethod("FireV4", flags).Invoke(root.CurrentScreen, new object[] { 25f });
                retry.HandlePegHit(retry.ActiveMarbles.Single(), retry.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>());
                retry.Monsters[0].ApplyDamage(10000);
                Assert.That(wallet.Gold, Is.EqualTo(gold + 2));
                retry.Monsters[1].ApplyBurn(10000, 1, .2f);
                tree = root.CurrentScreen.GetComponentInChildren<V4BattleUIController>().GetComponent<Toolkit.UIDocument>().rootVisualElement;
                SubmitBattleButton(tree, "v4-pause");
                yield return null;
                yield return null;
                SubmitBattleButton(tree, "v4-pause-exit");
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(retry.Root, Is.Null);
                Assert.That(FindScreenLabel(root, "Home_Text_ChapterTitle").text, Is.EqualTo("LEVEL 1"));
                var disk = new V4CardCollection(wallet.Catalog, path);
                Assert.That(disk.HighestUnlockedLevel, Is.EqualTo(1));
                Assert.That(disk.AccountTotalXP, Is.EqualTo(xp));
                Assert.That(disk.Gold, Is.EqualTo(gold + 2));
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", flags).SetValue(root, disk);
                SubmitScreenButton(root, "Home_Button_Start");
                var afterExit = (V4PinballBoard)boardField.GetValue(root.CurrentScreen);
                Assert.That(afterExit.Ammo, Is.EqualTo(initialAmmo));
                Assert.That(Layout(afterExit), Is.EqualTo(initialPegs));
                Assert.That(afterExit.Monsters.Select(m => m.transform.position), Is.EqualTo(positions));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                root.ShowHome();
            }
            finally
            {
                Time.timeScale = 1f;
                System.IO.File.Delete(path);
            }
        }

        [UnityTest]
        public IEnumerator ContinuousLevelShotWaitsForSplitVortexAndCards()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                var root = Object.FindFirstObjectByType<GameRoot>();
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", flags).SetValue(root, wallet);
                root.ShowHome();
                yield return null;
                SubmitScreenButton(root, "Home_Button_Start");
                var screen = (GameplayScreen)root.CurrentScreen;
                var board = (V4PinballBoard)typeof(GameplayScreen).GetField("v4Board", flags).GetValue(screen);
                float deadline = Time.realtimeSinceStartup + 4;
                while (!screen.CanLaunchPlayerMarble && Time.realtimeSinceStartup < deadline) yield return null;
                board.SetInventory(1, 0);
                typeof(GameplayScreen).GetMethod("FireV4", flags).Invoke(screen, new object[] { 50f });
                Assert.That(board.Ammo, Is.Zero);
                var parent = board.ActiveMarbles.Single();
                while (!parent.HasExitedLauncher && Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();
                Assert.That(parent.HasExitedLauncher, Is.True);
                board.HandlePegHit(parent, board.Root.Find("SplitFixed_Left").GetComponent<V4BoardPeg>());
                var child = board.ActiveMarbles.First(item => item.SplitGeneration > 0);
                board.HandlePegHit(child, board.Root.Find("MarbleRecycleVortex").GetComponent<V4BoardPeg>());
                Assert.That(child.IsVortexRecycling, Is.True);
                board.RecycleMarble(parent);
                foreach (var monster in board.Monsters) monster.ApplyDamage(10000);
                typeof(V4PinballBoard).GetMethod("AddCardChargeUnits", flags).Invoke(board, new object[] { 48L });
                yield return null;
                Assert.That(board.IsBoardResolved, Is.False);
                Assert.That(screen.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.PlayerLaunch));
                Assert.That(Time.timeScale, Is.Positive);
                deadline = Time.realtimeSinceStartup + 3f;
                while (child.IsVortexRecycling && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(child.VortexReturnsUsed, Is.EqualTo(1));
                foreach (var active in board.ActiveMarbles.ToArray()) board.RecycleMarble(active);
                var field = typeof(GameplayScreen).GetField("v4CardOffers", flags);
                var choose = typeof(GameplayScreen).GetMethod("ChooseV4Card", flags);
                for (int i = 0; i < 2; i++)
                {
                    while (field.GetValue(screen) == null && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(Time.timeScale, Is.Zero);
                    typeof(GameplayScreen).GetMethod("OpenPauseMenu", flags).Invoke(screen, null);
                    Assert.That((bool)typeof(GameplayScreen).GetField("v4PauseOpen", flags).GetValue(screen), Is.False);
                    var offer = ((V4ShopCard[])field.GetValue(screen)).First();
                    choose.Invoke(screen, new object[] { offer });
                    Assert.That(root.RunState.V4Cards.Rank(offer.id), Is.Positive);
                }
                yield return null;
                yield return null;
                Assert.That(wallet.HighestUnlockedLevel, Is.EqualTo(1));
                screen.transform.Find("BattleUI/SafeArea/ResultOverlay/VictoryPanel").GetComponentInChildren<Button>().onClick.Invoke();
                Assert.That(wallet.HighestUnlockedLevel, Is.EqualTo(2));
                Assert.That(Time.timeScale, Is.Positive);
                Assert.That(wallet.Catalog.cards.All(card => root.RunState.V4Cards.Rank(card.id) == 0), Is.True);
                root.ShowHome();
            }
            finally
            {
                Time.timeScale = 1f;
                System.IO.File.Delete(path);
            }
        }

        [UnityTest]
        public IEnumerator ContinuousLevelBossCadenceAndFallback()
        {
            var type = typeof(BattleLevel).Assembly.GetType("PinballRoguelite.ContinuousLevels");
            var fallback = type.GetMethod("SafeBoard", BindingFlags.Static | BindingFlags.NonPublic);
            for (int id = 1; id <= 1000; id++)
            {
                var stage = BattleProgression.ForLevel(id);
                Assert.That(stage.IsBossBattle, Is.EqualTo(id % 10 == 0), $"Level {id}");
                if (!stage.IsBossBattle) continue;

                // Exercise every milestone layout, plus one emergency layout per Boss theme.
                var layouts = id <= 30
                    ? new[] { stage, (BattleLevel)fallback.Invoke(null, new object[] { stage }) }
                    : new[] { stage };
                foreach (var layout in layouts)
                {
                    Assert.That(layout.LevelId, Is.EqualTo(id));
                    Assert.That(layout.Type, Is.EqualTo(BattleLevelType.Boss));
                    using var board = new V4PinballBoard(new V4PinballSettings(), null, 123, layout);
                    board.Build(null, true, id);
                    var boss = board.Monsters.Single(m => m.ChapterDefinition.kind == BattleLevelType.Boss);
                    Assert.That(boss.ChapterDefinition.id, Is.EqualTo(stage.Encounter.bossId), $"Level {id}");
                    board.Root.gameObject.SetActive(false);
                }
                yield return null;
            }
        }

        [Test]
        public void ContinuousLevelConfigAndEmergencyTemplate()
        {
            var type = typeof(BattleLevel).Assembly.GetType("PinballRoguelite.ContinuousLevels");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var config = type.GetField("config", flags);
            object saved = config.GetValue(null);
            try
            {
                string json = Resources.Load<TextAsset>("Gameplay/ContinuousLevels").text
                    .Replace("\"minPegs\": 8, \"maxPegs\": 12", "\"minPegs\": 7, \"maxPegs\": 7")
                    .Replace("\"minEnemies\": 2, \"maxEnemies\": 3", "\"minEnemies\": 3, \"maxEnemies\": 3")
                    .Replace("\"eliteLevels\": []", "\"eliteLevels\": [2]")
                    .Replace("\"bossLevels\": []", "\"bossLevels\": [3]");
                config.SetValue(null, JsonUtility.FromJson(json, type));
                for (int id = 1; id <= 4; id++)
                {
                    var stage = (BattleLevel)type.GetMethod(id == 4 ? "SafeLevel" : "Create", flags).Invoke(null, new object[] { id });
                    using var board = new V4PinballBoard(new V4PinballSettings(), null, 123, stage);
                    board.Build(null, stage.IsBossBattle, id);
                    Assert.That(board.Root.GetComponentsInChildren<V4BoardPeg>().Count(peg => peg.Kind == V4PegKind.Normal),
                        Is.EqualTo(id == 4 ? 8 : 7));
                    Assert.That(board.Monsters.Count, Is.EqualTo(id == 4 ? 2 : id == 1 ? 3 : 4));
                    Assert.That(board.Monsters.Count(monster => monster.ChapterDefinition.kind == BattleLevelType.Boss), Is.EqualTo(id == 3 ? 1 : 0));
                    Assert.That(board.Monsters.Count(monster => monster.ChapterDefinition.kind == BattleLevelType.Elite), Is.EqualTo(id == 2 ? 1 : 0));
                    board.Root.gameObject.SetActive(false);
                }
            }
            finally { config.SetValue(null, saved); }
        }

        [TestCase("demon-castle", 3, false, 3)]
        [TestCase("clockwork-workshop", 4, true, 10)]
        [TestCase("abyss-throne", 5, true, 26)]
        public void ContinuousLevelMigratesCheckpointWithoutSpending(string theme, int stage, bool pending, int expected)
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            try
            {
                string json = "{'gold':123,'purchased':['CARD_01'],'runCheckpoint':{'territory':'" + theme +
                    "','level':" + stage + ",'pendingCoreReward':" + (pending ? "true" : "false") + "}}";
                System.IO.File.WriteAllText(path, json.Replace((char)39, (char)34));
                var catalog = V4CardCatalog.Load();
                var wallet = new V4CardCollection(catalog, path);
                Assert.That(wallet.HighestUnlockedLevel, Is.EqualTo(expected));
                Assert.That(wallet.Credit(1), Is.True);
                var restored = new V4CardCollection(catalog, path);
                Assert.That(restored.HighestUnlockedLevel, Is.EqualTo(expected));
                Assert.That(restored.Gold, Is.EqualTo(124));
                Assert.That(restored.IsUnlocked(catalog.cards.First(card => card.id == "CARD_01")), Is.True);
            }
            finally { System.IO.File.Delete(path); }
        }

        [UnityTest]
        public IEnumerator ContinuousLevelsConfirmOnlyOnceAndRetrySameLevel()
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            var catalog = V4CardCatalog.Load();
            var field = typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv);
            var boardField = typeof(GameplayScreen).GetField("v4Board", priv);
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                var root = Object.FindFirstObjectByType<GameRoot>();
                var wallet = new V4CardCollection(catalog, path);
                field.SetValue(root, wallet);
                root.ShowHome();
                yield return null;
                Assert.That(FindScreenLabel(root, "Home_Text_ChapterTitle").text, Is.EqualTo("LEVEL 1"));
                SubmitScreenButton(root, "Home_Button_Start");
                for (int id = 1; id <= 20; id++)
                {
                    yield return null;
                    var screen = (GameplayScreen)root.CurrentScreen;
                    var board = (V4PinballBoard)boardField.GetValue(screen);
                    Assert.That(root.RunState.ActiveLevel.LevelId, Is.EqualTo(id));
                    Assert.That(root.RunState.V4OpeningCore, Is.Null);
                    Assert.That(board.CardCharge, Is.Zero);
                    Assert.That(screen.GetComponentInChildren<V4BattleUIController>(), Is.Not.Null);
                    var tree = screen.GetComponentInChildren<V4BattleUIController>().GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
                    Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(tree, "top-hud"), Is.Null);
                    Assert.That(Time.timeScale, Is.Positive);
                    int oldXp = wallet.AccountTotalXP;
                    int oldGold = wallet.Gold;
                    int bosses = id % 10 == 0 ? 1 : 0;
                    Assert.That(board.Monsters.Count(m => m.ChapterDefinition.kind == BattleLevelType.Boss), Is.EqualTo(bosses));
                    int normals = board.Monsters.Count - bosses;
                    var rewards = root.RunState.Progression.goldRewards;
                    int kills = normals * rewards.normalKill + bosses * rewards.bossKill;
                    var growth = AccountGrowth.Config;
                    int xp = normals * growth.normalKillXp + bosses * growth.bossKillXp +
                        (bosses == 1 ? growth.bossWinXp : growth.normalWinXp);
                    foreach (var monster in board.Monsters) monster.ApplyDamage(10000f);
                    float deadline = Time.realtimeSinceStartup + 3f;
                    while (screen.CurrentTurn != GameplayScreen.CombatTurn.Result && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.That(wallet.HighestUnlockedLevel, Is.EqualTo(id));
                    Assert.That(wallet.AccountTotalXP, Is.EqualTo(oldXp));
                    Assert.That(wallet.Gold, Is.EqualTo(oldGold + kills));
                    if (id == 2)
                    {
                        root.ShowHome();
                        wallet = new V4CardCollection(catalog, path);
                        field.SetValue(root, wallet);
                        root.ShowHome();
                        yield return null;
                        SubmitScreenButton(root, "Home_Button_Start");
                        screen = (GameplayScreen)root.CurrentScreen;
                    }
                    typeof(GameplayScreen).GetMethod("OpenPauseMenu", priv).Invoke(screen, null);
                    Assert.That(Time.timeScale, Is.Positive);
                    var button = screen.transform.Find("BattleUI/SafeArea/ResultOverlay/VictoryPanel").GetComponentInChildren<Button>();
                    Assert.That(button.gameObject.activeInHierarchy, Is.True);
                    var labels = button.transform.parent.GetComponentsInChildren<Component>()
                        .Where(item => item.GetType().Name == "TextMeshProUGUI")
                        .Select(item => (string)item.GetType().GetProperty("text").GetValue(item));
                    string text = string.Join(" ", labels);
                    Assert.That(text, Does.Contain($"LEVEL {id}"));
                    Assert.That(text, Does.Contain($"+{xp}"));
                    int reward = root.RunState.Progression.goldRewards.ForResult((id - 1) % 5 + 1, true);
                    button.onClick.Invoke();
                    button.onClick.Invoke();
                    var disk = new V4CardCollection(catalog, path);
                    Assert.That(disk.HighestUnlockedLevel, Is.EqualTo(id + 1));
                    Assert.That(disk.Gold, Is.EqualTo(oldGold + kills + reward));
                    Assert.That(disk.AccountTotalXP, Is.EqualTo(oldXp + xp));
                    Assert.That(root.CurrentScreen, Is.TypeOf<GameplayScreen>());
                }

                var failed = (GameplayScreen)root.CurrentScreen;
                var last = (V4PinballBoard)boardField.GetValue(failed);
                var positions = last.Monsters.Select(m => m.transform.position).ToArray();
                last.SetInventory(0, 0);
                yield return new WaitForSecondsRealtime(.45f);
                typeof(GameplayScreen).GetMethod("OpenPauseMenu", priv).Invoke(failed, null);
                Assert.That(Time.timeScale, Is.Positive);
                failed.GetComponentsInChildren<Button>().Single(button => button.name == "RestartButton").onClick.Invoke();
                yield return null;
                Assert.That(FindScreenLabel(root, "Home_Text_ChapterTitle").text, Is.EqualTo("LEVEL 21"));
                SubmitScreenButton(root, "Home_Button_Start");
                var retry = (V4PinballBoard)boardField.GetValue(root.CurrentScreen);
                Assert.That(retry.Monsters.Select(m => m.transform.position), Is.EqualTo(positions));
                root.ShowHome();
            }
            finally
            {
                Time.timeScale = 1f;
                System.IO.File.Delete(path);
            }
        }
    }
}
