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
                Assert.That(Time.timeScale, Is.Zero);
                typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", priv).Invoke(screen, new object[] { V4PegKind.Explosion });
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
                Assert.That(typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", priv)
                    .Invoke(game, new object[] { V4PegKind.Explosion }), Is.True);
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
                    .First(peg => peg.name.StartsWith("SpecialPegSlot_") && peg.Kind == V4PegKind.Explosion);
                board.HandlePegHit(marble, explosion);
                Assert.That(health - target.CurrentHealth, Is.EqualTo(8f).Within(.001f));
                Assert.That(board.Monsters[0].IsDefeated, Is.True);
                health = target.CurrentHealth;
                board.HandleMonsterHit(marble, target);
                Assert.That(health - target.CurrentHealth, Is.EqualTo(1.15f * 1.5f).Within(.001f));
                Assert.That(wallet.AccountTotalXP, Is.EqualTo(127));
                target.ApplyDamage(10000f);
                foreach (var active in board.ActiveMarbles.ToArray()) active.Marble.Settle(1f);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(wallet.AccountTotalXP, Is.EqualTo(149));
                var reloaded = new V4CardCollection(wallet.Catalog, file);
                Assert.That(reloaded.AccountTotalXP, Is.EqualTo(149));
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
        public IEnumerator V4OpeningChoiceUsesBattleOverlayAndInstallsAllFourCores()
        {
            float originalTimeScale = Time.timeScale;
            Vector2 originalGravity = Physics2D.gravity;
            int originalFrameRate = Application.targetFrameRate;
            ScreenOrientation originalOrientation = Screen.orientation;
            AsyncOperation unload = null;
            string save = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "growth-cores-" + System.Guid.NewGuid() + ".json");
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                GameRoot root = Object.FindFirstObjectByType<GameRoot>();
                var wallet = new V4CardCollection(V4CardCatalog.Load(), save);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(root, wallet);
                var startRun = typeof(GameRoot).GetMethod("StartRun", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                startRun.Invoke(root, null);
                var boardField = typeof(GameplayScreen).GetField("v4Board", BindingFlags.Instance | BindingFlags.NonPublic);
                var modalField = typeof(GameplayScreen).GetField("v4OpeningChoice", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var (name, kind) in new[]
                {
                    ("Card_Explosion", V4PegKind.Explosion), ("Card_Burn", V4PegKind.Burn),
                    ("Card_Lightning", V4PegKind.Lightning), ("Card_Charge", V4PegKind.CardCharge)
                })
                {
                    yield return null;
                    var gameplay = (GameplayScreen)root.CurrentScreen;
                    var board = (V4PinballBoard)boardField.GetValue(gameplay);
                    var document = gameplay.GetComponentInChildren<V4BattleUIController>()
                        .GetComponent<UnityEngine.UIElements.UIDocument>();
                    var tree = document.rootVisualElement;
                    var overlay = UnityEngine.UIElements.UQueryExtensions.Q(tree, "OpeningFourChoiceOverlay");
                    Assert.That(overlay, Is.Not.Null);
                    Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(tree, "v4-board-render"), Is.Not.Null);
                    Assert.That(Time.timeScale, Is.Zero);
                    Assert.That(gameplay.CanLaunchPlayerMarble, Is.False);
                    Assert.That(root.RunState.V4OpeningCore, Is.Null);
                    Assert.That(board.InstalledCoreCount, Is.Zero);
                    Assert.That(board.Monsters, Has.Count.EqualTo(2));
                    int ammo = board.Ammo;
                    yield return null;
                    Assert.That(board.Ammo, Is.EqualTo(ammo));
                    Assert.That(board.ActiveMarbles, Is.Empty);

                    var card = UnityEngine.UIElements.UQueryExtensions.Q(overlay, name);
                    var background = UnityEngine.UIElements.UQueryExtensions.Q(card, name + "_Background");
                    Assert.That(background.resolvedStyle.backgroundImage.texture, Is.Not.Null, name);
                    Vector2 origin = UnityEngine.UIElements.RuntimePanelUtils.ScreenToPanel(tree.panel, Vector2.zero);
                    Vector2 panelSize = UnityEngine.UIElements.RuntimePanelUtils.ScreenToPanel(tree.panel,
                        new Vector2(Screen.width, Screen.height)) - origin;
                    Vector2 center = card.worldBound.center - origin;
                    Vector2 mouse = new Vector2(center.x * Screen.width / panelSize.x,
                        Screen.height - center.y * Screen.height / panelSize.y);
                    object modal = modalField.GetValue(gameplay);
                    modal.GetType().GetMethod("TryClickAtScreenPosition").Invoke(modal, new object[] { mouse });
                    Assert.That(root.RunState.V4OpeningCore, Is.EqualTo(kind));
                    var peg = board.Root.GetComponentsInChildren<V4BoardPeg>().Single(candidate => candidate.name.StartsWith("SpecialPegSlot_"));
                    Assert.That(peg.Kind, Is.EqualTo(kind));
                    Assert.That(overlay.panel, Is.Null);
                    Assert.That(Time.timeScale, Is.EqualTo(originalTimeScale));

                    float deadline = Time.realtimeSinceStartup + 3f;
                    while (!gameplay.CanLaunchPlayerMarble && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.That(gameplay.CanLaunchPlayerMarble, Is.True);
                    var launch = UnityEngine.UIElements.UQueryExtensions.Q(tree, "launch-button");
                    Vector2 launchCenter = launch.worldBound.center - origin;
                    Vector2 launchMouse = new Vector2(launchCenter.x * Screen.width / panelSize.x,
                        Screen.height - launchCenter.y * Screen.height / panelSize.y);
                    Assert.That(gameplay.GetComponentInChildren<V4BattleUIController>()
                        .IsPointerOverLaunchButton(launchMouse), Is.True);
                    const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
                    typeof(GameplayScreen).GetMethod("StartCharging", privateInstance).Invoke(gameplay, null);
                    bool fullCharge = kind == V4PegKind.CardCharge;
                    if (fullCharge)
                        typeof(GameplayScreen).GetField("chargeValue", privateInstance).SetValue(gameplay, 1.35f);
                    Assert.That(board.Ammo, Is.EqualTo(ammo));
                    typeof(GameplayScreen).GetMethod("ReleaseLaunch", privateInstance).Invoke(gameplay, null);
                    Assert.That(board.Ammo, Is.EqualTo(ammo - 1));
                    Assert.That(board.ActiveMarbles.Count, Is.EqualTo(1));
                    var shot = board.ActiveMarbles[0];
                    Assert.That(shot.Marble.Body.linearVelocity.y, Is.EqualTo(fullCharge ? 35f : 12f).Within(.01f));
                    V4PegKind? activated = null;
                    board.ElementPegActivated += (element, _) => activated = element;
                    board.HandlePegHit(shot, peg);
                    if (kind == V4PegKind.CardCharge)
                        Assert.That(board.CardCharge, Is.EqualTo(1));
                    else
                        Assert.That(activated, Is.EqualTo(kind));

                    Assert.That(root.RunState.CompleteLevel(root.RunState.ActiveLevel), Is.True);
                    root.ShowGameplay(root.RunState.ActiveLevel);
                    yield return null;
                    gameplay = (GameplayScreen)root.CurrentScreen;
                    Assert.That(modalField.GetValue(gameplay), Is.Null);
                    board = (V4PinballBoard)boardField.GetValue(gameplay);
                    Assert.That(board.Root.GetComponentsInChildren<V4BoardPeg>().Single(candidate => candidate.name.StartsWith("SpecialPegSlot_")).Kind, Is.EqualTo(kind));
                    if (kind != V4PegKind.CardCharge) startRun.Invoke(root, null);
                }

                startRun.Invoke(root, null);
                var defeat = (GameplayScreen)root.CurrentScreen;
                var chooseCore = typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(chooseCore.Invoke(defeat, new object[] { V4PegKind.CardCharge }), Is.True);
                ((V4PinballBoard)boardField.GetValue(defeat)).SetInventory(0, 0);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(root.CurrentScreen, Is.SameAs(defeat));
                Assert.That(defeat.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.Result));
                var defeatRestart = defeat.GetComponentsInChildren<Button>()
                    .Single(button => button.name == "RestartButton");
                defeatRestart.onClick.Invoke();
                yield return null;
                Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                Assert.That(defeat == null, Is.True);

                Assert.That(wallet.DebugAwardGrowthXp(1684), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("TALENT_04"), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("TALENT_05"), Is.True);
                startRun.Invoke(root, null);
                var newOpening = (GameplayScreen)root.CurrentScreen;
                ClickBattle(newOpening, "CoreReroll");
                Assert.That(chooseCore.Invoke(newOpening, new object[] { V4PegKind.CardCharge }), Is.EqualTo(true));
                for (int i = 0; i < 4; i++)
                {
                    var stage = (GameplayScreen)root.CurrentScreen;
                    var stageBoard = (V4PinballBoard)boardField.GetValue(stage);
                    foreach (V4Monster monster in stageBoard.Monsters) monster.ApplyDamage(monster.CurrentHealth);
                    yield return new WaitForSecondsRealtime(.4f);
                    Assert.That(chooseCore.Invoke(stage, new object[] { V4PegKind.CardCharge }), Is.EqualTo(true));
                }
                Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(5));
                yield return null;
                var bossFight = (GameplayScreen)root.CurrentScreen;
                Assert.That(modalField.GetValue(bossFight), Is.Not.Null);
                Assert.That(bossFight.CanLaunchPlayerMarble, Is.False);
                ClickBattle(bossFight, "PreparationSlot_0");
                ClickBattle(bossFight, "PreparationType_Explosion");
                yield return null;
                bossFight = (GameplayScreen)root.CurrentScreen;
                Assert.That(modalField.GetValue(bossFight), Is.Null);
                Assert.That(root.RunState.V4OpeningCore, Is.EqualTo(V4PegKind.Explosion));
                var bossBoard = (V4PinballBoard)boardField.GetValue(bossFight);
                Assert.That(bossBoard.Monsters, Has.Count.EqualTo(3));
                foreach (V4Monster monster in bossBoard.Monsters) monster.ApplyDamage(monster.CurrentHealth);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(root.CurrentScreen, Is.SameAs(bossFight));
                Assert.That(bossFight.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.Result));
                var victoryPanel = bossFight.transform.Find("BattleUI/SafeArea/ResultOverlay/VictoryPanel");
                victoryPanel.GetComponentInChildren<Button>().onClick.Invoke();
                yield return null;
                Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                Assert.That(bossBoard.Root == null, Is.True);
            }
            finally
            {
                Scene main = SceneManager.GetSceneByName("Main");
                if (main.IsValid() && main.isLoaded)
                {
                    SceneManager.SetActiveScene(SceneManager.CreateScene("V4OpeningChoiceTestCleanup"));
                    unload = SceneManager.UnloadSceneAsync(main);
                }
                System.IO.File.Delete(save);
                Time.timeScale = originalTimeScale;
                Physics2D.gravity = originalGravity;
                Application.targetFrameRate = originalFrameRate;
                Screen.orientation = originalOrientation;
            }
            if (unload != null) yield return unload;

            static void ClickBattle(GameplayScreen screen, string name)
            {
                var tree = screen.GetComponentInChildren<V4BattleUIController>()
                    .GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
                var button = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(tree, name);
                Assert.That(button, Is.Not.Null, name);
                using var submit = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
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
                Assert.That(choose.Invoke(screen, new object[] { V4PegKind.Explosion }), Is.EqualTo(true));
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
                Assert.That(choose.Invoke(screen, new object[] { V4PegKind.Explosion }), Is.EqualTo(true));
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
        public IEnumerator ChapterHomeLayoutsFitBothPortraitTargets()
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
                    home.Setup(panel, wallet, BattleProgression.Load(), _ => false, null, null);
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
                    Assert.That(tree.panel.Pick(next.worldBound.center), Is.SameAs(next));
                    var previous = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_Button_ChapterPrevious");
                    Assert.That(previous.resolvedStyle.display, Is.EqualTo(UnityEngine.UIElements.DisplayStyle.None));
                    var artwork = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_ChapterMonsterPreview_Enemy02");
                    Assert.That(artwork.resolvedStyle.backgroundImage.texture, Is.Not.Null);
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

        [UnityTest]
        public IEnumerator ChapterPreviewAndAllTwentyFiveBattlesUnlockInOrder()
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            float originalTimeScale = Time.timeScale;
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chapters-" + System.Guid.NewGuid());
            string save = System.IO.Path.Combine(folder, "collection.json");
            var catalog = V4CardCatalog.Load();
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                var root = Object.FindFirstObjectByType<GameRoot>();
                var wallet = new V4CardCollection(catalog, save);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, wallet);
                root.ShowHome();
                yield return null;

                var chapters = BattleProgression.Chapters;
                var home = (HomeScreenController)root.CurrentScreen;
                var tree = home.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
                var q = typeof(HomeScreenController).GetMethod("SwitchChapter", priv);
                var start = typeof(GameRoot).GetMethod("TryStartChapter", priv);
                var choose = typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", priv);
                var boardField = typeof(GameplayScreen).GetField("v4Board", priv);
                var arrows = new[] { "Home_Button_ChapterPrevious", "Home_Button_ChapterNext" };
                for (int i = 0; i < chapters.Count; i++)
                {
                    Assert.That(FindScreenLabel(root, "Home_Text_ChapterTitle").text, Is.EqualTo(chapters[i].displayNumber));
                    Assert.That(FindScreenLabel(root, "HomeChapterName").text, Is.EqualTo(chapters[i].chapterName));
                    var preview = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_ChapterMonsterPreview_Enemy01");
                    Assert.That(preview.style.backgroundImage.value.texture,
                        Is.SameAs(Resources.Load<Texture2D>(chapters[i].previewMonsterIcons[0])));
                    var banner = UnityEngine.UIElements.UQueryExtensions.Q(tree, "Home_HeroCastleBanner");
                    Assert.That(ColorUtility.TryParseHtmlString(chapters[i].previewTint, out Color previewTint), Is.True);
                    Assert.That(banner.style.unityBackgroundImageTintColor.value, Is.EqualTo(previewTint));
                    for (int a = 0; a < 2; a++)
                    {
                        var arrow = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(tree, arrows[a]);
                        bool visible = a == 0 ? i > 0 : i < chapters.Count - 1;
                        Assert.That(arrow.focusable, Is.EqualTo(visible));
                        Assert.That(arrow.enabledSelf, Is.EqualTo(visible));
                        if (!visible) Assert.That(arrow.pickingMode, Is.EqualTo(UnityEngine.UIElements.PickingMode.Ignore));
                    }
                    Assert.That(chapters[i].IsUnlocked(wallet), Is.EqualTo(i == 0));
                    if (i > 0) Assert.That(start.Invoke(root, new object[] { chapters[i] }), Is.EqualTo(false));
                    q.Invoke(home, new object[] { 1 });
                }
                Assert.That(FindScreenLabel(root, "Home_Text_ChapterTitle").text, Is.EqualTo(chapters[4].displayNumber));
                for (int i = 3; i >= 0; i--)
                {
                    q.Invoke(home, new object[] { -1 });
                    Assert.That(FindScreenLabel(root, "Home_Text_ChapterTitle").text, Is.EqualTo(chapters[i].displayNumber));
                }
                q.Invoke(home, new object[] { -1 });
                Assert.That(FindScreenLabel(root, "Home_Text_ChapterTitle").text, Is.EqualTo(chapters[0].displayNumber));

                for (int chapterIndex = 0; chapterIndex < chapters.Count; chapterIndex++)
                {
                    Assert.That(start.Invoke(root, new object[] { chapters[chapterIndex] }), Is.EqualTo(true));
                    var gameplay = (GameplayScreen)root.CurrentScreen;
                    Assert.That(choose.Invoke(gameplay, new object[] { V4PegKind.CardCharge }), Is.EqualTo(true));
                    for (int stage = 1; stage <= 5; stage++)
                    {
                        var board = (V4PinballBoard)boardField.GetValue(gameplay);
                        Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(stage));
                        Assert.That(board.InstalledCoreCount, Is.EqualTo(stage));
                        Assert.That(board.Monsters.All(monster => monster.ChapterDefinition != null), Is.True);
                        var roster = board.Monsters.Select(monster => monster.ChapterDefinition).ToArray();
                        var encounter = chapters[chapterIndex].stages[stage - 1];
                        Assert.That(roster.Count(monster => monster.kind == BattleLevelType.Normal),
                            Is.InRange(encounter.normalMin, encounter.normalMax));
                        Assert.That(roster.Count(monster => monster.kind == BattleLevelType.Elite),
                            Is.InRange(encounter.eliteMin, encounter.eliteMax));
                        if (!string.IsNullOrEmpty(encounter.bossId))
                            Assert.That(roster.Single(monster => monster.kind == BattleLevelType.Boss).id,
                                Is.EqualTo(chapterIndex == 4 && stage < 5 ? chapters[stage - 1].bossId : chapters[chapterIndex].bossId));
                        if (chapterIndex + 1 < chapters.Count)
                            Assert.That(chapters[chapterIndex + 1].IsUnlocked(wallet), Is.False);
                        foreach (var monster in board.Monsters) monster.ApplyDamage(10000);
                        float finish = Time.realtimeSinceStartup + 3f;
                        while (gameplay.CurrentTurn != GameplayScreen.CombatTurn.Result && Time.realtimeSinceStartup < finish)
                            yield return null;
                        Assert.That(gameplay.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.Result));
                        if (stage < 5)
                        {
                            Assert.That(choose.Invoke(gameplay, new object[] { V4PegKind.CardCharge }), Is.EqualTo(true));
                            gameplay = (GameplayScreen)root.CurrentScreen;
                        }
                        else
                        {
                            var disk = new V4CardCollection(catalog, save);
                            Assert.That(disk.HasClearedTerritory(chapters[chapterIndex].territoryId), Is.True);
                            Assert.That(disk.IsEndlessUnlocked, Is.EqualTo(chapterIndex == 4));
                            if (chapterIndex + 1 < chapters.Count)
                                Assert.That(chapters[chapterIndex + 1].IsUnlocked(disk), Is.True);
                            var panel = gameplay.transform.Find("BattleUI/SafeArea/ResultOverlay/VictoryPanel");
                            panel.GetComponentInChildren<Button>().onClick.Invoke();
                            yield return null;
                            Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                            Assert.That(FindScreenLabel(root, "HomeNotice").text,
                                Does.Contain(chapterIndex == 4 ? "无尽模式已解锁" : chapters[chapterIndex + 1].chapterName));
                        }
                    }
                }
            }
            finally
            {
                Time.timeScale = originalTimeScale;
                if (System.IO.File.Exists(save)) System.IO.File.Delete(save);
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, false);
            }
        }

        [UnityTest]
        public IEnumerator MainSceneProgressesThroughAllFiveBattlesAndReturnsHome()
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            float previousTimeScale = Time.timeScale;
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "v4-linear-" + System.Guid.NewGuid());
            string save = System.IO.Path.Combine(folder, "collection.json");
            AsyncOperation unload = null;
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                GameRoot root = Object.FindFirstObjectByType<GameRoot>();
                Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                Assert.That(Object.FindObjectsByType<GameRoot>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
                var catalog = V4CardCatalog.Load();
                var wallet = new V4CardCollection(catalog, save);
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, wallet);
                SubmitScreenButton(root, "Home_Button_Start");
                var opening = (GameplayScreen)root.CurrentScreen;
                Assert.That(Time.timeScale, Is.Zero);
                var choose = typeof(GameplayScreen).GetMethod("ChooseV4OpeningCore", priv);
                Assert.That(choose.Invoke(opening, new object[] { V4PegKind.Lightning }), Is.EqualTo(true));
                Assert.That(choose.Invoke(opening, new object[] { V4PegKind.Lightning }), Is.EqualTo(false));
                var card = catalog.cards.First(entry => entry.defaultUnlocked);
                Assert.That(root.RunState.V4Cards.Choose(card), Is.True);
                var boardField = typeof(GameplayScreen).GetField("v4Board", priv);
                var fire = typeof(GameplayScreen).GetMethod("FireV4", priv);
                int previousAmmo = V4PinballSettings.DefaultStartingAmmo;
                int[] expectedMonsters = { 2, 2, 3, 3, 3 };
                var choices = new[] { V4PegKind.Lightning, V4PegKind.Lightning, V4PegKind.Explosion, V4PegKind.Burn, V4PegKind.CardCharge };
                var installed = new Dictionary<string, (V4PegKind kind, Vector3 position)>();
                var modalField = typeof(GameplayScreen).GetField("v4OpeningChoice", priv);

                var addCharge = typeof(V4PinballBoard).GetMethod("AddCardChargeUnits", priv);
                var offersField = typeof(GameplayScreen).GetField("v4CardOffers", priv);
                var pickReward = typeof(GameplayScreen).GetMethod("ChooseV4Card", priv);
                var claimed = new List<V4ShopCard>();
                float[] chargeAtEntry = { 0f, 1.25f, 3.25f, .75f, .75f };
                int[] victoryGold = { 15, 20, 25, 30, 60 };
                int expectedWallet = 0;
                foreach (string id in new[] { "CARD_05", "CARD_09" })
                {
                    var purchased = catalog.cards.First(entry => entry.id == id);
                    Assert.That(wallet.Credit(purchased.price), Is.True);
                    Assert.That(wallet.TryPurchase(purchased, out _), Is.True);
                }

                for (int number = 1; number <= 5; number++)
                {
                    var gameplay = (GameplayScreen)root.CurrentScreen;
                    var board = (V4PinballBoard)boardField.GetValue(gameplay);
                    Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(number));
                    Assert.That(board.Monsters, Has.Count.EqualTo(expectedMonsters[number - 1]));
                    Assert.That(root.RunState.ActiveLevel.Type,
                        Is.EqualTo(number == 5 ? BattleLevelType.Boss : number == 3 ? BattleLevelType.Elite : BattleLevelType.Normal));
                    Assert.That(root.RunState.V4OpeningCore, Is.EqualTo(V4PegKind.Lightning));
                    Assert.That(board.InstalledCoreCount, Is.EqualTo(number));
                    var cores = board.Root.GetComponentsInChildren<V4BoardPeg>()
                        .Where(peg => peg.name.StartsWith("SpecialPegSlot_")).ToArray();
                    Assert.That(cores.Select(peg => peg.Kind), Is.EquivalentTo(choices.Take(number)));
                    foreach (var peg in cores)
                    {
                        float designY = 543f - peg.transform.position.y * 954f / board.PlayfieldBounds.size.y;
                        Assert.That(designY, Is.GreaterThanOrEqualTo(210f), peg.name);
                        if (installed.TryGetValue(peg.name, out var savedCore))
                        {
                            Assert.That(peg.Kind, Is.EqualTo(savedCore.kind));
                            Assert.That(peg.transform.position, Is.EqualTo(savedCore.position));
                        }
                        else installed.Add(peg.name, (peg.Kind, peg.transform.position));
                    }
                    Assert.That(installed.Count, Is.EqualTo(number));
                    Assert.That(board.Root.Find("SpecialPeg_Explosion"), Is.Null);
                    Assert.That(board.Root.Find("SpecialPeg_Lightning"), Is.Null);
                    Assert.That(board.Root.Find("SpecialPeg_Burn"), Is.Null);
                    Assert.That(root.RunState.V4Cards.Rank(card.id), Is.EqualTo(1));
                    Assert.That(board.Ammo, Is.EqualTo(previousAmmo));
                    Assert.That(board.CardCharge, Is.EqualTo(chargeAtEntry[number - 1]));
                    foreach (var reward in claimed) Assert.That(root.RunState.V4Cards.Rank(reward.id), Is.Positive);
                    var ui = gameplay.GetComponentInChildren<V4BattleUIController>()
                        .GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
                    var chargeLabel = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(ui, "card-charge-text");
                    Assert.That(chargeLabel.text, Is.EqualTo(
                        chargeAtEntry[number - 1].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "/6"));
                    for (int position = 1; position <= 5; position++)
                    {
                        var marker = UnityEngine.UIElements.UQueryExtensions.Q(ui, $"level-progress-{position}");
                        Assert.That(marker.ClassListContains("level-progress-current"), Is.EqualTo(position == number));
                        Assert.That(marker.ClassListContains("level-progress-complete"), Is.EqualTo(position < number));
                        Assert.That(marker.ClassListContains("attack-countdown-sword"), Is.EqualTo(position == 5));
                    }

                    float deadline = Time.realtimeSinceStartup + 2f;
                    while (!gameplay.CanLaunchPlayerMarble && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(gameplay.CanLaunchPlayerMarble, Is.True);
                    fire.Invoke(gameplay, new object[] { 0f });
                    previousAmmo--;
                    Assert.That(board.Ammo, Is.EqualTo(previousAmmo));
                    Assert.That(board.CardCharge, Is.EqualTo(chargeAtEntry[number - 1]));
                    foreach (var reward in claimed) Assert.That(root.RunState.V4Cards.Rank(reward.id), Is.Positive);
                    var ball = board.ActiveMarbles[0];
                    if (number == 1)
                    {
                        board.HandlePegHit(ball, board.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>());
                        expectedWallet += board.Gold;
                        Assert.That(wallet.Gold, Is.EqualTo(expectedWallet));
                        var vortex = board.Root.Find("MarbleRecycleVortex").GetComponent<V4BoardPeg>();
                        board.HandlePegHit(ball, vortex);
                        Assert.That(ball.IsVortexRecycling, Is.True);
                    }
                    if (number == 2)
                    {
                        var hits = new List<int>();
                        board.ElementPegActivated += (kind, count) =>
                        {
                            if (kind == V4PegKind.Lightning) hits.Add(count);
                        };
                        foreach (var peg in cores) board.HandlePegHit(ball, peg);
                        Assert.That(hits, Has.Count.EqualTo(2));
                        Assert.That(hits.All(count => count > 0), Is.True);
                    }
                    if (number <= 3)
                    {
                        long units = number == 1 ? 29L : number == 2 ? 32L : 38L;
                        addCharge.Invoke(board, new object[] { units });
                    }
                    if (number == 4)
                    {
                        var extra = catalog.cards.First(entry => entry.id == "CARD_31");
                        Assert.That(wallet.Credit(extra.price), Is.True);
                        Assert.That(wallet.TryPurchase(extra, out _), Is.True);
                        Assert.That(root.RunState.V4Cards.Choose(extra), Is.True);
                    }
                    if (number == 5)
                    {
                        Assert.That(root.RunState.V4Cards.ExtraChoicePending, Is.True);
                        Assert.That(claimed, Has.Count.EqualTo(4));
                        addCharge.Invoke(board, new object[] { 44L });
                        yield return null;
                        yield return null;
                        Assert.That(offersField.GetValue(gameplay), Is.Null);
                        Assert.That(Time.timeScale, Is.EqualTo(previousTimeScale));
                        Assert.That(board.HasPendingCardReward, Is.True);
                        Assert.That(board.ActiveMarbles.Count, Is.Positive);
                    }
                    foreach (var monster in board.Monsters)
                    {
                        monster.ApplyDamage(monster.CurrentHealth);
                        monster.ApplyDamage(99f);
                    }
                    int killGold = number == 5 ? 24 : number == 3 ? 9 : expectedMonsters[number - 1] * 2;
                    expectedWallet += killGold;
                    Assert.That(wallet.Gold, Is.EqualTo(expectedWallet), $"LV{number} immediately credited {killGold} kill gold.");
                    if (number == 1)
                    {
                        while (ball.IsVortexRecycling) yield return null;
                        Assert.That(root.CurrentScreen, Is.SameAs(gameplay));
                        Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(1));
                    }
                    if (number == 5)
                    {
                        ball.Marble.Body.position = new Vector2(0f, -6f);
                        ball.Marble.Body.linearVelocity = Vector2.down * 12f;
                        for (int tick = 0; tick < 90 && !board.IsBoardResolved; tick++)
                            yield return new WaitForFixedUpdate();
                        Assert.That(board.IsBoardResolved, Is.True);
                    }
                    else board.RecycleMarble(ball);
                    yield return new WaitForSecondsRealtime(.38f);
                    expectedWallet += victoryGold[number - 1];
                    Assert.That(wallet.Gold, Is.EqualTo(expectedWallet), $"LV{number} paid {victoryGold[number - 1]} settlement gold.");
                    Assert.That(board.Gold, Is.EqualTo(expectedWallet), "The run total matches the permanent wallet.");
                    TestContext.WriteLine($"[GoldAudit] LV{number} win kills={killGold} victory={victoryGold[number - 1]} run={expectedWallet}");

                    if (number != 4)
                    {
                        Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(number));
                        Assert.That(modalField.GetValue(gameplay), Is.Null);
                        Assert.That(Time.timeScale, Is.Zero);
                        for (int rewardIndex = 0; rewardIndex < (number >= 3 ? 2 : 1); rewardIndex++)
                        {
                            var offers = (V4ShopCard[])offersField.GetValue(gameplay);
                            Assert.That(offers, Has.Length.EqualTo(number == 5 && rewardIndex == 0 ? 4 : 3));
                            Assert.That(offers.Select(offer => offer.id).Distinct().Count(), Is.EqualTo(offers.Length));
                            var reward = offers.First(offer => offer.id != card.id);
                            pickReward.Invoke(gameplay, new object[] { reward });
                            if (reward.id == "CARD_26") previousAmmo = Mathf.Min(8, previousAmmo + Mathf.RoundToInt(reward.amount));
                            Assert.That(board.Ammo, Is.EqualTo(previousAmmo));
                            pickReward.Invoke(gameplay, new object[] { reward });
                            claimed.Add(reward);
                            Assert.That(Time.timeScale, Is.Zero, "Rewards and the core prompt share a single pause.");
                            yield return null;
                            yield return null;
                        }
                        Assert.That(board.CardCharge, Is.EqualTo(number < 4 ? chargeAtEntry[number] : 0f));
                        Assert.That(offersField.GetValue(gameplay), Is.Null);
                    }

                    if (number < 5)
                    {
                        Assert.That(root.CurrentScreen, Is.SameAs(gameplay));
                        Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(number));
                        Assert.That(modalField.GetValue(gameplay), Is.Not.Null);
                        var goldSummary = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(ui, "BattleGoldSummary");
                        Assert.That(goldSummary.text, Does.Contain($"胜利奖励 +{victoryGold[number - 1]}"));
                        Assert.That(goldSummary.text, Does.Contain($"钱包 {expectedWallet}"));
                        Assert.That(Time.timeScale, Is.Zero);
                        Assert.That(gameplay.CanLaunchPlayerMarble, Is.False);
                        Assert.That(root.RunState.CompleteLevel(root.RunState.ActiveLevel), Is.False);
                        if (number == 4)
                        {
                            int settledGold = wallet.Gold;
                            yield return SceneManager.LoadSceneAsync("Main");
                            yield return null;
                            root = Object.FindFirstObjectByType<GameRoot>();
                            wallet = new V4CardCollection(catalog, save);
                            typeof(GameRoot).GetField("<CardCollection>k__BackingField", priv).SetValue(root, wallet);
                            SubmitScreenButton(root, "Home_Button_Start");
                            gameplay = (GameplayScreen)root.CurrentScreen;
                            var resumed = (V4PinballBoard)boardField.GetValue(gameplay);
                            Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(4));
                            Assert.That(wallet.Gold, Is.EqualTo(settledGold));
                            Assert.That(resumed.InstalledCoreCount, Is.EqualTo(4));
                            Assert.That(resumed.Ammo, Is.EqualTo(previousAmmo));
                            Assert.That(resumed.CardCharge, Is.EqualTo(.75f));
                            Assert.That(root.RunState.V4Cards.ExtraChoicePending, Is.True);
                            Assert.That(root.RunState.V4Cards.Rank(card.id), Is.EqualTo(1));
                            Assert.That(modalField.GetValue(gameplay), Is.Not.Null);
                        }
                        Assert.That(choose.Invoke(gameplay, new object[] { choices[number] }), Is.EqualTo(true));
                        Assert.That(choose.Invoke(gameplay, new object[] { choices[number] }), Is.EqualTo(false));
                        Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(number + 1));
                        previousAmmo = Mathf.Min(8, 6 + Mathf.Min(previousAmmo, 2));
                        yield return null;
                        Assert.That(board.Root == null, Is.True);
                    }
                    else
                    {
                        Assert.That(root.CurrentScreen, Is.SameAs(gameplay));
                        Assert.That(gameplay.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.Result));
                        Assert.That(root.RunState.ActiveLevel, Is.Null);
                        Assert.That(modalField.GetValue(gameplay), Is.Null);
                        Assert.That(root.RunState.CompletedLevels, Is.EqualTo(5));
                        var restored = new V4CardCollection(catalog, save);
                        Assert.That(restored.HasClearedTerritory(root.RunState.Progression.territoryId), Is.True);
                        Assert.That(restored.Gold, Is.GreaterThan(0));
                        Assert.That(restored.Gold, Is.EqualTo(wallet.Gold));
                        gameplay.transform.Find("BattleUI/SafeArea/ResultOverlay/VictoryPanel")
                            .GetComponentInChildren<Button>().onClick.Invoke();
                        yield return null;
                        Assert.That(root.CurrentScreen, Is.TypeOf<HomeScreenController>());
                        yield return null;
                        SubmitScreenButton(root, "Home_Button_CardShop");
                        yield return null;
                        var shop = (V4CardShopScreen)root.CurrentScreen;
                        var purchase = catalog.cards.First(entry => entry.id == "CARD_28");
                        typeof(V4CardShopScreen).GetMethod("Open", priv).Invoke(shop, new object[] { purchase });
                        yield return null;
                        SubmitScreenButton(root, "ShopBuy");
                        Assert.That(wallet.Gold, Is.EqualTo(expectedWallet - purchase.price));
                        Assert.That(new V4CardCollection(catalog, save).IsUnlocked(purchase), Is.True);
                        SubmitScreenButton(root, "ShopCloseDetails");
                        yield return null;
                        SubmitScreenButton(root, "Shop_BackButton");
                        yield return null;
                        SubmitScreenButton(root, "Home_Button_Start");
                        var restarted = (GameplayScreen)root.CurrentScreen;
                        var restartedBoard = (V4PinballBoard)boardField.GetValue(restarted);
                        Assert.That(restartedBoard.InstalledCoreCount, Is.Zero);
                        Assert.That(restartedBoard.CardCharge, Is.Zero);
                        Assert.That(root.RunState.ActiveLevel.Number, Is.EqualTo(1));
                        Assert.That(modalField.GetValue(restarted), Is.Not.Null);
                        Assert.That(board.Root == null, Is.True);
                    }
                }
            }
            finally
            {
                Time.timeScale = previousTimeScale;
                Scene main = SceneManager.GetSceneByName("Main");
                if (main.IsValid() && main.isLoaded)
                {
                    SceneManager.SetActiveScene(SceneManager.CreateScene("V4LinearTestCleanup"));
                    unload = SceneManager.UnloadSceneAsync(main);
                }
                if (System.IO.File.Exists(save)) System.IO.File.Delete(save);
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder);
            }
            if (unload != null) yield return unload;
        }

    }
}
