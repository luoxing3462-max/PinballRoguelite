using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace PinballRoguelite.Tests
{
    public sealed class HomeBearBackgroundTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo Phase = typeof(BearPatternElement).GetField("phase", Private);
        private static readonly MethodInfo Advance = typeof(BearPatternElement).GetMethod("Advance", Private);

        [UnityTest]
        public IEnumerator HomeBackgroundScrollsAndPausesWithoutBlockingButtons()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null;
            var game = Object.FindFirstObjectByType<GameRoot>();
            var tree = game.CurrentScreen.GetComponent<UIDocument>().rootVisualElement;
            var pattern = tree.Q<BearPatternElement>("Home_Background_BearPattern");
            Assert.That(pattern, Is.Not.Null);
            Assert.That(pattern.Settings, Is.Not.Null);
            var settings = pattern.Settings;
            Assert.That(settings.texture.width, Is.EqualTo(83));
            Assert.That(settings.texture.height, Is.EqualTo(68));
            Assert.That(settings.opacity, Is.EqualTo(.05f));
            Assert.That(settings.iconWidth, Is.EqualTo(80f));
            Assert.That(settings.columnRepeat, Is.EqualTo(200f));
            Assert.That(settings.rowSpacing, Is.EqualTo(112f));
            Assert.That(settings.alternateRowOffset, Is.EqualTo(100f));
            Assert.That(settings.speed, Is.EqualTo(15f));
            Assert.That(tree.Q("Home_Background").childCount, Is.EqualTo(2));
            Assert.That(tree.Q("Home_Background").resolvedStyle.backgroundImage.texture, Is.Null);

            var initial = (Vector2)Phase.GetValue(pattern);
            yield return null;
            Assert.That((Vector2)Phase.GetValue(pattern), Is.Not.EqualTo(initial));

            var settingsButton = tree.Q<Button>("Home_Button_Settings");
            Assert.That(tree.panel.Pick(settingsButton.worldBound.center), Is.SameAs(settingsButton));
            Click(settingsButton);
            var held = (Vector2)Phase.GetValue(pattern);
            yield return null;
            yield return null;
            Assert.That((Vector2)Phase.GetValue(pattern), Is.EqualTo(held));
            Click(tree.Q<Button>("SettingsClose"));
            yield return null;
            Assert.That((Vector2)Phase.GetValue(pattern), Is.Not.EqualTo(held));

            var chapter = tree.Q<Label>("HomeChapterName").text;
            Click(tree.Q<Button>("Home_Button_ChapterNext"));
            Assert.That(tree.Q<Label>("HomeChapterName").text, Is.Not.EqualTo(chapter));
            pattern.SetPaused(true);
            Phase.SetValue(pattern, new Vector2(1f, 223f));
            Advance.Invoke(pattern, new object[] { 1f });
            var phase = (Vector2)Phase.GetValue(pattern);
            Assert.That(phase.x, Is.EqualTo(201f - Mathf.Sqrt(112.5f)).Within(.001f));
            Assert.That(phase.y, Is.EqualTo(Mathf.Sqrt(112.5f) - 1f).Within(.001f));

            // Both axes can wrap independently while remaining the same staggered lattice.
            Phase.SetValue(pattern, new Vector2(201f, 447f));
            Advance.Invoke(pattern, new object[] { 1f });
            Assert.That(Vector2.Distance((Vector2)Phase.GetValue(pattern), phase), Is.LessThan(.001f));
        }

        [UnityTest]
        public IEnumerator HomeBackgroundFillsPortraitTargetsWithRenderedBearPattern()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            var game = Object.FindFirstObjectByType<GameRoot>();
            var panelSettings = game.CurrentScreen.GetComponent<UIDocument>().panelSettings;
            foreach (var size in new[] { new Vector2Int(750, 1334), new Vector2Int(780, 1688) })
            {
                var host = new GameObject("BearBackgroundViewportTest");
                var target = new RenderTexture(size.x, size.y, 24);
                var panel = Object.Instantiate(panelSettings);
                panel.targetTexture = target;
                Assert.That(target.Create(), Is.True);
                try
                {
                    host.AddComponent<HomeScreenController>().Setup(panel, game.CardCollection,
                        BattleProgression.Load(), _ => false, null, null);
                    var tree = host.GetComponent<UIDocument>().rootVisualElement;
                    var viewport = tree.Q("HomeViewport");
                    for (int i = 0; i < 15 && viewport.worldBound.height <= 0; i++) yield return null;
                    yield return null;
                    yield return null;

                    var gradient = tree.Q("Home_Background_Color");
                    var pattern = tree.Q<BearPatternElement>("Home_Background_BearPattern");
                    pattern.SetPaused(true);
                    Assert.That(gradient.worldBound, Is.EqualTo(viewport.worldBound));
                    Assert.That(pattern.worldBound, Is.EqualTo(viewport.worldBound));
                    Assert.That(gradient.resolvedStyle.backgroundImage.texture.name, Is.EqualTo("Home_Background_Color"));
                    Assert.That(pattern.Settings.texture.name, Is.EqualTo("Home_Background_BearPattern"));
                    var start = tree.Q<Button>("Home_Button_Start");
                    Assert.That(tree.panel.Pick(start.worldBound.center), Is.SameAs(start));
                    Phase.SetValue(pattern, new Vector2(.04f, 223.96f));
                    Advance.Invoke(pattern, new object[] { .001f });
                    yield return null;
                    yield return null;
                    var visible = Pixels(target);

                    Advance.Invoke(pattern, new object[] { .008f });
                    yield return null;
                    yield return null;
                    var wrapped = Pixels(target);
                    int seamPixels = 0;
                    for (int i = 0; i < visible.Length; i++)
                        if (Mathf.Abs(visible[i].r - wrapped[i].r) > 3) seamPixels++;

                    pattern.style.visibility = Visibility.Hidden;
                    yield return null;
                    yield return null;
                    var plain = Pixels(target);
                    int changed = 0;
                    for (int i = 0; i < plain.Length; i++)
                        if (visible[i].r > plain[i].r + 2) changed++;
                    Assert.That(changed, Is.GreaterThan(1000), "White bear silhouettes are rendered over the gradient.");
                    // A small move changes raster coverage along the outlines. A shifted row changes the interiors.
                    TestContext.WriteLine($"{size.x}x{size.y}: {seamPixels} wrap-edge pixels, {changed} painted pixels.");
                    Assert.That(seamPixels, Is.LessThan(changed / 10),
                        "Wrapping should affect only the antialiased outlines of the moving bears.");
                    pattern.style.visibility = Visibility.Visible;
                    SavePreview(visible, size);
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

        private static Color32[] Pixels(RenderTexture target)
        {
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return pixels.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(pixels);
            }
        }

        private static void SavePreview(Color32[] visible, Vector2Int size)
        {
            string directory = System.Environment.GetEnvironmentVariable("PINBALL_BEAR_CAPTURE");
            if (string.IsNullOrEmpty(directory)) return;
            var pixels = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            try
            {
                pixels.SetPixels32(visible);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(directory, $"BearHome-{size.x}x{size.y}.png"), pixels.EncodeToPNG());
            }
            finally { Object.Destroy(pixels); }
        }

        private static void Click(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }
}
