using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    internal sealed class InvalidBoardLayoutException : InvalidOperationException
    {
        internal InvalidBoardLayoutException(string message) : base(message) { }
    }

    public sealed partial class V4PinballBoard
    {
        // The V1 grid already excludes the launch lane, top entry, lower bowl and flippers.
        // Keep the hidden supports of active vortices so they can move again next shot.
        private void SelectLevelPegs(BattleLevel level)
        {
            var candidates = new List<Transform>();
            foreach (Transform slot in ordinaryPegSlots)
                if (slot.gameObject.activeSelf && SafeSocket(slot.position, 12f) &&
                    HasMonsterClearance(slot.position, 12f * WorldUnitsPerDesignPixel))
                    candidates.Add(slot);

            var rng = new System.Random(level.LayoutSeed ^ 0x5721);
            var chosen = new List<Transform>();
            var best = new List<Transform>();
            float spacing = level.MinimumSpacing * WorldUnitsPerDesignPixel;
            for (int attempt = 0; attempt < level.Attempts && best.Count < level.PegCount; attempt++)
            {
                chosen.Clear();
                for (int i = candidates.Count - 1; i >= 0 && chosen.Count < level.PegCount; i--)
                {
                    int j = rng.Next(i + 1);
                    (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
                    Transform candidate = candidates[i];
                    bool free = true;
                    foreach (Transform other in chosen)
                        if ((candidate.position - other.position).sqrMagnitude < spacing * spacing)
                        {
                            free = false;
                            break;
                        }
                    if (free) chosen.Add(candidate);
                }
                if (chosen.Count <= best.Count) continue;
                best.Clear();
                best.AddRange(chosen);
            }

            if (best.Count < level.PegCount)
            {
                // Deterministic coarse V1 lattice if all random samples run out of space.
                // Intersect with currently free seats and recheck the requested minimum spacing.
                int[] safeOrder = { 1, 3, 5, 12, 14, 16, 23, 28, 34, 39, 45, 47, 49 };
                chosen.Clear();
                foreach (int id in safeOrder)
                {
                    Transform slot = candidates.Find(item => layoutSlots[item] == id);
                    if (slot == null || chosen.Exists(item => (item.position - slot.position).sqrMagnitude < spacing * spacing)) continue;
                    chosen.Add(slot);
                    if (chosen.Count == level.PegCount) break;
                }
                if (chosen.Count > best.Count) best = chosen;
                Debug.LogWarning($"[Level {level.LevelId}] Spacing/capacity limit. Keeping {best.Count}/{level.PegCount} verified V1 sockets.");
            }

            for (int i = ordinaryPegSlots.Count - 1; i >= 0; i--)
            {
                Transform slot = ordinaryPegSlots[i];
                if (recycleVortexSlots.Contains(slot) || best.Contains(slot)) continue;
                ordinaryPegSlots.RemoveAt(i);
                layoutSlots.Remove(slot);
                slot.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(slot.gameObject);
            }

            ValidateLayout(level, best);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var log = new System.Text.StringBuilder($"[Level {level.LevelId}] v{level.GeneratorVersion} seed={level.LayoutSeed} pegs={best.Count}");
            foreach (var slot in best) log.Append(' ').Append(slot.position.ToString("F2"));
            log.Append($" enemies={monsters.Count}");
            foreach (var monster in monsters) log.Append(' ').Append(monster.name).Append(monster.transform.position.ToString("F2"));
            Debug.Log(log.ToString());
#endif
        }

        private bool SafeSocket(Vector2 world, float radiusPixels)
        {
            Vector2 design = new Vector2(379.5f + world.x / WorldUnitsPerDesignPixel, 543f - world.y / WorldUnitsPerDesignPixel);
            if (design.x - radiusPixels < 31 || design.x + radiusPixels > 659 ||
                design.y - radiusPixels < 160 || design.y + radiusPixels > 957) return false;
            float sweep = Mathf.Abs(rotatingSlash.offset.x) + rotatingSlash.size.x * .5f;
            return Vector2.Distance(world, rotatingSlash.transform.position) > sweep + radiusPixels * WorldUnitsPerDesignPixel;
        }

        private void ValidateLayout(BattleLevel level, List<Transform> selected)
        {
            var circles = new List<(Vector2 center, float radius)>();
            bool legal = monsters.Count > 0 && selected.Count <= level.PegCount;
            foreach (V4Monster monster in monsters)
                Check(monster.transform.position, V4Monster.CollisionRadius * monster.transform.localScale.x);
            foreach (V4BoardPeg peg in Root.GetComponentsInChildren<V4BoardPeg>())
                Check(peg.transform.position, peg.Kind == V4PegKind.Normal ? 12f * WorldUnitsPerDesignPixel : Bumper2D.Radius);
            if (!legal) throw new InvalidBoardLayoutException($"[Level {level.LevelId}] Invalid V1 protected socket or overlap (seed {level.LayoutSeed}).");

            void Check(Vector2 position, float radius)
            {
                legal &= SafeSocket(position, radius / WorldUnitsPerDesignPixel);
                foreach (var other in circles)
                    legal &= Vector2.Distance(position, other.center) > radius + other.radius;
                circles.Add((position, radius));
            }
        }
    }
}
