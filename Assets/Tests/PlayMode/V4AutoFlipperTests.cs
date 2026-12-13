using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PinballRoguelite.Tests
{
    public sealed class V4AutoFlipperTests
    {
        public enum Scenario { LeftMiddle, RightTip, LeftPivot, LeftMultiball }

        [UnityTest]
        public IEnumerator AutomaticallyLiftsAndReturnsUsingPhysics(
            [Values(Scenario.LeftMiddle, Scenario.RightTip, Scenario.LeftPivot, Scenario.LeftMultiball)] Scenario scenario)
        {
            const float unit = 12.4f / 954f;
            bool right = scenario == Scenario.RightTip;
            float localX = scenario == Scenario.LeftPivot ? 12f : right ? -111f : 65f;
            float liftSign = right ? -1f : 1f;
            var settings = new V4PinballSettings { normalPegsOnly = false, splitX2Chance = 1f, splitX3Chance = 0f,
                splitX4Chance = 0f, splitX5Chance = 0f };
            var board = new V4PinballBoard(settings, null, 453);
            board.Build(null, false);
            try
            {
                Assert.That(board.TryLaunchCharged(MarbleCatalog.Normal, .5f, out var marble), Is.True);
                for (int i = 0; i < 180 && !marble.HasExitedLauncher; i++)
                    yield return new WaitForFixedUpdate();
                Assert.That(marble.HasExitedLauncher, Is.True);

                var root = board.Root.Find(right ? "AutoFlipper_Right" : "AutoFlipper_Left");
                var flipper = root.GetComponentInChildren<AutoFlipper2D>();
                var body = flipper.GetComponent<Rigidbody2D>();
                var other = board.Root.Find(right ? "AutoFlipper_Left" : "AutoFlipper_Right")
                    .GetComponentInChildren<AutoFlipper2D>();
                Vector2 pivot = root.position;
                float idle = body.rotation;
                Vector2 release = root.TransformPoint(new Vector3(localX, 54f) * unit);

                if (scenario == Scenario.LeftMultiball)
                {
                    var split = board.Root.Find("SplitMultiplier_X2").GetComponent<V4BoardPeg>();
                    board.HandlePegHit(marble, split);
                    Assert.That(board.ActiveMarbles.Count, Is.EqualTo(2));
                    Rigidbody2D child = board.ActiveMarbles[1].Marble.Body;
                    child.position = root.TransformPoint(new Vector3(localX + 45f, 58f) * unit);
                    child.linearVelocity = Vector2.down * 5f;
                }
                marble.Marble.Body.position = release;
                marble.Marble.Body.linearVelocity = Vector2.down * 5f;
                int ammo = board.Ammo;
                float highestSpeed = 0f;
                float maxLift = 0f;
                bool checkedCooldown = false;
                for (int tick = 0; tick < 35; tick++)
                {
                    yield return new WaitForFixedUpdate();
                    maxLift = Mathf.Max(maxLift, Mathf.DeltaAngle(idle, body.rotation) * liftSign);
                    if (marble.Marble.IsActive)
                        highestSpeed = Mathf.Max(highestSpeed, marble.Marble.Body.linearVelocity.y);

                    if (scenario == Scenario.LeftMultiball && !checkedCooldown &&
                        flipper.CurrentState == "Cooling" && marble.Marble.IsActive)
                    {
                        checkedCooldown = true;
                        marble.Marble.Body.position = release;
                        marble.Marble.Body.linearVelocity = Vector2.down * 5f;
                        for (int check = 0; check < 8; check++) yield return new WaitForFixedUpdate();
                        Assert.That(flipper.StrokeCount, Is.EqualTo(1), "A new approach during cooldown must not swing.");
                        if (marble.Marble.IsActive)
                            marble.Marble.Body.position = root.TransformPoint(new Vector3(0f, -70f) * unit);
                    }
                }
                Debug.Log($"AutoFlipper {scenario}: lift={maxLift:F1}, upwardSpeed={highestSpeed:F2}, strokes={flipper.StrokeCount}, physicalHits={flipper.PhysicalLaunchCount}");
                Assert.That(maxLift, Is.InRange(28f, 33f));
                Assert.That(flipper.StrokeCount, Is.EqualTo(1));
                Assert.That(other.StrokeCount, Is.Zero);
                Assert.That(Vector2.Distance(body.position, pivot), Is.LessThan(.025f));
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(idle, body.rotation)), Is.LessThan(.7f));
                Assert.That(board.Ammo, Is.EqualTo(ammo));

                if (scenario != Scenario.LeftPivot)
                {
                    Assert.That(highestSpeed, Is.GreaterThan(3f), "The paddle should lift the marble above the passive bounce speed.");
                    Assert.That(flipper.PhysicalLaunchCount, Is.GreaterThan(0));
                }
                if (scenario == Scenario.LeftMultiball)
                {
                    Assert.That(checkedCooldown, Is.True);
                    Assert.That(flipper.PhysicalLaunchCount, Is.EqualTo(2));
                }
            }
            finally { board.Dispose(); }
        }
    }
}
