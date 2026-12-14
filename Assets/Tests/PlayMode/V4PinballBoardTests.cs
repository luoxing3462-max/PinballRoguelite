using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace PinballRoguelite.Tests
{
    public sealed class V4PinballBoardTests
    {
        private static void AssertNativeSpriteSize(V4PinballBoard board, SpriteRenderer renderer, Vector2 pixels)
        {
            Assert.That(renderer.sprite.rect.size, Is.EqualTo(pixels), renderer.sprite.name);
            float pixelsPerWorldUnit = 954f / board.PlayfieldBounds.size.y;
            Vector3 scale = renderer.transform.lossyScale * pixelsPerWorldUnit / renderer.sprite.pixelsPerUnit;
            Assert.That(scale.x, Is.EqualTo(1f).Within(.001f), renderer.sprite.name);
            Assert.That(scale.y, Is.EqualTo(1f).Within(.001f), renderer.sprite.name);
        }

        private static HashSet<Vector3> AssertRecycleVortexLayout(V4PinballBoard board)
        {
            HashSet<Vector3> occupied = new HashSet<Vector3>();
            HashSet<Vector3> hiddenNormalPegs = new HashSet<Vector3>();
            float minimumSpacing = 105f * board.PlayfieldBounds.size.y / 954f;
            foreach (V4BoardPeg peg in board.Root.GetComponentsInChildren<V4BoardPeg>(true))
            {
                if (peg.Kind == V4PegKind.Normal && !peg.gameObject.activeSelf)
                    hiddenNormalPegs.Add(peg.transform.position);
                if (peg.Kind != V4PegKind.Recycle || !peg.gameObject.activeSelf) continue;
                foreach (Vector3 other in occupied)
                    Assert.That(Vector3.Distance(other, peg.transform.position), Is.GreaterThan(minimumSpacing));
                Assert.That(occupied.Add(peg.transform.position), Is.True);
            }
            Assert.That(occupied.Count, Is.InRange(1, 3));
            foreach (V4Monster monster in board.Monsters)
                hiddenNormalPegs.Remove(monster.transform.position);
            Assert.That(hiddenNormalPegs.SetEquals(occupied), Is.True);
            return occupied;
        }

        [UnityTest]
        public IEnumerator ElementContactSelectsNearestMonster(
            [Values(V4PegKind.Lightning, V4PegKind.Burn)] V4PegKind kind)
        {
            var board = new V4PinballBoard(new V4PinballSettings { normalPegsOnly = false }, null, 138);
            board.Build(null, false, 4);
            try
            {
                var peg = board.Root.Find("SpecialPeg_" + kind);
                Vector2 center = new Vector2(0f, 4.4f);
                peg.position = center;
                var nearest = board.Monsters[0];
                var second = board.Monsters[1];
                var third = board.Monsters[2];
                nearest.transform.position = center + Vector2.left;
                second.transform.position = center + Vector2.right * 1.3f;
                third.transform.position = center + Vector2.right * 2.6f;
                var order = new List<V4Monster>();
                board.MonsterDamaged += (target, _) => order.Add(target);

                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, .5f, out var marble), Is.True);
                for (int tick = 0; tick < 180 && !marble.HasExitedLauncher; tick++)
                    yield return new WaitForFixedUpdate();
                Assert.That(marble.HasExitedLauncher, Is.True);
                marble.Marble.Body.position = center + Vector2.up * .85f;
                marble.Marble.Body.linearVelocity = Vector2.down * 5f;
                for (int tick = 0; tick < 12 && order.Count == 0; tick++)
                    yield return new WaitForFixedUpdate();

                if (kind == V4PegKind.Lightning)
                {
                    Assert.That(order, Is.EqualTo(new[] { nearest, second, third }));
                    foreach (var monster in order)
                        Assert.That(monster.CurrentHealth, Is.EqualTo(monster.MaximumHealth - 6));
                    Assert.That(board.Root.GetComponentsInChildren<LineRenderer>(), Has.Length.EqualTo(3));
                }
                else
                {
                    Assert.That(order, Is.EqualTo(new[] { nearest }));
                    Assert.That(nearest.CurrentHealth, Is.EqualTo(nearest.MaximumHealth - 3));
                    Assert.That(nearest.IsBurning, Is.True);
                    Assert.That(nearest.transform.Find("V4BurnEffect"), Is.Not.Null);
                    var prefab = Resources.Load<GameObject>("Gameplay/V4BurnEffect");
                    Assert.That(prefab.GetComponent<UnityEngine.VFX.VisualEffect>().visualEffectAsset, Is.Not.Null);
                }
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ElementPegsResolveImmediatelyAndDeduplicatePhysicalContacts()
        {
            var settings = ForceSplitMultiplier(2);
            settings.encounter.baseHealth += 20f;
            var board = new V4PinballBoard(settings, null, 137);
            board.Build(null, false, 4);
            try
            {
                var explosion = board.Root.Find("SpecialPeg_Explosion").GetComponent<V4BoardPeg>();
                var lightning = board.Root.Find("SpecialPeg_Lightning").GetComponent<V4BoardPeg>();
                var burn = board.Root.Find("SpecialPeg_Burn").GetComponent<V4BoardPeg>();
                Vector2 center = new Vector2(0f, 4.4f);
                explosion.transform.position = center;
                lightning.transform.position = center;
                burn.transform.position = center;

                var a = board.Monsters[0];
                var b = board.Monsters[1];
                var c = board.Monsters[2];
                a.transform.position = center + Vector2.left * 1.2f;
                b.transform.position = center + Vector2.right * 1.4f;
                c.transform.position = center + Vector2.right * 3.1f;

                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, .5f, out var first), Is.True);
                for (int i = 0; i < 180 && !first.HasExitedLauncher; i++)
                    yield return new WaitForFixedUpdate();
                Assert.That(first.HasExitedLauncher, Is.True);
                board.HandlePegHit(first, board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>());
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(2));
                var second = board.ActiveMarbles[1];
                Color marbleColor = first.GetComponentInChildren<SpriteRenderer>().color;
                var firstBody = first.Marble.Body;
                var secondBody = second.Marble.Body;
                int explosions = 0;
                int directHits = 0;
                board.ElementPegActivated += (kind, hits) =>
                {
                    if (kind != V4PegKind.Explosion) return;
                    Assert.That(hits, Is.EqualTo(3));
                    explosions++;
                };
                board.MonsterContact += _ => directHits++;

                // Only the explosion pole is physically present at this test location.
                lightning.transform.position = new Vector2(3f, .7f);
                burn.transform.position = new Vector2(-3f, .7f);
                firstBody.position = center + new Vector2(-.28f, .77f);
                secondBody.position = center + new Vector2(.28f, .77f);
                firstBody.linearVelocity = secondBody.linearVelocity = Vector2.down * 4f;
                firstBody.constraints = secondBody.constraints = RigidbodyConstraints2D.FreezePositionX;
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();

                Assert.That(explosions, Is.EqualTo(2));
                Assert.That(a.CurrentHealth, Is.EqualTo(a.MaximumHealth - 16));
                Assert.That(b.CurrentHealth, Is.EqualTo(b.MaximumHealth - 16));
                Assert.That(c.CurrentHealth, Is.EqualTo(c.MaximumHealth - 16));
                Assert.That(first.GetComponentInChildren<SpriteRenderer>().color, Is.EqualTo(marbleColor));
                Assert.That(directHits, Is.Zero);
                firstBody.position = center + new Vector2(-.28f, 1f);
                firstBody.linearVelocity = Vector2.zero;
                secondBody.simulated = false;
                yield return new WaitForFixedUpdate();
                firstBody.linearVelocity = Vector2.down * 4f;
                for (int i = 0; i < 18 && explosions < 3; i++) yield return new WaitForFixedUpdate();
                Assert.That(explosions, Is.EqualTo(3), "Leaving and re-entering must trigger again.");
                foreach (var enemy in board.Monsters)
                    Assert.That(enemy.CurrentHealth, Is.EqualTo(enemy.MaximumHealth - 24));
                firstBody.simulated = false;

                lightning.transform.position = center;
                float healthA = a.CurrentHealth, healthB = b.CurrentHealth, healthC = c.CurrentHealth;
                board.HandlePegHit(first, lightning);
                Assert.That(a.CurrentHealth, Is.EqualTo(Mathf.Max(0, healthA - 6)));
                Assert.That(b.CurrentHealth, Is.EqualTo(Mathf.Max(0, healthB - 6)));
                Assert.That(c.CurrentHealth, Is.EqualTo(healthC - 6));
                Assert.That(directHits, Is.Zero);

                // Burn the surviving distant target. Refresh before the first tick.
                burn.transform.position = c.transform.position;
                healthC = c.CurrentHealth;
                board.HandlePegHit(first, burn);
                Assert.That(c.CurrentHealth, Is.EqualTo(healthC - 3));
                yield return new WaitForSeconds(.55f);
                board.HandlePegHit(first, burn);
                Assert.That(c.CurrentHealth, Is.EqualTo(healthC - 6));
                yield return new WaitForSeconds(.55f);
                Assert.That(c.CurrentHealth, Is.EqualTo(healthC - 6));
                yield return new WaitForSeconds(.55f);
                Assert.That(c.CurrentHealth, Is.EqualTo(healthC - 8));
                Assert.That(c.IsBurning, Is.True);
                var flame = c.transform.Find("V4BurnEffect");
                Assert.That(flame.gameObject.activeSelf, Is.True);
                board.HandleMonsterHit(first, c);
                Assert.That(c.CurrentHealth, Is.EqualTo(healthC - 9));
                Assert.That(directHits, Is.EqualTo(1));

                int victories = 0;
                board.AllRequiredMonstersDefeated += () => victories++;
                if (!a.IsDefeated) a.ApplyDamage(a.CurrentHealth);
                if (!b.IsDefeated) b.ApplyDamage(b.CurrentHealth);
                c.ApplyDamage(c.CurrentHealth - 3);
                board.HandlePegHit(first, burn);
                Assert.That(victories, Is.EqualTo(1));
                Assert.That(c.IsBurning, Is.False);
                Assert.That(flame.gameObject.activeSelf, Is.False);
                Assert.That(board.IsBoardResolved, Is.False);
                board.RecycleMarble(first);
                board.RecycleMarble(second);
                Assert.That(board.IsBoardResolved, Is.True);
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator RecycleVorticesVaryInCountAndKeepSeparateSlotsAcrossRefreshes()
        {
            var board = new V4PinballBoard(new V4PinballSettings(), null, 231);
            board.Build(null, false);
            try
            {
                HashSet<int> counts = new HashSet<int>();
                HashSet<Vector3> previous = AssertRecycleVortexLayout(board);
                counts.Add(previous.Count);
                yield return new WaitWhile(() => board.IsRecycleVortexTransitioning);
                for (int round = 0; round < 15 && counts.Count < 3; round++)
                {
                    board.RelocateRecycleVortex();
                    Assert.That(AssertRecycleVortexLayout(board).SetEquals(previous), Is.True);
                    yield return new WaitWhile(() => board.IsRecycleVortexTransitioning);
                    HashSet<Vector3> current = AssertRecycleVortexLayout(board);
                    Assert.That(current.Overlaps(previous), Is.False);
                    counts.Add(current.Count);
                    previous = current;
                }
                Assert.That(counts, Is.EquivalentTo(new[] { 1, 2, 3 }));
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator V4EncountersSpawnAtLegalPositionsAndScaleHealthByBattleLevel()
        {
            int[] counts = { 2, 2, 3, 3, 3 };
            int[] baseHealth = { 11, 16, 23, 31, 41 };
            int[,] normalHealth = { {11,13,10}, {16,19,14}, {23,28,21}, {31,37,28}, {41,49,37} };
            var settings = new V4PinballSettings();
            var encounter = settings.encounter;

            for (int level = 1; level <= 5; level++)
            {
                bool bossLevel = level == 5;
                Assert.That(encounter.GetBaseHealth(level), Is.EqualTo(baseHealth[level - 1]));
                for (int seed = 101; seed < 107; seed++)
                {
                    var board = new V4PinballBoard(settings, null, seed);
                    board.Build(null, bossLevel, level);
                    try
                    {
                        Assert.That(board.Monsters, Has.Count.EqualTo(counts[level - 1]));
                        Assert.That(board.Root.Find("SplitFixed_Left"), Is.Not.Null);
                        int roundSplits = 0;
                        foreach (var peg in board.Root.GetComponentsInChildren<V4BoardPeg>())
                            if (peg.IsRoundSplit) roundSplits++;
                        Assert.That(roundSplits, Is.InRange(2, 4), $"LV{level}, seed {seed}");
                        if (bossLevel)
                        {
                            Assert.That(board.Monsters[0].name, Is.EqualTo("V4Monster_Boss"));
                            Assert.That(board.Monsters[0].transform.localScale.x, Is.EqualTo(4f));
                        }
                        for (int index = 0; index < board.Monsters.Count; index++)
                        {
                            V4Monster monster = board.Monsters[index];
                            int appearance = monster.name.Contains("Slime") ? 1 : monster.name.Contains("Ghost") ? 2 : 0;
                            int expectedHp = bossLevel && index == 0 ? 185 : normalHealth[level - 1, appearance];
                            Assert.That(monster.MaximumHealth, Is.EqualTo(expectedHp));
                            Assert.That(System.Array.Exists(board.Root.GetComponentsInChildren<V4BoardPeg>(true),
                                peg => peg.Kind == V4PegKind.Normal && !peg.gameObject.activeSelf &&
                                       peg.transform.position == monster.transform.position), Is.True,
                                "Each monster must replace a normal peg at its exact center.");
                            var collider = monster.GetComponent<CircleCollider2D>();
                            Assert.That(collider.enabled && !collider.isTrigger, Is.True);
                            float radius = collider.radius * monster.transform.localScale.x;
                            float unit = board.PlayfieldBounds.size.y / 954f;
                            float x = 379.5f + monster.transform.position.x / unit;
                            float y = 543f - monster.transform.position.y / unit;
                            Assert.That(x - radius / unit, Is.GreaterThan(27f));
                            Assert.That(x + radius / unit, Is.LessThan(667f));
                            bool isBoss = bossLevel && index == 0;
                            Assert.That(y + radius / unit, Is.LessThan(isBoss ? 980f : 940f));
                            var slash = board.Root.Find("RotatingSlashPeg").GetComponent<CapsuleCollider2D>();
                            float sweepRadius = Mathf.Abs(slash.offset.x) + slash.size.x * .5f;
                            Assert.That(Vector2.Distance(monster.transform.position, slash.transform.position),
                                Is.GreaterThan(radius + sweepRadius));
                            foreach (V4BoardPeg peg in board.Root.GetComponentsInChildren<V4BoardPeg>())
                            {
                                float pegRadius = peg.Kind == V4PegKind.Normal ? 12f * unit : Bumper2D.Radius;
                                Assert.That(Vector2.Distance(peg.transform.position, monster.transform.position),
                                    Is.GreaterThan(radius + pegRadius), peg.name);
                            }
                            for (int other = index + 1; other < board.Monsters.Count; other++)
                            {
                                V4Monster neighbor = board.Monsters[other];
                                float neighborRadius = neighbor.GetComponent<CircleCollider2D>().radius * neighbor.transform.localScale.x;
                                Assert.That(Vector2.Distance(monster.transform.position, neighbor.transform.position),
                                    Is.GreaterThan(radius + neighborRadius));
                            }
                        }

                        if (level == 1 && seed == 101)
                        {
                            V4Monster target = board.Monsters[0];
                            var fill = target.transform.Find("HealthBar").GetComponentsInChildren<SpriteRenderer>()[1].transform;
                            float initialWidth = fill.localScale.x;
                            Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                            Vector2 position = target.transform.position;
                            ball.Marble.Body.position = position + Vector2.up * .70f;
                            ball.Marble.Body.linearVelocity = Vector2.down * 5f;
                            for (int tick = 0; tick < 10 && target.CurrentHealth == target.MaximumHealth; tick++)
                                yield return new WaitForFixedUpdate();
                            Assert.That(target.CurrentHealth, Is.EqualTo(target.MaximumHealth - 1));
                            yield return new WaitForSeconds(.12f);
                            Assert.That(fill.localScale.x, Is.LessThan(initialWidth));
                        }
                        foreach (V4Monster monster in board.Monsters)
                        {
                            monster.ApplyDamage(monster.CurrentHealth);
                            Assert.That(monster.GetComponent<CircleCollider2D>().enabled, Is.False);
                            Assert.That(monster.ApplyDamage(1), Is.Zero);
                        }
                        Assert.That(board.AllMonstersDefeated, Is.True);
                    }
                    finally { board.Dispose(); }
                    yield return null;
                }
            }
            encounter.territoryHealthMultipliers = new[] { 1f, 1.5f };
            Assert.That(encounter.GetHealth(1, 2, 0, false), Is.EqualTo(17));
        }

        [UnityTest]
        public IEnumerator FixedAndRoundSplitSlotsUseExistingCollidersAndRefreshAfterSettlement()
        {
            var settings = ForceSplitMultiplier(5);
            settings.normalPegsOnly = true;
            var board = new V4PinballBoard(settings, null, 119);
            board.Build(null, false, 1);
            try
            {
                var fixedPegs = new List<V4BoardPeg>();
                foreach (string side in new[] { "Left", "Center", "Right" })
                {
                    var peg = board.Root.Find("SplitFixed_" + side).GetComponent<V4BoardPeg>();
                    fixedPegs.Add(peg);
                    AssertNativeSpriteSize(board, peg.GetComponentInChildren<SpriteRenderer>(), new Vector2(43, 31));
                    Assert.That(peg.SplitMultiplier, Is.EqualTo(2));
                    Assert.That(peg.GetComponent<PolygonCollider2D>().enabled, Is.True);
                    Assert.That(peg.GetComponent<CircleCollider2D>().enabled, Is.False);
                }
                float unit = board.PlayfieldBounds.size.y / 954f;
                Assert.That(543f - fixedPegs[1].transform.position.y / unit, Is.EqualTo(285f).Within(.01f));
                Assert.That(fixedPegs[0].transform.position.y, Is.EqualTo(fixedPegs[2].transform.position.y));
                Assert.That(fixedPegs[0].transform.position.x, Is.LessThan(fixedPegs[1].transform.position.x));
                Assert.That(fixedPegs[1].transform.position.x, Is.LessThan(fixedPegs[2].transform.position.x));

                var previous = new HashSet<Vector3>();
                foreach (var peg in board.Root.GetComponentsInChildren<V4BoardPeg>())
                {
                    if (!peg.IsRoundSplit) continue;
                    previous.Add(peg.transform.position);
                    Assert.That(peg.SplitMultiplier, Is.EqualTo(5));
                    Assert.That(543f - peg.transform.position.y / unit, Is.GreaterThanOrEqualTo(520f));
                    Assert.That(peg.GetComponent<CircleCollider2D>().enabled, Is.False);
                }
                Assert.That(previous.Count, Is.InRange(2, 4));
                yield return new WaitWhile(() => board.IsRecycleVortexTransitioning);
                HashSet<Vector3> vortexPositions = AssertVortexSpritesVisible(board, previous);
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                var random = board.Root.Find("SplitRound_01").GetComponent<V4BoardPeg>();
                board.HandlePegHit(ball, fixedPegs[0]);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(2));
                Assert.That(fixedPegs[0].SplitAvailable, Is.True);
                board.HandlePegHit(ball, fixedPegs[0]);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(2));
                board.HandlePegHit(ball, random);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(6));
                Assert.That(random.GetComponent<PolygonCollider2D>().enabled, Is.False);
                Assert.That(random.SplitAvailable, Is.False);
                board.HandlePegHit(board.ActiveMarbles[1], random);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(6));
                Assert.That(AssertVortexSpritesVisible(board, previous).SetEquals(vortexPositions), Is.True);
                board.RefreshRoundSplitSlots();
                Assert.That(random.IsRoundSplit, Is.True);
                while (board.ActiveMarbles.Count > 0) board.RecycleMarble(board.ActiveMarbles[0]);
                board.RefreshRoundSplitSlots();
                Assert.That(random.Kind, Is.EqualTo(V4PegKind.Normal));
                Assert.That(random.GetComponent<PolygonCollider2D>().enabled, Is.True);
                var refreshed = new HashSet<Vector3>();
                foreach (var peg in board.Root.GetComponentsInChildren<V4BoardPeg>())
                {
                    if (!peg.IsRoundSplit) continue;
                    refreshed.Add(peg.transform.position);
                    Assert.That(previous.Contains(peg.transform.position), Is.False);
                }
                Assert.That(refreshed.Count, Is.InRange(2, 4));
                Assert.That(board.Root.Find("SplitFixed_Left"), Is.SameAs(fixedPegs[0].transform));
                board.RelocateRecycleVortex();
                yield return new WaitWhile(() => board.IsRecycleVortexTransitioning);
                Assert.That(AssertVortexSpritesVisible(board, refreshed).Overlaps(vortexPositions), Is.False);
            }
            finally { board.Dispose(); }
            yield return null;
        }

        private static HashSet<Vector3> AssertVortexSpritesVisible(V4PinballBoard board, HashSet<Vector3> splitPositions)
        {
            var positions = new HashSet<Vector3>();
            foreach (var peg in board.Root.GetComponentsInChildren<V4BoardPeg>())
            {
                if (peg.Kind != V4PegKind.Recycle) continue;
                var sprite = peg.GetComponentInChildren<SpriteRenderer>();
                Assert.That(sprite.enabled, Is.True);
                AssertNativeSpriteSize(board, sprite, new Vector2(59f, 54f));
                Assert.That(peg.GetComponent<CircleCollider2D>().isTrigger, Is.True);
                Assert.That(splitPositions.Contains(peg.transform.position), Is.False);
                positions.Add(peg.transform.position);
            }
            Assert.That(positions.Count, Is.InRange(1, 3));
            return positions;
        }

        [UnityTest]
        public IEnumerator ChapterShieldUsesSettledBaseShotsAndHasABoundedRefresh()
        {
            const System.Reflection.BindingFlags priv = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var board = new V4PinballBoard(new V4PinballSettings(), null, 141);
            var stage = BattleProgression.Chapters[1].LevelAt(5);
            typeof(V4PinballBoard).GetProperty("ChapterEncounter", priv).SetValue(board, stage.Encounter);
            var resolve = typeof(V4PinballBoard).GetMethod("ResolveChapterShot", priv);
            board.Build(null, true, 5);
            try
            {
                var boss = board.Monsters[0];
                float shield = boss.CurrentShield;
                Assert.That(shield, Is.Positive);
                boss.ApplyDamage(shield);
                for (int shot = 1; shot <= 6; shot++)
                {
                    board.SetReloadProgress(1f);
                    Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                    resolve.Invoke(board, null);
                    Assert.That(boss.CurrentShield, Is.Zero);
                    if (shot == 3) boss.ApplyBurn(1, 1, .12f);
                    board.RecycleMarble(ball);
                    if (shot == 3)
                    {
                        resolve.Invoke(board, null);
                        Assert.That(boss.CurrentShield, Is.Zero);
                        yield return new WaitForSeconds(.16f);
                    }
                    resolve.Invoke(board, null);
                    Assert.That(boss.CurrentShield, Is.EqualTo(shot == 3 ? shield : 0f));
                    if (shot == 3) boss.ApplyDamage(shield);
                    resolve.Invoke(board, null);
                    Assert.That(boss.CurrentShield, Is.Zero);
                }
            }
            finally { board.Dispose(); }
        }

        [Test]
        public void EliteKillGoldIsCreditedOnce()
        {
            var board = new V4PinballBoard(new V4PinballSettings(), null, 141);
            typeof(V4PinballBoard).GetProperty("EliteEncounter",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(board, true);
            board.Build(null, false, 1);
            try
            {
                var monster = board.Monsters[0];
                monster.ApplyDamage(monster.CurrentHealth);
                monster.ApplyDamage(99f);
                Assert.That(board.Gold, Is.EqualTo(5));
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ShopCardEffectsUseTheLiveV4Board()
        {
            V4CardCatalog catalog = V4CardCatalog.Load();
            V4ShopCard Get(string id) => System.Array.Find(catalog.cards, card => card.id == id);
            var cards = new V4RunCards();
            foreach (string id in new[] { "CARD_04", "CARD_07", "CARD_10", "CARD_13", "CARD_14",
                "CARD_18", "CARD_19", "CARD_22", "CARD_23", "CARD_26", "CARD_30" })
                Assert.That(cards.Choose(Get(id)), Is.True, id);
            Get("CARD_19").chance = 1f;
            var settings = new V4PinballSettings { burnTickSeconds = .1f, lightningChainTargets = 0 };
            settings.encounter.baseHealth += 20f;
            var board = new V4PinballBoard(settings, null, 141);
            board.AttachRunCards(cards);
            board.Build(null, false, 3);
            try
            {
                int ammo = board.Ammo;
                board.ApplyShopCardImmediate(Get("CARD_26"));
                Assert.That(board.Ammo, Is.EqualTo(ammo + 2));
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);

                var collider = ball.GetComponent<CircleCollider2D>();
                float bounce = collider.sharedMaterial.bounciness;
                var regular = board.Root.Find("NormalPeg_01").GetComponent<V4BoardPeg>();
                board.HandlePegHit(ball, regular);
                Assert.That(collider.sharedMaterial.bounciness, Is.EqualTo(bounce + Get("CARD_07").amount).Within(.001f));

                float unit = board.PlayfieldBounds.size.y / 954f;
                ball.Marble.Body.position = new Vector2((48f - 379.5f) * unit, (543f - 240f) * unit);
                ball.Marble.Body.linearVelocity = Vector2.left * 5f;
                const System.Reflection.BindingFlags priv =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var wallBonus = typeof(V4MarbleState).GetProperty("WallDamageBonus", priv);
                for (int tick = 0; tick < 8 && (int)wallBonus.GetValue(ball) == 0; tick++)
                    yield return new WaitForFixedUpdate();
                Assert.That(wallBonus.GetValue(ball), Is.EqualTo(1));
                ball.Marble.Body.simulated = false;
                V4Monster target = null;
                foreach (V4Monster monster in board.Monsters)
                    if (target == null || monster.MaximumHealth > target.MaximumHealth) target = monster;
                V4Monster nearby = null, distant = null;
                foreach (V4Monster monster in board.Monsters)
                {
                    if (monster == target) continue;
                    if (nearby == null) nearby = monster;
                    else distant = monster;
                }
                nearby.transform.position = target.transform.position + Vector3.right * 1.7f;
                distant.transform.position = target.transform.position + Vector3.right * 4f;
                float targetStart = target.CurrentHealth;
                board.HandleMonsterHit(ball, target);
                Assert.That(target.CurrentHealth, Is.EqualTo(targetStart - 2), "Wall bonus");

                yield return new WaitForSeconds(1.35f);
                Assert.That(collider.sharedMaterial.bounciness, Is.EqualTo(bounce).Within(.001f));
                Assert.That(wallBonus.GetValue(ball), Is.EqualTo(0));
                float nearbyStart = nearby.CurrentHealth;
                float distantStart = distant.CurrentHealth;

                var explosion = board.Root.Find("SpecialPeg_Explosion").GetComponent<V4BoardPeg>();
                explosion.transform.position = target.transform.position;
                board.HandlePegHit(ball, explosion);
                Assert.That(target.CurrentHealth, Is.EqualTo(targetStart - 2 - 12));
                Assert.That(nearby.CurrentHealth, Is.EqualTo(nearbyStart - 12));
                Assert.That(distant.CurrentHealth, Is.EqualTo(distantStart - 12));

                var lightning = board.Root.Find("SpecialPeg_Lightning").GetComponent<V4BoardPeg>();
                lightning.transform.position = target.transform.position;
                board.HandlePegHit(ball, lightning);
                Assert.That(target.CurrentHealth, Is.EqualTo(targetStart - 2 - 12 - 8));
                Assert.That(nearby.CurrentHealth, Is.EqualTo(nearbyStart - 14));
                Assert.That(distant.CurrentHealth, Is.EqualTo(distantStart - 12));

                var green = board.Root.Find("SpecialPeg_CardCharge").GetComponent<V4BoardPeg>();
                board.HandlePegHit(ball, green);
                Assert.That(board.CardCharge, Is.EqualTo(2));
                var burn = board.Root.Find("SpecialPeg_Burn").GetComponent<V4BoardPeg>();
                burn.transform.position = target.transform.position;
                float beforeBurn = target.CurrentHealth;
                board.HandlePegHit(ball, burn);
                Assert.That(target.CurrentHealth, Is.EqualTo(beforeBurn - 3));
                yield return new WaitForSeconds(.15f);
                Assert.That(target.CurrentHealth, Is.EqualTo(beforeBurn - 5));
                nearby.ApplyBurn(2, 3, 1f);
                nearby.ApplyDamage(nearby.CurrentHealth);
                Assert.That(nearby.IsBurning, Is.False);
                Assert.That(target.IsBurning, Is.True);
                Assert.That(distant.IsBurning, Is.False);

                var plainRoll = new System.Random(1);
                var boostedRoll = new System.Random(1);
                int plainHigh = 0, boostedHigh = 0;
                for (int i = 0; i < 2000; i++)
                {
                    if (settings.RollSplitTotal(plainRoll) >= 3) plainHigh++;
                    if (settings.RollSplitTotal(boostedRoll, cards.Amount("CARD_04")) >= 3) boostedHigh++;
                }
                Assert.That(boostedHigh, Is.GreaterThan(plainHigh));
            }
            finally { board.Dispose(); }
        }

        [Test]
        public void CardPoolWithTwoEligibleCardsOffersBothWithoutDuplicates()
        {
            var catalog = V4CardCatalog.Load();
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            var collection = new V4CardCollection(catalog, path);
            var runCards = new V4RunCards();
            foreach (var card in catalog.cards)
                if (card.defaultUnlocked && card.id != "CARD_07" && card.id != "CARD_10")
                    Assert.That(runCards.Choose(card), Is.True);
            var offers = runCards.Draw(collection, new System.Random(25));
            Assert.That(System.Array.ConvertAll(offers, card => card.id),
                Is.EquivalentTo(new[] { "CARD_07", "CARD_10" }));
        }

        [Test]
        public void ExtraChoiceOnlyAffectsTheNextEligibleReward()
        {
            var catalog = V4CardCatalog.Load();
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            var collection = new V4CardCollection(catalog, path);
            var cards = new V4RunCards();
            try
            {
                var extra = System.Array.Find(catalog.cards, card => card.id == "CARD_31");
                Assert.That(collection.Credit(extra.price), Is.True);
                Assert.That(collection.TryPurchase(extra, out _), Is.True);
                Assert.That(cards.Choose(extra), Is.True);
                var random = new System.Random(23);
                var offers = cards.Draw(collection, random);
                Assert.That(offers, Has.Length.EqualTo(4));
                var unique = new HashSet<string>();
                foreach (var offer in offers)
                {
                    Assert.That(collection.IsUnlocked(offer), Is.True);
                    Assert.That(offer.implemented, Is.True);
                    Assert.That(unique.Add(offer.id), Is.True);
                }
                Assert.That(cards.Draw(collection, random), Has.Length.EqualTo(4), "Rebuilding the offer must not consume it.");
                Assert.That(cards.Draw(collection, random, _ => false), Is.Empty);
                Assert.That(cards.ClaimReward(null), Is.False);
                Assert.That(cards.ExtraChoicePending, Is.True);

                var reduced = cards.Draw(collection, random, card => card.id == offers[0].id);
                Assert.That(reduced, Has.Length.EqualTo(1));
                Assert.That(cards.ClaimReward(reduced[0]), Is.True);
                Assert.That(cards.ExtraChoicePending, Is.False);
                Assert.That(cards.Draw(collection, random), Has.Length.EqualTo(3));
            }
            finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
        }

        [Test]
        public void V2CatalogueUnlocksAndDrawsAllThirtyTwoWithoutReusingMaxedCards()
        {
            var catalog = V4CardCatalog.Load();
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            try
            {
                var collection = new V4CardCollection(catalog, path);
                Assert.That(collection.Credit(20000), Is.True);
                var effects = new HashSet<string>();
                int defaults = 0;
                foreach (var card in catalog.cards)
                {
                    Assert.That(effects.Add(card.effectType), Is.True, card.id);
                    if (card.defaultUnlocked) defaults++;
                    else Assert.That(collection.TryPurchase(card, out _), Is.True, card.id);
                }
                Assert.That(defaults, Is.EqualTo(8));
                collection = new V4CardCollection(catalog, path);
                var cards = new V4RunCards();
                foreach (var card in catalog.cards)
                {
                    Assert.That(collection.IsUnlocked(card), Is.True, card.id);
                    var offer = cards.Draw(collection, new System.Random(4), item => item.id == card.id);
                    Assert.That(offer, Has.Length.EqualTo(1), card.id);
                    for (int rank = 0; rank < card.maxRank; rank++)
                        Assert.That(cards.ClaimReward(card), Is.True, card.id);
                    Assert.That(cards.Draw(collection, new System.Random(4), item => item.id == card.id), Is.Empty);
                }
            }
            finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
        }

        [UnityTest]
        public IEnumerator MarbleHitPointsRetireAfterTwoPhysicalMonsterContacts()
        {
            var board = new V4PinballBoard(new V4PinballSettings(), null, 138);
            board.Build(null, false, 1);
            try
            {
                int retired = 0;
                board.MarbleRetired += _ => retired++;
                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, .5f, out var ball), Is.True);
                for (int i = 0; i < 180 && !ball.HasExitedLauncher; i++)
                    yield return new WaitForFixedUpdate();
                Assert.That(ball.HasExitedLauncher, Is.True);
                Assert.That(ball.RemainingHitPoints, Is.EqualTo(2));
                var target = board.Monsters[0];
                float start = target.CurrentHealth;
                Vector2 center = new Vector2(0f, 4.4f);
                target.transform.position = center;
                var body = ball.Marble.Body;
                for (int hit = 1; hit <= 2; hit++)
                {
                    body.position = center + Vector2.up * .85f;
                    body.linearVelocity = Vector2.down * 5f;
                    for (int i = 0; i < 16 && target.CurrentHealth > start - hit; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(target.CurrentHealth, Is.EqualTo(start - hit));
                    Assert.That(ball.RemainingHitPoints, Is.EqualTo(2 - hit));
                    Assert.That(body.simulated, Is.EqualTo(hit == 1));
                    Assert.That(retired, Is.EqualTo(hit - 1));
                }

                board.HandleMonsterHit(ball, target);
                Assert.That(target.CurrentHealth, Is.EqualTo(start - 2));
                Assert.That(retired, Is.EqualTo(1));
                Assert.That(board.IsBoardResolved, Is.True);
                Assert.That(board.CardCharge, Is.Zero);
                yield return new WaitForSeconds(.1f);
                Assert.That(ball == null, Is.True);
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator V2SplitAndPhysicsCardsAffectRealMarbles()
        {
            var catalog = V4CardCatalog.Load();
            V4ShopCard Get(string id) => System.Array.Find(catalog.cards, card => card.id == id);
            var cards = new V4RunCards();
            foreach (string id in new[] { "CARD_02", "CARD_03", "CARD_05", "CARD_06", "CARD_08", "CARD_09", "CARD_12" })
                Assert.That(cards.Choose(Get(id)), Is.True, id);
            Get("CARD_03").chance = 1f;
            Get("CARD_06").threshold = 2;
            Get("CARD_09").threshold = 1;
            var settings = new V4PinballSettings { maximumActiveMarbles = 3, maximumSplitGeneration = 2 };
            settings.encounter.baseHealth += 30f;
            var board = new V4PinballBoard(settings, null, 141);
            board.AttachRunCards(cards);
            board.Build(null, false, 1);
            try
            {
                int ammo = board.Ammo;
                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, .5f, out var parent), Is.True);
                Assert.That(board.Ammo, Is.EqualTo(ammo - 1));
                Assert.That(board.UnresolvedMarbleCount, Is.EqualTo(2));
                var twin = board.ActiveMarbles[1];
                Assert.That(twin.SplitGeneration, Is.EqualTo(1));
                Assert.That(twin.Marble.Body.gravityScale, Is.EqualTo(parent.Marble.Body.gravityScale * .8f).Within(.001f));
                Assert.That(twin.GetComponent<CircleCollider2D>().radius,
                    Is.GreaterThan(parent.GetComponent<CircleCollider2D>().radius));

                var normal = board.Root.Find("NormalPeg_01").GetComponent<V4BoardPeg>();
                board.HandlePegHit(twin, normal);
                var target = board.Monsters[0];
                float initial = target.CurrentHealth;
                board.HandleMonsterHit(twin, target);
                Assert.That(target.CurrentHealth, Is.EqualTo(initial - 2f).Within(.01f));
                Assert.That(board.UnresolvedMarbleCount, Is.EqualTo(3));
                var splitChild = board.ActiveMarbles[2];
                Assert.That(splitChild.SplitGeneration, Is.EqualTo(2));
                Assert.That(twin.RemainingHitPoints, Is.EqualTo(1));
                Assert.That(splitChild.RemainingHitPoints, Is.EqualTo(2));
                board.HandleMonsterHit(twin, target);
                Assert.That(target.CurrentHealth, Is.EqualTo(initial - 3f).Within(.01f));
                board.HandleMonsterHit(splitChild, target);
                board.HandleMonsterHit(splitChild, target);
                Assert.That(target.CurrentHealth, Is.EqualTo(initial - 4.5f).Within(.01f));
                Assert.That(board.UnresolvedMarbleCount, Is.EqualTo(1));
                Assert.That(twin.Marble.Body.simulated, Is.False);
                Assert.That(splitChild.Marble.Body.simulated, Is.False);
                Assert.That(parent.RemainingHitPoints, Is.EqualTo(2));
                yield return new WaitForFixedUpdate();
                Assert.That(parent.Marble.Body.simulated, Is.True);
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator V2ElementAndGoldCardsUseCurrentPegAndDeathEvents()
        {
            var catalog = V4CardCatalog.Load();
            V4ShopCard Get(string id) => System.Array.Find(catalog.cards, card => card.id == id);
            var cards = new V4RunCards();
            foreach (string id in new[] { "CARD_15", "CARD_16", "CARD_17", "CARD_20", "CARD_21",
                "CARD_24", "CARD_25", "CARD_28", "CARD_29" })
                Assert.That(cards.Choose(Get(id)), Is.True, id);
            Get("CARD_16").chance = Get("CARD_29").chance = 1f;
            Get("CARD_24").threshold = Get("CARD_25").threshold = 1;
            var settings = new V4PinballSettings { lightningChainTargets = 0, burnTickSeconds = .25f };
            settings.encounter.baseHealth += 60f;
            var board = new V4PinballBoard(settings, null, 141);
            board.AttachRunCards(cards);
            board.Build(null, false, 3);
            try
            {
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                var survivor = board.Monsters[0];
                var victim = board.Monsters[1];
                var third = board.Monsters[2];
                victim.ApplyDamage(victim.CurrentHealth - 1);
                int gold = board.Gold;
                var explosion = board.Root.Find("SpecialPeg_Explosion").GetComponent<V4BoardPeg>();
                ball.Marble.Body.position = (Vector2)explosion.transform.position + Vector2.up * .5f;
                ball.Marble.Body.linearVelocity = Vector2.zero;
                float start = survivor.CurrentHealth;
                board.HandlePegHit(ball, explosion);
                Assert.That(victim.IsDefeated, Is.True);
                Assert.That(board.Gold, Is.EqualTo(gold + 3), "Two base kill gold plus one Lucky Coin gold.");
                Assert.That(survivor.CurrentHealth, Is.EqualTo(start - 12));
                Assert.That(ball.Marble.Body.linearVelocity.y, Is.GreaterThan(0));

                var burn = board.Root.Find("SpecialPeg_Burn").GetComponent<V4BoardPeg>();
                burn.transform.position = survivor.transform.position;
                start = survivor.CurrentHealth;
                for (int i = 0; i < 4; i++) board.HandlePegHit(ball, burn);
                Assert.That(survivor.BurnLayers, Is.EqualTo(3));
                Assert.That(survivor.CurrentHealth, Is.EqualTo(start - 15));
                ball.Marble.Body.simulated = false;
                yield return new WaitForSeconds(.32f);
                Assert.That(survivor.CurrentHealth, Is.EqualTo(start - 21));

                var bolt = board.Root.Find("SpecialPeg_Lightning").GetComponent<V4BoardPeg>();
                bolt.transform.position = survivor.transform.position;
                third.transform.position = survivor.transform.position + Vector3.right;
                start = survivor.CurrentHealth;
                float otherStart = third.CurrentHealth;
                board.HandlePegHit(ball, bolt);
                Assert.That(survivor.CurrentHealth, Is.EqualTo(start - 15));
                Assert.That(third.CurrentHealth, Is.EqualTo(otherStart - 6));

                var coin = board.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>();
                gold = board.Gold;
                board.HandlePegHit(ball, coin);
                int firstPickup = board.Gold - gold;
                Assert.That(firstPickup, Is.InRange(2, 4));
                board.HandlePegHit(ball, coin);
                Assert.That(board.Gold, Is.EqualTo(gold + firstPickup));
                Assert.That(board.CardCharge, Is.Zero, "Coin pickups and monster gold do not charge the card reward.");
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator V2VortexAndNaturalExitCardsUseDistinctLifecycleEvents()
        {
            var catalog = V4CardCatalog.Load();
            V4ShopCard Get(string id) => System.Array.Find(catalog.cards, card => card.id == id);
            var cards = new V4RunCards();
            foreach (string id in new[] { "CARD_11", "CARD_27", "CARD_32" })
                Assert.That(cards.Choose(Get(id)), Is.True, id);
            Get("CARD_11").chance = Get("CARD_27").chance = 1f;
            var settings = new V4PinballSettings { normalPegsOnly = false, drainAmmoReturnPercent = 100 };
            var board = new V4PinballBoard(settings, null, 138);
            board.AttachRunCards(cards);
            board.Build(null, false);
            try
            {
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                int ammo = board.Ammo;
                var vortex = board.Root.Find("MarbleRecycleVortex").GetComponent<V4BoardPeg>();
                board.HandlePegHit(ball, vortex);
                Assert.That(ball.IsVortexRecycling, Is.True);
                yield return new WaitWhile(() => ball.IsVortexRecycling);
                Assert.That(board.Ammo, Is.EqualTo(ammo));
                Assert.That(board.IsBoardResolved, Is.False);
                Assert.That(board.CardCharge, Is.Zero, "A vortex return does not grant drain charge.");

                var monster = board.Monsters[0];
                float start = monster.CurrentHealth;
                board.HandleMonsterHit(ball, monster);
                board.HandleMonsterHit(ball, monster);
                Assert.That(monster.CurrentHealth, Is.EqualTo(start - 4f));
                Assert.That(board.IsBoardResolved, Is.True);
                Assert.That(board.CardCharge, Is.Zero);
                Assert.That(board.Ammo, Is.EqualTo(ammo));

                // Test natural exit on a fresh marble after the two-hit retirement.
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out ball), Is.True);
                ammo = board.Ammo;
                Rigidbody2D body = ball.Marble.Body;
                body.position = new Vector2(0f, -6f);
                body.linearVelocity = Vector2.down * 12f;
                bool bounced = false;
                for (int i = 0; i < 60 && !bounced; i++)
                {
                    yield return new WaitForFixedUpdate();
                    bounced = body.simulated && body.linearVelocity.y > 0f;
                }
                Assert.That(bounced, Is.True);
                Assert.That(board.Ammo, Is.EqualTo(ammo));
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                if (body.simulated)
                {
                    body.position = new Vector2(0f, -6f);
                    body.linearVelocity = Vector2.down * 12f;
                }
                for (int i = 0; i < 90 && !board.IsBoardResolved; i++) yield return new WaitForFixedUpdate();
                Assert.That(board.IsBoardResolved, Is.True);
                Assert.That(board.Ammo, Is.EqualTo(ammo + 2), "CARD_27 and the natural drain return are independent.");
                Assert.That(board.CardCharge, Is.EqualTo(.25f));
            }
            finally { board.Dispose(); }
        }

        [Test]
        public void SplitRollUsesAllFourConfiguredWeights()
        {
            var settings = new V4PinballSettings();
            var random = new System.Random(201);
            int[] counts = new int[4];
            const int rolls = 20000;
            for (int i = 0; i < rolls; i++) counts[settings.RollSplitTotal(random) - 2]++;
            float[] expected = { .50f, .30f, .15f, .05f };
            for (int i = 0; i < counts.Length; i++)
                Assert.That((float)counts[i] / rolls, Is.EqualTo(expected[i]).Within(.015f));
        }

        [UnityTest]
        public IEnumerator RecordV4LayoutPhysics()
        {
            string mode = System.Environment.GetEnvironmentVariable("V4_LAYOUT_SAMPLE");
            if (string.IsNullOrEmpty(mode)) Assert.Ignore("Optional repeatable V4 layout physics sample.");

            int capture = Time.captureFramerate;
            int vSync = QualitySettings.vSyncCount;
            int frameRate = Application.targetFrameRate;
            Random.State randomState = Random.state;
            Time.captureFramerate = 50;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            try
            {
                foreach (int seed in new[] { 117, 142, 231, 312 })
                {
                    Random.InitState(seed);
                    var settings = new V4PinballSettings();
                    settings.layout.useMeasuredMonsterSlots = mode == "monster" || mode == "optimized" || mode == "assist";
                    settings.layout.placeRouteSpecials = mode == "optimized" || mode == "assist";
                    settings.layout.bounceAssist = mode == "assist";
                    var board = new V4PinballBoard(settings, null, seed);
                    board.Build(null, false, seed % 2 == 0 ? 1 : 3);
                    Assert.That(board.TryInstallOpeningCore(V4PegKind.Explosion), Is.True);
                    if (mode == "heat" && seed % 2 == 0)
                    {
                        // Exercise real split-child trajectories on the reference grid as well.
                        var split = board.Root.Find("NormalPeg_11");
                        if (split != null && split.gameObject.activeSelf)
                            split.GetComponent<V4BoardPeg>().Configure(board, V4PegKind.Split, null, Color.magenta);
                    }

                    int monsterHits = 0, direct = 0, specials = 0, conversions = 0;
                    float damage = 0;
                    int emptyStreak = 0, longestEmpty = 0, recovered = 0, assists = 0;
                    float maxAppliedAngle = 0f;
                    board.BounceAssisted += (original, assisted) =>
                    {
                        assists++;
                        maxAppliedAngle = Mathf.Max(maxAppliedAngle, Vector2.Angle(original, assisted));
                        Assert.That(assisted.magnitude, Is.EqualTo(original.magnitude).Within(.001f));
                    };
                    int initialEnemies = board.Monsters.Count;
                    var previousSlots = new Dictionary<V4MarbleState, int>();
                    board.PegContact += (marble, peg) =>
                    {
                        if (peg.Kind != V4PegKind.Normal) specials++;
                        if (mode != "heat" || !peg.name.StartsWith("NormalPeg_") ||
                            !int.TryParse(peg.name.Substring(10), out int slot)) return;
                        previousSlots.TryGetValue(marble, out int previous);
                        if (slot != previous)
                            Debug.Log($"[V4Heat] {seed} {previous} {slot}");
                        previousSlots[marble] = slot;
                    };
                    board.MonsterContact += _ => { monsterHits++; direct++; };
                    board.ElementPegActivated += (_, hits) => conversions += hits;
                    board.MonsterDamaged += (_, amount) => damage += amount;
                    board.MarbleRecovered += _ => recovered++;
                    try
                    {
                        for (int shot = 0; shot < 6 && !board.AllMonstersDefeated && board.Ammo > 0; shot++)
                        {
                            float charge = new[] { .25f, .5f, .85f }[shot % 3];
                            yield return new WaitWhile(() => board.IsRecycleVortexTransitioning);
                            int remaining = 0;
                            foreach (V4Monster monster in board.Monsters)
                                if (!monster.IsDefeated) remaining++;
                            previousSlots.Clear();
                            monsterHits = direct = specials = conversions = recovered = assists = 0;
                            damage = 0f;
                            maxAppliedAngle = 0f;
                            board.SetReloadProgress(1f);
                            board.SetLauncherTravel(119f * charge);
                            Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, charge, out _), Is.True);
                            int peak = 0;
                            float peakSpeed = 0f;
                            for (int tick = 0; tick < 850 && !board.IsBoardResolved; tick++)
                            {
                                yield return new WaitForFixedUpdate();
                                peak = Mathf.Max(peak, board.ActiveMarbles.Count);
                                foreach (V4MarbleState marble in board.ActiveMarbles)
                                    peakSpeed = Mathf.Max(peakSpeed, marble.Marble.Body.linearVelocity.magnitude);
                            }
                            Assert.That(board.IsBoardResolved, Is.True);
                            Assert.That(peak, Is.LessThanOrEqualTo(40));
                            emptyStreak = monsterHits == 0 ? emptyStreak + 1 : 0;
                            longestEmpty = Mathf.Max(emptyStreak, longestEmpty);
                            Debug.Log($"[V4LayoutShot] {mode} {seed} {shot + 1} {Mathf.RoundToInt(charge * 100)} {remaining}/{initialEnemies} {monsterHits} {direct} {specials} {conversions} {damage} {longestEmpty} {recovered} {peak} {board.Ammo} {board.AllMonstersDefeated} {assists} {maxAppliedAngle:F2} {peakSpeed:F2}");
                            Assert.That(maxAppliedAngle, Is.LessThanOrEqualTo(5.01f));
                            if (!board.AllMonstersDefeated && board.Ammo > 0)
                                board.RelocateRecycleVortex();
                        }
                    }
                    finally { board.Dispose(); }
                    yield return null;
                }
            }
            finally
            {
                Time.captureFramerate = capture;
                QualitySettings.vSyncCount = vSync;
                Application.targetFrameRate = frameRate;
                Random.state = randomState;
            }
        }

        [UnityTest]
        public IEnumerator DefaultV4BoardMatchesTheNormalPegReference()
        {
            var board = new V4PinballBoard(new V4PinballSettings(), null, 117);
            board.Build(null, true);
            try
            {
                Assert.That(board.Root.GetComponentsInChildren<V4BoardPeg>(), Has.Length.EqualTo(43));
                Assert.That(board.Monsters, Is.Empty);
                Assert.That(board.AllMonstersDefeated, Is.False);
                int[] perRow = { 6, 5, 6, 5, 6, 5, 6, 5, 6 };
                float[] rows = { 206f, 285f, 364f, 443f, 522f, 601f, 680f, 759f, 839f };
                float unit = board.PlayfieldBounds.size.y / 954f;
                int index = 0;
                AssertRecycleVortexLayout(board);
                for (int row = 0; row < rows.Length; row++)
                {
                    float firstX = row % 2 == 0 ? 116f : 162f;
                    for (int col = 0; col < perRow[row]; col++)
                    {
                        index++;
                        var slot = board.Root.Find($"NormalPeg_{index:00}");
                        if (index is 25 or 26 or 30 or 31 or 32 or 36 or 37)
                        {
                            Assert.That(slot, Is.Null);
                            continue;
                        }
                        var peg = slot.GetComponent<V4BoardPeg>();
                        Assert.That(peg.Kind, Is.EqualTo(V4PegKind.Normal));
                        Assert.That(543f - peg.transform.position.y / unit, Is.EqualTo(rows[row]).Within(.01f));
                        float expectedX = 346.5f + (firstX + col * 92f - 346.5f) * 1.08f;
                        Assert.That(379.5f + peg.transform.position.x / unit, Is.EqualTo(expectedX).Within(1.2f));
                        AssertNativeSpriteSize(board, peg.GetComponentInChildren<SpriteRenderer>(true), new Vector2(24f, 24f));
                    }
                }

                Assert.That(board.Root.Find("RightSlingshotBumper"), Is.Null);
                Assert.That(board.Root.Find("LeftSlingshotBumper"), Is.Null);
                foreach (var (name, designX, slopeSign) in new[]
                {
                    ("AutoFlipper_Left", 206f, -1f),
                    ("AutoFlipper_Right", 487f, 1f)
                })
                {
                    var flipper = board.Root.Find(name);
                    var renderer = flipper.GetComponentInChildren<SpriteRenderer>();
                    AssertNativeSpriteSize(board, renderer, new Vector2(134f, 18f));
                    Assert.That(379.5f + renderer.transform.position.x / unit, Is.EqualTo(designX).Within(.01f));
                    Assert.That(543f - renderer.transform.position.y / unit, Is.EqualTo(1013f).Within(.01f));
                    var capsule = flipper.GetComponentInChildren<CapsuleCollider2D>();
                    Assert.That(capsule.direction, Is.EqualTo(CapsuleDirection2D.Horizontal));
                    Assert.That(capsule.transform.right.y, Is.EqualTo(slopeSign * .257f).Within(.002f));
                    Assert.That(capsule.isTrigger, Is.False);
                    Assert.That(flipper.Find("DetectionTrigger").GetComponent<BoxCollider2D>().isTrigger, Is.True);
                }

                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                Assert.That(ball.GetComponent<CircleCollider2D>().sharedMaterial.bounciness,
                    Is.EqualTo(Mathf.Min(MarbleCatalog.Get(MarbleCatalog.Normal).Bounciness * .64f, .82f) * .5f).Within(.001f));
                var normalPeg = board.Root.Find("NormalPeg_01");
                if (!normalPeg.gameObject.activeSelf) normalPeg = board.Root.Find("NormalPeg_02");
                var diamond = normalPeg.GetComponent<PolygonCollider2D>();
                Assert.That(normalPeg.GetComponent<CircleCollider2D>().enabled, Is.False);
                Assert.That(diamond.bounds.size.x, Is.EqualTo(24f * unit).Within(.001f));
                Assert.That(diamond.bounds.size.y, Is.EqualTo(24f * unit).Within(.001f));
                Assert.That(diamond.OverlapPoint(normalPeg.position + new Vector3(9f, 9f) * unit), Is.False);
                Assert.That(diamond.OverlapPoint(normalPeg.position + new Vector3(5f, 5f) * unit), Is.True);
                Assert.That(diamond.sharedMaterial.bounciness, Is.EqualTo(.39f).Within(.001f));
                var slash = board.Root.Find("RotatingSlashPeg");
                var slashBody = slash.GetComponent<Rigidbody2D>();
                var slashCollider = slash.GetComponent<CapsuleCollider2D>();
                Assert.That(slashCollider.attachedRigidbody, Is.SameAs(slashBody));
                Assert.That(slashCollider.isTrigger, Is.False);
                var slashRenderer = slash.GetComponentInChildren<SpriteRenderer>();
                AssertNativeSpriteSize(board, slashRenderer, new Vector2(134f, 18f));
                var slashVisual = slashRenderer.transform;
                Assert.That(slashVisual.parent, Is.SameAs(slash));
                Assert.That(Vector2.Distance(slashBody.position, new Vector2(-32.46f, -58f) * unit), Is.LessThan(.001f));
                Assert.That(slashCollider.size.x, Is.EqualTo(134f * unit).Within(.001f));
                Assert.That(slashCollider.size.y, Is.EqualTo(18f * unit).Within(.001f));
                Assert.That(slashCollider.offset.x, Is.EqualTo(-58f * unit).Within(.001f));
                Assert.That((Vector2)slashVisual.localPosition, Is.EqualTo(slashCollider.offset));
                Vector2 pivot = slashBody.position;
                Vector2 visualStart = slashVisual.position;
                float startAngle = slashBody.rotation;
                ball.Marble.Body.position = visualStart + Vector2.up * .75f;
                ball.Marble.Body.linearVelocity = Vector2.down * 6f;
                for (int tick = 0; tick < 8; tick++) yield return new WaitForFixedUpdate();
                Assert.That(Mathf.DeltaAngle(startAngle, slashBody.rotation), Is.LessThan(-5f));
                Assert.That(Vector2.Distance(pivot, slashBody.position), Is.LessThan(.001f));
                Assert.That(Vector2.Distance(visualStart, slashVisual.position), Is.GreaterThan(.04f));
                Assert.That(Vector2.Distance(pivot, slashVisual.position), Is.EqualTo(58f * unit).Within(.005f));
                Assert.That(Mathf.Abs(ball.Marble.Body.linearVelocity.x), Is.GreaterThan(1f));

                // Drop through the center below the lowest row.
                ball.Marble.Body.position = new Vector2((346f - 379.5f) * unit, (543f - 1010f) * unit);
                ball.Marble.Body.linearVelocity = Vector2.down * 12f;
                for (int tick = 0; tick < 90 && !board.IsBoardResolved; tick++) yield return new WaitForFixedUpdate();
                Assert.That(board.IsBoardResolved, Is.True);
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator V4MarbleRollsOffTopRowPegAfterPerching()
        {
            var board = new V4PinballBoard(new V4PinballSettings(), null, 117);
            board.Build(null, false);
            try
            {
                var peg = board.Root.Find("NormalPeg_05");
                if (!peg.gameObject.activeSelf) peg = board.Root.Find("NormalPeg_04");
                Assert.That(peg.gameObject.activeSelf, Is.True);
                var shape = peg.GetComponent<PolygonCollider2D>();
                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, .5f, out var ball), Is.True);
                for (int i = 0; i < 180 && !ball.HasExitedLauncher; i++)
                    yield return new WaitForFixedUpdate();
                Assert.That(ball.HasExitedLauncher, Is.True);
                var marble = ball.Marble;
                var body = marble.Body;
                float radius = marble.GetComponent<CircleCollider2D>().radius;
                Vector2 perch = new Vector2(shape.bounds.center.x, shape.bounds.max.y + radius + .005f);

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    body.position = perch;
                    body.linearVelocity = Vector2.zero;
                    body.angularVelocity = 0f;
                    for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                    Assert.That(Vector2.Distance(perch, body.position), Is.LessThan(.04f), "The marble must be perched on the flat tip.");

                    for (int i = 0; i < 90 && marble.IsActive && body.position.y > perch.y - .65f; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(marble.IsActive, Is.True, "A recoverable perch should not retire the marble.");
                    Assert.That(body.position.y, Is.LessThanOrEqualTo(perch.y - .65f));
                    Assert.That(Mathf.Abs(body.position.x - perch.x), Is.GreaterThan(radius));
                    Assert.That(board.IsBoardResolved, Is.False);
                }
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator NormalPegSquashesOnContactAndRestoresWithoutResizingCollider()
        {
            var board = new V4PinballBoard(new V4PinballSettings(), null, 117);
            board.Build(null, false);
            try
            {
                Transform peg = board.Root.Find("NormalPeg_47");
                if (!peg.gameObject.activeSelf) peg = board.Root.Find("NormalPeg_48");
                var art = peg.GetComponentInChildren<SpriteRenderer>().transform;
                var collider = peg.GetComponent<PolygonCollider2D>();
                Vector3 rest = art.localScale;
                Bounds hitbox = collider.bounds;
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                ball.Marble.Body.position = (Vector2)peg.position + Vector2.down * .6f;
                ball.Marble.Body.linearVelocity = Vector2.up * 6f;

                for (int step = 0; step < 15 && Mathf.Abs(art.localScale.y - rest.y) < .001f; step++)
                    yield return new WaitForFixedUpdate();
                Assert.That(art.localScale.y, Is.Not.EqualTo(rest.y).Within(.001f));
                Assert.That(art.localScale.x, Is.EqualTo(rest.x * .70f).Within(.001f));
                Assert.That(collider.bounds, Is.EqualTo(hitbox));
                board.RecycleMarble(ball);
                yield return new WaitForSeconds(.13f);
                Assert.That(art.localScale, Is.EqualTo(rest));
                Assert.That(collider.bounds, Is.EqualTo(hitbox));
            }
            finally { board.Dispose(); }
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void SplitMultiplierCreatesChildrenOncePerPeg(int multiplier)
        {
            var board = new V4PinballBoard(ForceSplitMultiplier(multiplier), null, 117);
            board.Build(null, false);
            try
            {
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var parent), Is.True);
                Assert.That(parent.SplitGeneration, Is.Zero);
                var peg = board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>();
                board.HandlePegHit(parent, peg);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(multiplier));
                board.HandlePegHit(parent, peg);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(multiplier));
                Assert.That(board.ActiveMarbles[0], Is.SameAs(parent));
                foreach (var child in board.ActiveMarbles)
                {
                    if (child == parent) continue;
                    Assert.That(child.SplitGeneration, Is.EqualTo(1));
                }
                var vortex = board.Root.Find("MarbleRecycleVortex").GetComponent<V4BoardPeg>();
                board.HandlePegHit(board.ActiveMarbles[multiplier - 1], vortex);
                board.HandlePegHit(parent, peg);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(multiplier));
                Assert.That(board.ActiveMarbles[multiplier - 1].IsVortexRecycling, Is.True);
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator VortexReturnsSameMarbleTwiceAndSplitChildInheritsTheLimit()
        {
            V4PinballSettings settings = ForceSplitMultiplier(2);
            settings.maximumActiveMarbles = 2;
            var board = new V4PinballBoard(settings, null, 209);
            board.Build(null, false);
            try
            {
                var vortex = board.Root.Find("MarbleRecycleVortex").GetComponent<V4BoardPeg>();
                Assert.That(vortex.GetComponent<CircleCollider2D>().isTrigger, Is.True);
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var parent), Is.True);
                int ammo = board.Ammo;
                int retired = 0;
                board.MarbleRetired += _ => retired++;
                board.HandleMonsterHit(parent, board.Monsters[0]);
                Assert.That(parent.RemainingHitPoints, Is.EqualTo(1));
                var body = parent.Marble.Body;
                var sprite = parent.GetComponentInChildren<SpriteRenderer>();
                Vector3 originalScale = sprite.transform.localScale;
                float gravity = body.gravityScale;
                body.position = vortex.transform.position;
                body.linearVelocity = Vector2.zero;
                for (int tick = 0; tick < 5 && !parent.IsVortexRecycling; tick++)
                    yield return new WaitForFixedUpdate();
                Assert.That(parent.IsVortexRecycling, Is.True);
                Assert.That(body.simulated, Is.False);
                Assert.That(board.IsBoardResolved, Is.False);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(1));
                board.HandlePegHit(parent, vortex);
                Assert.That(parent.VortexReturnsUsed, Is.EqualTo(1));
                yield return new WaitForSeconds(.19f);
                Assert.That(sprite.enabled, Is.False);
                yield return new WaitWhile(() => parent.IsVortexRecycling);
                Assert.That(board.ActiveMarbles[0], Is.SameAs(parent));
                Assert.That(sprite.transform.localScale, Is.EqualTo(originalScale));
                Assert.That(sprite.enabled && body.simulated, Is.True);
                Assert.That(body.gravityScale, Is.EqualTo(gravity));
                Assert.That(body.linearVelocity.y, Is.LessThan(0f));
                Assert.That(parent.SplitGeneration, Is.Zero);
                Vector2 firstDrop = body.position;

                var split = board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>();
                board.HandlePegHit(parent, split);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(2));
                var child = board.ActiveMarbles[1];
                Assert.That(child.VortexReturnsUsed, Is.EqualTo(1));
                board.HandlePegHit(parent, vortex);
                board.HandlePegHit(child, vortex);
                Assert.That(parent.IsVortexRecycling && child.IsVortexRecycling, Is.True);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(2));
                Assert.That(board.IsBoardResolved, Is.False);
                yield return new WaitWhile(() => parent.IsVortexRecycling || child.IsVortexRecycling);
                Assert.That(parent.VortexReturnsUsed, Is.EqualTo(2));
                Assert.That(child.VortexReturnsUsed, Is.EqualTo(2));
                Assert.That(parent.RemainingHitPoints, Is.EqualTo(1));
                Assert.That(child.RemainingHitPoints, Is.EqualTo(2));
                Assert.That(child.SplitGeneration, Is.EqualTo(1));
                Assert.That(body.position.x, Is.Not.EqualTo(firstDrop.x));
                Assert.That(Vector2.Distance(body.position, child.Marble.Body.position), Is.GreaterThan(.38f));
                Assert.That(retired, Is.Zero);
                board.HandlePegHit(parent, vortex);
                board.HandlePegHit(child, vortex);
                Assert.That(retired, Is.EqualTo(2));
                Assert.That(board.IsBoardResolved, Is.True);
                Assert.That(board.Ammo, Is.EqualTo(ammo));
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator VortexUsesSafeFallbackOrSettlesWhenBlocked()
        {
            foreach (bool blocked in new[] { false, true })
            {
                var settings = new V4PinballSettings();
                settings.vortexRecovery.dropZoneX = Vector2.one * settings.vortexRecovery.fallbackX;
                settings.vortexRecovery.randomDropAttempts = 0;
                var board = new V4PinballBoard(settings, null, 117);
                board.Build(null, false);
                try
                {
                    float unit = board.PlayfieldBounds.size.y / 954f;
                    Vector2 fallback = new Vector2((settings.vortexRecovery.fallbackX - 379.5f) * unit,
                        (543f - settings.vortexRecovery.dropZoneY) * unit);
                    if (blocked)
                    {
                        var obstacle = new GameObject("BlockedVortexFallback");
                        obstacle.transform.SetParent(board.Root, false);
                        obstacle.transform.position = fallback;
                        obstacle.AddComponent<BoxCollider2D>();
                    }
                    Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var marble), Is.True);
                    int ammo = board.Ammo;
                    var vortex = board.Root.Find("MarbleRecycleVortex").GetComponent<V4BoardPeg>();
                    board.HandlePegHit(marble, vortex);
                    yield return new WaitUntil(() => board.IsBoardResolved || !marble.IsVortexRecycling);
                    Assert.That(board.IsBoardResolved, Is.EqualTo(blocked));
                    if (!blocked)
                        Assert.That(marble.Marble.Body.position.x, Is.EqualTo(fallback.x).Within(.001f));
                    Assert.That(board.Ammo, Is.EqualTo(ammo));
                }
                finally { board.Dispose(); }
                yield return null;
            }
        }

        [Test]
        public void FourthGenerationStillDamagesButCannotSplit()
        {
            var settings = ForceSplitMultiplier(2);
            Assert.That(settings.maximumSplitGeneration, Is.EqualTo(4));
            var board = new V4PinballBoard(settings, null, 118);
            board.Build(null, false);
            try
            {
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                var peg = board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>();
                for (int generation = 1; generation <= 4; generation++)
                {
                    board.HandlePegHit(ball, peg);
                    Assert.That(board.ActiveMarbles.Count, Is.EqualTo(generation + 1));
                    ball = board.ActiveMarbles[generation];
                    Assert.That(ball.SplitGeneration, Is.EqualTo(generation));
                }
                board.HandlePegHit(ball, peg);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(5));
                var monster = board.Monsters[0];
                board.HandleMonsterHit(ball, monster);
                Assert.That(monster.CurrentHealth, Is.EqualTo(monster.MaximumHealth - 1));
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator DrainChargeIsAwardedOnceAfterEveryMarbleOfTheShotRetires()
        {
            var settings = ForceSplitMultiplier(5);
            settings.maximumActiveMarbles = 10;
            Assert.That(settings.drainAmmoReturnPercent, Is.EqualTo(10));
            var board = new V4PinballBoard(settings, null, 121);
            board.Build(null, false);
            try
            {
                var exit = board.Root.GetComponentInChildren<V4ExitOpening>();
                for (int shot = 0; shot < 4; shot++)
                {
                    float previousCharge = shot * .25f;
                    board.SetReloadProgress(1f);
                    Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out _), Is.True);

                    if (shot == 0)
                    {
                        var split = board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>();
                        for (int i = 0; i < board.ActiveMarbles.Count && board.ActiveMarbles.Count < 10; i++)
                            board.HandlePegHit(board.ActiveMarbles[i], split);
                        Assert.That(board.ActiveMarbles.Count, Is.EqualTo(10));
                    }

                    foreach (var ball in board.ActiveMarbles)
                        ball.Marble.Body.simulated = false;
                    int ammoBeforeDrain = board.Ammo;
                    while (board.ActiveMarbles.Count > 0)
                    {
                        var ball = board.ActiveMarbles[0];
                        int count = board.ActiveMarbles.Count;
                        var body = ball.Marble.Body;
                        body.position = exit.transform.position;
                        // Feed the actual exit callback so all ten balls can settle in a controlled order.
                        exit.SendMessage("OnTriggerEnter2D", ball.GetComponent<CircleCollider2D>());
                        Assert.That(board.CardCharge, Is.EqualTo(previousCharge));
                        for (int tick = 0; tick < 65 && board.ActiveMarbles.Count == count; tick++)
                            yield return new WaitForFixedUpdate();
                        Assert.That(board.ActiveMarbles.Count, Is.EqualTo(count - 1));
                        Assert.That(board.CardCharge, Is.EqualTo(count == 1 ? previousCharge + .25f : previousCharge));
                        // With seed 121 the fifth and sixth balls of the first ten roll 3 and 9.
                        int refunds = shot == 0 ? Mathf.Clamp(7 - count, 0, 2) : 0;
                        Assert.That(board.Ammo, Is.EqualTo(ammoBeforeDrain + refunds));
                    }
                }

                board.SetReloadProgress(1f);
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var cancelled), Is.True);
                Object.Destroy(cancelled.gameObject);
                yield return null;
                Assert.That(board.IsBoardResolved, Is.True);
                Assert.That(board.CardCharge, Is.EqualTo(1f));
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator SplitVolleyCapsAtFortyAndDrainsThroughBowl()
        {
            var settings = ForceSplitMultiplier(5);
            Assert.That(settings.maximumActiveMarbles, Is.EqualTo(40));
            var board = new V4PinballBoard(settings, null, 121);
            board.Build(null, false);
            var previousRandom = Random.state;
            Random.InitState(121);
            try
            {
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var parent), Is.True);
                float unit = board.PlayfieldBounds.size.y / 954f;
                float handoffX = (646f - 379.5f) * unit;
                for (int tick = 0; tick < 180 && parent.Marble.Body.position.x > handoffX; tick++)
                    yield return new WaitForFixedUpdate();
                Assert.That(parent.Marble.Body.position.x, Is.LessThanOrEqualTo(handoffX));
                yield return new WaitForFixedUpdate();
                parent.Marble.Body.position = new Vector2((346f - 379.5f) * unit, (543f - 1030f) * unit);
                parent.Marble.Body.linearVelocity = Vector2.down * 4f;
                var split = board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>();
                for (int index = 0; index < board.ActiveMarbles.Count && board.ActiveMarbles.Count < 40; index++)
                    board.HandlePegHit(board.ActiveMarbles[index], split);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(40));
                foreach (var ball in board.ActiveMarbles) board.HandlePegHit(ball, split);
                Assert.That(board.ActiveMarbles.Count, Is.EqualTo(40));

                int retired = 0;
                int peakUnresolved = board.UnresolvedMarbleCount;
                board.MarbleRetired += _ => retired++;
                for (int tick = 0; tick < 500 && !board.IsBoardResolved; tick++)
                {
                    yield return new WaitForFixedUpdate();
                    peakUnresolved = Mathf.Max(peakUnresolved, board.UnresolvedMarbleCount);
                }
                Assert.That(board.IsBoardResolved, Is.True);
                Assert.That(board.UnresolvedMarbleCount, Is.Zero);
                Assert.That(peakUnresolved, Is.EqualTo(40));
                // A flipper can send a marble back to a split peg after a slot has been freed.
                Assert.That(retired, Is.GreaterThanOrEqualTo(40));
                Debug.Log($"V4 split volley: peak unresolved={peakUnresolved}, total retired={retired}");
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var next), Is.True);
                Assert.That(next.SplitGeneration, Is.Zero);
            }
            finally
            {
                Random.state = previousRandom;
                board.Dispose();
            }
        }

        private static V4PinballSettings ForceSplitMultiplier(int multiplier)
        {
            return new V4PinballSettings
            {
                normalPegsOnly = false,
                splitX2Chance = multiplier == 2 ? 1f : 0f,
                splitX3Chance = multiplier == 3 ? 1f : 0f,
                splitX4Chance = multiplier == 4 ? 1f : 0f,
                splitX5Chance = multiplier == 5 ? 1f : 0f
            };
        }

        [UnityTest]
        public IEnumerator V4MonsterHitRestoresVisualPoseAndClearsFlashOnDeath()
        {
            var board = new V4PinballBoard(new V4PinballSettings { normalPegsOnly = false }, null, 117);
            board.Build(null, false);
            try
            {
                var monster = board.Monsters[0];
                var sprite = monster.transform.Find("Visual").GetComponent<SpriteRenderer>();
                var collider = monster.GetComponent<CircleCollider2D>();
                Vector3 logicalPosition = monster.transform.position;
                Vector3 restScale = sprite.transform.localScale;
                Vector3 restPosition = sprite.transform.localPosition;
                var properties = new MaterialPropertyBlock();
                float receivedDamage = 0f;
                board.MonsterDamaged += (_, amount) => receivedDamage += amount;

                monster.ApplyDamage(1, Vector2.right);
                sprite.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_HitFlash"), Is.EqualTo(.7f));
                Assert.That(sprite.transform.localScale.x, Is.GreaterThan(restScale.x));
                for (int index = 0; index < 10; index++) monster.ApplyDamage(1, Vector2.right);
                Assert.That(receivedDamage, Is.EqualTo(11));
                Assert.That(sprite.transform.localScale.x, Is.EqualTo(restScale.x * 1.035f).Within(.001f));
                Assert.That(monster.transform.position, Is.EqualTo(logicalPosition));
                Assert.That(collider.enabled, Is.True);

                yield return new WaitForSeconds(.23f);
                sprite.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_HitFlash"), Is.Zero);
                Assert.That(sprite.transform.localScale, Is.EqualTo(restScale));
                Assert.That(sprite.transform.localPosition, Is.EqualTo(restPosition));

                monster.ApplyDamage(1, Vector2.left);
                monster.ApplyDamage(monster.CurrentHealth, Vector2.left);
                sprite.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat("_HitFlash"), Is.Zero);
                Assert.That(sprite.transform.localScale, Is.EqualTo(restScale));
                Assert.That(monster.IsDefeated, Is.True);
                Assert.That(collider.enabled, Is.False);
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator V4BoardBuildsNormalAndSpecialPegsAndARealExitOpening()
        {
            GameObject parent = new GameObject("V4BoardTestRoot");
            V4PinballSettings settings = new V4PinballSettings { normalPegsOnly = false, startingAmmo = 3, maximumActiveMarbles = 4 };
            V4PinballBoard board = new V4PinballBoard(settings, null, 117);
            board.Build(parent.transform, false);

            V4BoardPeg[] pegs = board.Root.GetComponentsInChildren<V4BoardPeg>();
            Assert.That(pegs, Has.Length.EqualTo(26));
            int normalCount = 0;
            int inactiveCount = 0;
            int specialCount = 0;
            int nativeSizePegs = 0;
            foreach (V4BoardPeg peg in pegs)
            {
                if (peg.Kind == V4PegKind.Normal) normalCount++;
                else if (peg.Kind == V4PegKind.Inactive) inactiveCount++;
                else specialCount++;

                if (peg.Kind == V4PegKind.Normal || peg.Kind == V4PegKind.CardCharge ||
                    peg.Kind == V4PegKind.Lightning || peg.Kind == V4PegKind.Burn || peg.Kind == V4PegKind.Explosion)
                {
                    nativeSizePegs++;
                    SpriteRenderer renderer = peg.GetComponentInChildren<SpriteRenderer>();
                    int pixels = peg.Kind == V4PegKind.Normal ? 24 : 32;
                    Assert.That(renderer.sprite.rect.size, Is.EqualTo(new Vector2(pixels, pixels)), peg.name);
                    float pixelsPerWorldUnit = 954f / board.PlayfieldBounds.size.y;
                    Vector3 units = renderer.transform.lossyScale * pixels / renderer.sprite.pixelsPerUnit;
                    Assert.That(units.x * pixelsPerWorldUnit, Is.EqualTo(pixels).Within(.01f), peg.name);
                    Assert.That(units.y * pixelsPerWorldUnit, Is.EqualTo(pixels).Within(.01f), peg.name);
                    Assert.That(peg.GetComponent<CircleCollider2D>().radius, Is.EqualTo(Bumper2D.Radius), peg.name);
                }
            }
            int vortexCount = AssertRecycleVortexLayout(board).Count;
            Assert.That(nativeSizePegs, Is.EqualTo(23 - vortexCount));
            AssertNativeSpriteSize(board, board.Root.Find("AmmoPickupPeg").GetComponentInChildren<SpriteRenderer>(), new Vector2(38, 38));
            AssertNativeSpriteSize(board, board.Root.Find("CoinPickupPeg").GetComponentInChildren<SpriteRenderer>(), new Vector2(50, 52));
            AssertNativeSpriteSize(board, board.Root.Find("SplitMultiplier_X2").GetComponentInChildren<SpriteRenderer>(), new Vector2(43, 31));
            var vortex = board.Root.Find("MarbleRecycleVortex");
            var vortexArt = vortex.GetComponentInChildren<SpriteRenderer>();
            Assert.That(vortexArt.transform.localScale.x, Is.Zero);
            yield return new WaitWhile(() => board.IsRecycleVortexTransitioning);
            AssertNativeSpriteSize(board, vortexArt, new Vector2(59, 54));
            foreach (var (name, size) in new[]
            {
                ("ImpEnemySprite", new Vector2(72, 49)),
                ("SlimeEnemySprite", new Vector2(55, 48)),
                ("GhostEnemySprite", new Vector2(53, 58))
            })
            {
                Transform monster = board.Root.Find("V4Monster_" + name);
                AssertNativeSpriteSize(board, monster.Find("Visual").GetComponent<SpriteRenderer>(), size);
                SpriteRenderer[] bar = monster.Find("HealthBar").GetComponentsInChildren<SpriteRenderer>();
                AssertNativeSpriteSize(board, bar[0], new Vector2(56, 12));
                AssertNativeSpriteSize(board, bar[1], new Vector2(50, 6));
            }
            Assert.That(normalCount, Is.EqualTo(19 - vortexCount));
            Assert.That(inactiveCount, Is.Zero);
            Assert.That(specialCount, Is.EqualTo(7 + vortexCount));
            Assert.That(board.Monsters, Has.Count.EqualTo(3));
            V4ExitOpening opening = board.Root.GetComponentInChildren<V4ExitOpening>();
            Assert.That(opening, Is.Not.Null);
            Assert.That(opening.GetComponent<BoxCollider2D>().isTrigger, Is.True);

            var vortexCollider = vortex.GetComponent<CircleCollider2D>();
            Bounds originalBounds = vortexCollider.bounds;
            Quaternion originalArtRotation = vortexArt.transform.localRotation;
            yield return new WaitForSeconds(.12f);
            Assert.That(Quaternion.Angle(originalArtRotation, vortexArt.transform.localRotation), Is.GreaterThan(1f));
            Assert.That(vortexArt.transform.position, Is.EqualTo(originalBounds.center));
            Assert.That(vortexCollider.bounds, Is.EqualTo(originalBounds));

            board.Dispose();
            Object.Destroy(parent);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LauncherWaitsForTwoVortexReturnsFinalSwallowAndPendingBurn()
        {
            var host = new GameObject("V4NextRoundTest");
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            var board = new V4PinballBoard(ForceSplitMultiplier(2), null, 120);
            try
            {
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = panel;
                document.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/Toolkit/BattleV4/BattleScreenV4");
                var view = host.AddComponent<V4BattleUIController>();
                var hint = new GameObject("Hint", typeof(RectTransform));
                hint.transform.SetParent(host.transform, false);
                var legacy = host.AddComponent<GameplayUiView>();
                var screen = host.AddComponent<GameplayScreen>();
                const System.Reflection.BindingFlags PrivateInstance =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var hintField = typeof(GameplayUiView).GetField("_boardHintText", PrivateInstance);
                var hintType = hintField.FieldType.Assembly.GetType("TMPro.TextMeshProUGUI");
                hintField.SetValue(legacy, hint.AddComponent(hintType));
                typeof(GameplayScreen).GetField("uiView", PrivateInstance).SetValue(screen, legacy);
                typeof(GameplayScreen).GetField("v4Board", PrivateInstance).SetValue(screen, board);
                typeof(GameplayScreen).GetField("v4BattleUi", PrivateInstance).SetValue(screen, view);
                var evaluate = typeof(GameplayScreen).GetMethod("EvaluateV4Outcome", PrivateInstance);
                board.MarbleRetired += _ => evaluate.Invoke(screen, null);

                board.Build(null, false);
                var vortex = board.Root.Find("MarbleRecycleVortex");
                Vector3 vortexStart = vortex.position;
                V4BoardPeg previousHost = null;
                foreach (var peg in board.Root.GetComponentsInChildren<V4BoardPeg>(true))
                {
                    if (peg.Kind == V4PegKind.Normal && peg.transform.position == vortexStart)
                        previousHost = peg;
                }
                Assert.That(previousHost, Is.Not.Null);
                Assert.That(previousHost.gameObject.activeSelf, Is.False);
                var reserve = document.rootVisualElement.Q("ammo-reserve-stack");
                var loaded = board.Root.Find("V4LauncherFloor/V4LoadedMarble");
                Vector3 restingPosition = loaded.position;
                var vortexArt = vortex.GetComponentInChildren<SpriteRenderer>().transform;
                yield return new WaitWhile(() => board.IsRecycleVortexTransitioning);
                Vector3 restingVortexScale = vortexArt.localScale;
                float colliderRadius = vortex.GetComponent<CircleCollider2D>().radius;
                typeof(GameplayScreen).GetMethod("FireV4", PrivateInstance).Invoke(screen, new object[] { 0f });
                var parent = board.ActiveMarbles[0];
                board.HandlePegHit(parent, board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>());
                var child = board.ActiveMarbles[1];
                parent.Marble.Body.simulated = false;
                child.Marble.Body.simulated = false;

                yield return new WaitForSeconds(.40f);
                Assert.That(board.LauncherHasMarble, Is.False);
                Assert.That(reserve[4].style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(screen.CanLaunchPlayerMarble, Is.False);

                board.RecycleMarble(parent);
                Assert.That(board.LauncherHasMarble, Is.False);
                Assert.That(vortex.position, Is.EqualTo(vortexStart));
                Assert.That(previousHost.gameObject.activeSelf, Is.False);

                int ammoAfterLaunch = board.Ammo;
                var vortexPeg = vortex.GetComponent<V4BoardPeg>();
                int retirements = 0;
                board.MarbleRetired += _ => retirements++;
                for (int attempt = 1; attempt <= 2; attempt++)
                {
                    board.HandlePegHit(child, vortexPeg);
                    board.HandlePegHit(child, vortexPeg);
                    Assert.That(child.VortexReturnsUsed, Is.EqualTo(attempt));
                    child.Marble.Settle(1f); // Stale callback during the suspended part of the shot.
                    float deadline = Time.time + 1f;
                    while (child.IsVortexRecycling && Time.time < deadline)
                    {
                        Assert.That(board.UnresolvedMarbleCount, Is.EqualTo(1));
                        Assert.That(screen.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.PlayerLaunch));
                        Assert.That(board.LauncherHasMarble || screen.CanLaunchPlayerMarble, Is.False);
                        yield return null;
                    }
                    Assert.That(child.IsVortexRecycling, Is.False);
                    Assert.That(board.ActiveMarbles[0], Is.SameAs(child));
                    Assert.That(child.Marble.Body.simulated, Is.True);
                    Assert.That(child.SplitGeneration, Is.EqualTo(1));
                    Assert.That(retirements, Is.Zero);
                }
                var burning = board.Monsters[0];
                float health = burning.CurrentHealth;
                burning.ApplyBurn(1, 2, .12f);
                board.HandlePegHit(child, vortexPeg);
                Assert.That(retirements, Is.EqualTo(1));
                Assert.That(board.Ammo, Is.EqualTo(ammoAfterLaunch));
                Assert.That(board.UnresolvedMarbleCount, Is.Zero);
                Assert.That(board.IsBoardResolved, Is.False);
                Assert.That(screen.CurrentTurn, Is.EqualTo(GameplayScreen.CombatTurn.PlayerLaunch));
                Assert.That(board.LauncherHasMarble || screen.CanLaunchPlayerMarble, Is.False);
                yield return new WaitUntil(() => board.LauncherHasMarble);
                Assert.That(burning.CurrentHealth, Is.EqualTo(health - 2f));
                Assert.That(board.LauncherHasMarble, Is.True);
                Assert.That(vortex.position, Is.EqualTo(vortexStart));
                Assert.That(previousHost.gameObject.activeSelf, Is.False);
                Assert.That(reserve[3].style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(reserve[4].style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(loaded.position.y - restingPosition.y, Is.EqualTo(50f * board.PlayfieldBounds.size.y / 954f).Within(.001f));

                float startedAt = Time.time;
                float disappearPeak = 0f;
                while (vortex.position == vortexStart && Time.time - startedAt < .8f)
                {
                    Assert.That(screen.CanLaunchPlayerMarble, Is.False);
                    disappearPeak = Mathf.Max(disappearPeak, vortexArt.localScale.x / restingVortexScale.x);
                    yield return null;
                }
                Assert.That(Time.time - startedAt, Is.EqualTo(.5f).Within(.10f));
                Assert.That(disappearPeak, Is.InRange(1.15f, 1.201f));
                Assert.That(vortexArt.localScale.x, Is.EqualTo(0f).Within(.02f));
                Assert.That(vortex.position, Is.Not.EqualTo(vortexStart));
                Assert.That(previousHost.gameObject.activeSelf, Is.True);
                AssertRecycleVortexLayout(board);
                Assert.That(loaded.position, Is.EqualTo(restingPosition));

                float appearPeak = 0f;
                while (board.IsRecycleVortexTransitioning && Time.time - startedAt < 1.3f)
                {
                    Assert.That(screen.CanLaunchPlayerMarble, Is.False);
                    appearPeak = Mathf.Max(appearPeak, vortexArt.localScale.x / restingVortexScale.x);
                    yield return null;
                }
                Assert.That(Time.time - startedAt, Is.EqualTo(1f).Within(.12f));
                Assert.That(appearPeak, Is.InRange(1.15f, 1.201f));
                Assert.That(vortexArt.localScale, Is.EqualTo(restingVortexScale));
                Assert.That(vortex.GetComponent<CircleCollider2D>().radius, Is.EqualTo(colliderRadius));
                yield return null;
                Assert.That(screen.CanLaunchPlayerMarble, Is.True);
            }
            finally
            {
                board.Dispose();
                Object.Destroy(host);
                Object.Destroy(panel);
            }
        }

        [UnityTest]
        public IEnumerator ReserveChannelReflectsAvailableAmmo()
        {
            var host = new GameObject("V4ReserveTest");
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            var board = new V4PinballBoard(new V4PinballSettings { normalPegsOnly = false }, null, 120);
            try
            {
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = panel;
                document.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/Toolkit/BattleV4/BattleScreenV4");
                var view = host.AddComponent<V4BattleUIController>();
                var channel = document.rootVisualElement.Q("launcher-channel-background");
                Assert.That(channel.Q<Label>(), Is.Null);
                var stack = channel.Q("ammo-reserve-stack");
                void Check(int count)
                {
                    Assert.That(stack.childCount, Is.EqualTo(5));
                    for (int i = 0; i < stack.childCount; i++)
                        Assert.That(stack[i].style.display.value, Is.EqualTo(i < count ? DisplayStyle.Flex : DisplayStyle.None));
                }
                board.AmmoChanged += ammo => view.SetAmmo(ammo, board.LauncherHasMarble);
                board.Build(null, false);
                Check(5);
                Assert.That(board.Ammo, Is.EqualTo(6));
                V4MarbleState ball = null;
                for (int remaining = 5; remaining >= 0; remaining--)
                {
                    Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out ball), Is.True);
                    Assert.That(board.Ammo, Is.EqualTo(remaining));
                    Assert.That(board.LauncherHasMarble, Is.False);
                    Check(remaining);
                    if (remaining > 0)
                    {
                        board.RecycleMarble(ball);
                        board.SetReloadProgress(0f);
                        view.SetAmmo(board.Ammo, board.LauncherHasMarble);
                        Check(remaining - 1);
                    }
                }
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out _), Is.False);
                var ammoPeg = board.Root.Find("AmmoPickupPeg").GetComponent<V4BoardPeg>();
                board.HandlePegHit(ball, ammoPeg);
                board.HandlePegHit(ball, ammoPeg);
                Assert.That(board.Ammo, Is.EqualTo(1));
                Assert.That(ammoPeg.Kind, Is.EqualTo(V4PegKind.Normal));
                Assert.That(ammoPeg.GetComponent<PolygonCollider2D>().enabled, Is.True);
                AssertNativeSpriteSize(board, ammoPeg.GetComponentInChildren<SpriteRenderer>(), new Vector2(24, 24));

                var coinPeg = board.Root.Find("CoinPickupPeg").GetComponent<V4BoardPeg>();
                int goldBefore = board.Gold;
                board.HandlePegHit(ball, coinPeg);
                int goldAfter = board.Gold;
                board.HandlePegHit(ball, coinPeg);
                Assert.That(goldAfter - goldBefore, Is.InRange(1, 3));
                Assert.That(board.Gold, Is.EqualTo(goldAfter));
                Assert.That(coinPeg.Kind, Is.EqualTo(V4PegKind.Normal));
                Assert.That(coinPeg.GetComponent<PolygonCollider2D>().enabled, Is.True);
                AssertNativeSpriteSize(board, coinPeg.GetComponentInChildren<SpriteRenderer>(), new Vector2(24, 24));
                Check(1);
                board.ApplyCard(V4CardId.Ammo);
                Check(board.Ammo);
                yield return null;
                yield return null;
                Assert.That(stack[0].worldBound.center.y, Is.GreaterThan(stack[1].worldBound.center.y));
                Assert.That(channel.worldBound.Contains(stack[0].worldBound.center), Is.True);
            }
            finally
            {
                board.Dispose();
                Object.Destroy(host);
                Object.Destroy(panel);
            }
        }

        [UnityTest]
        public IEnumerator BottomBowlKeepsBallsInsideAndGuidesThemToExitFromEitherSide()
        {
            foreach (bool left in new[] { true, false })
            {
                var board = new V4PinballBoard(new V4PinballSettings { normalPegsOnly = false }, null, 138);
                board.Build(null, false);
                try
                {
                    Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball), Is.True);
                    float unit = board.PlayfieldBounds.size.y / 954f;
                    // Let the normal launch guide hand off before exercising the lower arc.
                    float handoffX = (646f - 379.5f) * unit;
                    for (int i = 0; i < 180 && ball.Marble.Body.position.x > handoffX; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(ball.Marble.Body.position.x, Is.LessThanOrEqualTo(handoffX));
                    yield return new WaitForFixedUpdate();
                    ball.Marble.Body.position = new Vector2(((left ? 78f : 615f) - 379.5f) * unit, (543f - 948f) * unit);
                    ball.Marble.Body.linearVelocity = Vector2.down * 6f;
                    float retiredY = 0f;
                    Bounds exitArt = board.Root.GetComponentInChildren<V4ExitOpening>().GetComponentInChildren<SpriteRenderer>().bounds;
                    board.MarbleRetired += item => retiredY = item.Marble.Body.position.y;
                    for (int i = 0; i < 350 && !board.IsBoardResolved; i++) yield return new WaitForFixedUpdate();
                    Assert.That(board.IsBoardResolved, Is.True, left ? "left arc" : "right arc");
                    Assert.That(retiredY, Is.EqualTo(exitArt.min.y - 19f * unit).Within(.01f));
                }
                finally { board.Dispose(); }
            }
        }

        [UnityTest]
        public IEnumerator BottomExitMatchesDesignAndCollectsFallingMarble()
        {
            var settings = new V4PinballSettings { normalPegsOnly = false, startingAmmo = 1, drainAmmoReturnPercent = 100 };
            var board = new V4PinballBoard(settings, null, 138);
            board.Build(null, false);
            try
            {
                var exit = board.Root.GetComponentInChildren<V4ExitOpening>();
                var visual = exit.GetComponentInChildren<SpriteRenderer>();
                float unit = board.PlayfieldBounds.size.y / 954f;
                Assert.That(visual.bounds.size.x / unit, Is.EqualTo(188f).Within(.1f));
                Assert.That(visual.bounds.size.y / unit, Is.EqualTo(63f).Within(.1f));
                Assert.That(379.5f + visual.bounds.min.x / unit, Is.EqualTo(252f).Within(.1f));
                Assert.That(543f - visual.bounds.max.y / unit, Is.EqualTo(1068f).Within(.1f));
                Assert.That(board.CaptureBounds.min.y, Is.LessThan(visual.bounds.min.y));
                board.TryLaunch(MarbleCatalog.Normal, 12f, out var ball);
                // Drop through the existing bowl gap, above the former off-screen cutoff.
                ball.Marble.Body.position = new Vector2(0f, -6f);
                ball.Marble.Body.linearVelocity = Vector2.down * 12f;
                float retiredY = 0f;
                board.MarbleRetired += item => retiredY = item.Marble.Body.position.y;
                for (int i = 0; i < 60 && ball.Marble.Body.simulated; i++) yield return new WaitForFixedUpdate();
                Assert.That(ball.Marble.Body.simulated, Is.False);
                Assert.That(board.IsBoardResolved, Is.False, "The marble remains active while it sinks.");
                Assert.That(board.Ammo, Is.Zero);
                int ammoAtRetirement = -1;
                board.MarbleRetired += _ => ammoAtRetirement = board.Ammo;
                exit.SendMessage("OnTriggerEnter2D", ball.GetComponent<CircleCollider2D>());
                var marbleArt = ball.GetComponentInChildren<SpriteRenderer>();
                Assert.That(marbleArt.sharedMaterial.shader.name, Is.EqualTo("PinballRoguelite/V4MarbleExit"));
                float startY = ball.transform.position.y;
                yield return new WaitForSeconds(.07f);
                Assert.That(ball.transform.position.y, Is.LessThan(startY));
                for (int i = 0; i < 60 && !board.IsBoardResolved; i++) yield return new WaitForFixedUpdate();
                Assert.That(board.IsBoardResolved, Is.True);
                Assert.That(retiredY, Is.EqualTo(visual.bounds.min.y - 19f * unit).Within(.01f));
                Assert.That(ammoAtRetirement, Is.EqualTo(1));
                Assert.That(board.Ammo, Is.EqualTo(1));
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ChargeFeedbackDarkensButtonAndCompressesSlotFromTheBottom()
        {
            var host = new GameObject("V4ChargeUITest");
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            try
            {
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = panel;
                document.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/Toolkit/BattleV4/BattleScreenV4");
                var view = host.AddComponent<V4BattleUIController>();
                var tree = document.rootVisualElement;
                var art = tree.Q("ammo-reserve-slot-background");
                var overlay = tree.Q("launch-charge-overlay");
                yield return null;
                yield return null;
                Assert.That(art.parent.layout.y, Is.EqualTo(776f).Within(.1f));
                Assert.That(art.parent.layout.yMax, Is.EqualTo(951f).Within(.1f));
                Rect rest = art.worldBound;
                Assert.That(rest.height, Is.GreaterThan(0f));
                Assert.That(overlay.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(view.SetLaunchCharge(true, 50f), Is.EqualTo(59.5f).Within(.01f));
                yield return null;
                yield return null;
                Assert.That(overlay.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(overlay.resolvedStyle.opacity, Is.EqualTo(.4f).Within(.001f));
                Assert.That(overlay.resolvedStyle.unityBackgroundImageTintColor, Is.EqualTo(Color.black));
                Assert.That(overlay.pickingMode, Is.EqualTo(PickingMode.Ignore));
                Assert.That(art.worldBound.height, Is.EqualTo(rest.height * .66f).Within(.1f));
                Assert.That(view.SetLaunchCharge(true, 100f), Is.EqualTo(119f).Within(.01f));
                yield return null;
                yield return null;
                Assert.That(art.worldBound.height, Is.EqualTo(rest.height * .32f).Within(.1f));
                Assert.That(art.worldBound.yMax, Is.EqualTo(rest.yMax).Within(.1f));
                view.SetLaunchCharge(false);
                yield return new WaitForSecondsRealtime(.25f);
                yield return null;
                Assert.That(overlay.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(art.worldBound.height, Is.EqualTo(rest.height).Within(.1f));
            }
            finally
            {
                Object.Destroy(host);
                Object.Destroy(panel);
            }
        }

        [UnityTest]
        public IEnumerator RightLaneLaunchFollowsLoadedMarbleAtAllChargeLevels()
        {
            V4PinballBoard board = new V4PinballBoard(new V4PinballSettings { normalPegsOnly = false }, null, 119);
            board.Build(null, false);
            var charge = new LaunchPhysicsSettings();
            try
            {
                Transform loaded = board.Root.Find("V4LauncherFloor/V4LoadedMarble");
                Vector2 rest = loaded.position;
                float unit = board.PlayfieldBounds.size.y / 954f;
                board.SetReloadProgress(0f);
                Assert.That((loaded.position.y - rest.y) / unit, Is.EqualTo(50f).Within(.01f));
                board.SetReloadProgress(.5f);
                Assert.That((loaded.position.y - rest.y) / unit, Is.EqualTo(37.5f).Within(.01f));
                board.SetReloadProgress(1f);
                foreach (float percent in new[] { 100f, 50f, 0f })
                {
                    board.SetLauncherLoaded(true);
                    Assert.That((Vector2)loaded.position, Is.EqualTo(rest));
                    board.SetLauncherTravel(119f * percent / 100f);
                    Vector2 releasePosition = loaded.position;
                    Assert.That(board.TryLaunch(MarbleCatalog.Normal, charge.EvaluateImpulse(percent), out var ball), Is.True);
                    var body = ball.Marble.Body;
                    Assert.That((body.position - releasePosition).magnitude, Is.LessThan(.001f));
                    float pixelsPerUnit = 954f / board.PlayfieldBounds.size.y;
                    Assert.That(379.5f + body.position.x * pixelsPerUnit, Is.EqualTo(701f).Within(.1f));
                    Assert.That(543f - body.position.y * pixelsPerUnit, Is.EqualTo(759f + 119f * percent / 100f).Within(.1f));
                    bool reachedMouth = false;
                    bool enteredBoard = false;
                    for (int step = 0; step < 150; step++)
                    {
                        yield return new WaitForFixedUpdate();
                        Assert.That(ball != null && ball.Marble.IsActive, Is.True);
                        float x = 379.5f + body.position.x * pixelsPerUnit;
                        float y = 543f - body.position.y * pixelsPerUnit;
                        if (y <= 150f) reachedMouth = true;
                        if (!reachedMouth) Assert.That(x, Is.InRange(681f, 721f));
                        if (reachedMouth && x < 646f) { enteredBoard = true; break; }
                    }
                    Assert.That(enteredBoard, Is.True, $"Charge {percent}% failed to enter above the inner rail");
                    board.RecycleMarble(ball);
                    yield return null;
                }
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ChargedLaunchCoversThreeRegionsThroughThePhysicalExit()
        {
            float[] charges = { 0f, .25f, .5f, .75f, 1f };
            string[] regions = { "Right", "Right", "Middle", "Left", "Left" };
            foreach (string layout in new[] { "lane and rim", "normal pegs", "special pegs and monsters" })
            {
                var board = new V4PinballBoard(new V4PinballSettings
                {
                    normalPegsOnly = layout != "special pegs and monsters",
                    debugChargeTrajectory = true,
                    startingAmmo = 12
                }, null, 119);
                board.Build(null, false);
                try
                {
                    if (layout != "special pegs and monsters")
                    {
                        foreach (V4BoardPeg peg in board.Root.GetComponentsInChildren<V4BoardPeg>())
                            if (layout == "lane and rim" || peg.Kind != V4PegKind.Normal)
                                peg.gameObject.SetActive(false);
                    }
                    float unit = board.PlayfieldBounds.size.y / 954f;
                    float sampleY = (543f - 176f) * unit;
                    for (int i = 0; i < charges.Length; i++)
                    {
                        float firstX = 0f;
                        for (int trial = 0; trial < 2; trial++)
                        {
                            float charge = charges[i];
                            board.SetReloadProgress(1f);
                            board.SetLauncherTravel(layout == "lane and rim" ? 0f : 119f * charge);
                            Vector2 origin = board.Root.Find("V4LauncherFloor/V4LoadedMarble").position;
                            int ammo = board.Ammo;
                            Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, charge, out var shot), Is.True);
                            Rigidbody2D body = shot.Marble.Body;
                            Assert.That(body.position, Is.EqualTo(origin));
                            Assert.That(board.Ammo, Is.EqualTo(ammo - 1));
                            Vector2 initial = body.linearVelocity;
                            Vector2 previous = origin;
                            float? designX = null;
                            for (int tick = 0; tick < 125 && shot.Marble.IsActive; tick++)
                            {
                                yield return new WaitForFixedUpdate();
                                Vector2 current = body.position;
                                if (shot.HasExitedLauncher && previous.y > sampleY && current.y <= sampleY)
                                {
                                    float x = Mathf.Lerp(previous.x, current.x, Mathf.InverseLerp(previous.y, current.y, sampleY));
                                    designX = 379.5f + x / unit;
                                    break;
                                }
                                previous = current;
                            }
                            Assert.That(designX, Is.Not.Null, $"{layout}, charge {charge:P0} missed entry sample");
                            float xAtEntry = designX.Value;
                            string region = xAtEntry < 27f + 640f / 3f ? "Left" : xAtEntry < 27f + 1280f / 3f ? "Middle" : "Right";
                            Debug.Log($"[V4ChargeTest] {layout}; {charge:P0} #{trial + 1}: initial={initial:F2}; exit={shot.LauncherExitVelocity:F2}; x={xAtEntry:F1}px; {region}");
                            Assert.That(region, Is.EqualTo(regions[i]), $"{layout}, charge {charge:P0}, x={xAtEntry:F1}");
                            if (trial == 0) firstX = xAtEntry;
                            else Assert.That(xAtEntry, Is.EqualTo(firstX).Within(12f));
                            board.RecycleMarble(shot);
                            yield return null;
                        }
                    }
                }
                finally { board.Dispose(); }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator LauncherGateBlocksFastBoardSideReturn()
        {
            var board = new V4PinballBoard(new V4PinballSettings { normalPegsOnly = false }, null, 142);
            board.Build(null, false);
            try
            {
                var gate = board.Root.Find("LauncherOneWayGate");
                Assert.That(gate.GetComponentInChildren<SpriteRenderer>().sprite.name, Is.EqualTo("LauncherOneWayGate"));
                board.TryLaunch(MarbleCatalog.Normal, 12f, out var state);
                var body = state.Marble.Body;
                // Send a ball back toward the lane from the board-facing side.
                body.position = (Vector2)gate.position + Vector2.left * 1.2f;
                body.gravityScale = 0f;
                body.linearVelocity = Vector2.right * 35f;
                bool bounced = false;
                for (int step = 0; step < 8; step++)
                {
                    yield return new WaitForFixedUpdate();
                    Assert.That(body.position.x, Is.LessThan(gate.position.x));
                    if (body.linearVelocity.x <= 0f) { bounced = true; break; }
                }
                Assert.That(bounced, Is.True);
            }
            finally { board.Dispose(); }
        }

        [UnityTest]
        public IEnumerator LoadedLaunchedAndSplitMarblesUseThePsdSprite()
        {
            var board = new V4PinballBoard(new V4PinballSettings { normalPegsOnly = false }, null, 120);
            board.Build(null, false);
            try
            {
                var sprite = Resources.Load<Sprite>("UI/Battle/V4/Layers/LauncherLoadedMarble");
                Assert.That(sprite, Is.Not.Null);
                Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(38, 38)));
                var loaded = board.Root.Find("V4LauncherFloor/V4LoadedMarble").GetComponent<SpriteRenderer>();
                Assert.That(loaded.sprite, Is.SameAs(sprite));
                Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out var first), Is.True);
                Assert.That(loaded.enabled, Is.False);
                board.HandlePegHit(first, board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>());
                Assert.That(board.ActiveMarbles.Count, Is.GreaterThan(1));
                foreach (var ball in board.ActiveMarbles)
                {
                    var visual = ball.GetComponentInChildren<SpriteRenderer>();
                    Assert.That(visual.sprite, Is.SameAs(sprite));
                    Assert.That(visual.transform.lossyScale, Is.EqualTo(loaded.transform.lossyScale));
                    Assert.That(ball.GetComponent<CircleCollider2D>().radius, Is.EqualTo(.19f).Within(.0001f));
                }
            }
            finally { board.Dispose(); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator V4LaunchConsumesOnlyBaseAmmoAndRecycleFreesTheActiveMarble()
        {
            GameObject parent = new GameObject("V4AmmoTestRoot");
            V4PinballSettings settings = new V4PinballSettings { normalPegsOnly = false, startingAmmo = 2, maximumActiveMarbles = 4 };
            V4PinballBoard board = new V4PinballBoard(settings, null, 118);
            board.Build(parent.transform, false);

            Assert.That(board.TryLaunch(MarbleCatalog.Normal, 12f, out V4MarbleState first), Is.True);
            Assert.That(board.Ammo, Is.EqualTo(1));
            Assert.That(board.ActiveMarbles.Count, Is.EqualTo(1));
            board.RecycleMarble(first);
            yield return null;
            Assert.That(board.ActiveMarbles.Count, Is.Zero);
            Assert.That(board.Ammo, Is.EqualTo(1), "Recycling a ball must not consume another reserve ammo.");

            board.Dispose();
            Object.Destroy(parent);
            yield return null;
        }
    }
}
