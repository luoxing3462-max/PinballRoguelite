using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace PinballRoguelite.Tests
{
    public sealed class HomeSettingsTests
    {
        private const string SettingsKey = "PinballRoguelite.Settings.v1";

        [UnityTest]
        public IEnumerator SettingsApplyImmediatelyAndSurviveReload()
        {
            string original = PlayerPrefs.HasKey(SettingsKey) ? PlayerPrefs.GetString(SettingsKey) : null;
            string walletPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            PlayerPrefs.SetString(SettingsKey, "{\"languageMode\":1}");
            try
            {
                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                var game = Object.FindFirstObjectByType<GameRoot>();
                typeof(GameRoot).GetField("<CardCollection>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(game, new V4CardCollection(V4CardCatalog.Load(), walletPath));
                game.ShowHome();
                var home = ScreenTree(game);
                Assert.That(home.Q("Home_Button_Map"), Is.Null);
                Click(home.Q<Button>("Home_Button_ChapterNext"));
                Assert.That(home.Q<Label>("Home_Text_ChapterTitle").text, Is.EqualTo("第二章"));
                Assert.That(home.Q<Button>("Home_Button_Start").enabledInHierarchy, Is.False);
                Click(home.Q<Button>("Home_Button_Settings"));
                var settings = home.Q("SettingsOverlay");
                Assert.That(settings, Is.Not.Null);
                Assert.That(home.Q<Button>("Home_Button_ChapterNext").enabledInHierarchy, Is.False);

                var master = settings.Q<SliderInt>("MasterVolume");
                var music = settings.Q<SliderInt>("MusicVolume");
                Assert.That(master.value, Is.EqualTo(80));
                Assert.That(music.value, Is.EqualTo(45));
                var musicSource = game.GetComponent<AudioSource>();
                var mixer = musicSource.outputAudioMixerGroup.audioMixer;
                Assert.That(musicSource.outputAudioMixerGroup.name, Is.EqualTo("Music"));
                Assert.That(mixer.FindMatchingGroups("Master/SFX"), Has.Length.EqualTo(1));
                master.value = 0;
                Assert.That(AudioListener.volume, Is.Zero);
                master.value = 57;
                music.value = 0;
                Assert.That(musicSource.mute, Is.True);
                Assert.That(AudioListener.volume, Is.EqualTo(.57f).Within(.001f));
                music.value = 35;
                Assert.That(musicSource.mute, Is.False);
                Assert.That(mixer.GetFloat("MusicVolume", out var musicDb), Is.True);
                Assert.That(musicDb, Is.EqualTo(20f * Mathf.Log10(.35f)).Within(.02f));
                Assert.That(settings.Q<Toggle>("VibrationEnabled").enabledInHierarchy, Is.False);

                var language = settings.Q<DropdownField>("LanguageMode");
                language.value = "English";
                Assert.That(settings.Q<Label>("SettingsTitle").text, Is.EqualTo("Settings"));
                Assert.That(home.Q<Label>("HomeChapterName").text, Is.EqualTo("Eerie Toy Workshop"));
                Assert.That(home.Q("Home_ChapterMonsterPreview_Enemy01").tooltip, Is.EqualTo("Clockwork Mouse"));
                Click(settings.Q<Button>("RestorePurchases"));
                Assert.That(settings.Q<Label>("SettingsFeedback").text, Does.Contain("not available"));
                Click(settings.Q<Button>("SupportPrivacy"));
                Assert.That(settings.Q<Label>("SettingsVersion").text, Does.Contain(Application.version));
                Assert.That(settings.Q<Button>("ContactSupport").enabledInHierarchy, Is.False);
                Assert.That(settings.Q<Button>("PrivacyPolicy").enabledInHierarchy, Is.False);
                Assert.That(settings.Q<Label>("PrivacyPolicyStatus").text, Is.EqualTo("Not configured"));
                Click(settings.Q<Button>("SettingsBack"));
                Click(settings.Q<Button>("SettingsClose"));
                Assert.That(home.Q("SettingsOverlay"), Is.Null);
                Assert.That(home.Q<Label>("Home_Text_ChapterTitle").text, Is.EqualTo("Chapter II"));
                Assert.That(home.Q<Button>("Home_Button_ChapterNext").enabledInHierarchy, Is.True);

                Click(home.Q<Button>("Home_Button_CardShop"));
                var shop = ScreenTree(game);
                Assert.That(shop.Q<Label>(className: "shop-card-title").text, Is.EqualTo("Split Core"));
                Click(shop.Q<Button>("Shop_BackButton"));
                home = ScreenTree(game);
                Click(home.Q<Button>("Home_Button_SkillUpgrade"));
                var skills = ScreenTree(game);
                Assert.That(skills.Q("SKILL_01").Q<Label>(className: "growth-node-label").text, Does.StartWith("Base Damage"));
                Click(skills.Q<Button>("TalentBack"));
                Click(ScreenTree(game).Q<Button>("Home_Button_Start"));
                yield return null;
                Assert.That(game.CurrentScreen, Is.TypeOf<GameplayScreen>());
                Assert.That(game.CurrentScreen.GetComponentInChildren<V4BattleUIController>().GetComponent<UIDocument>().rootVisualElement
                    .Q<Label>("Card_Explosion_Description").text, Does.Contain("blast all enemies"));

                yield return SceneManager.LoadSceneAsync("Main");
                yield return null;
                game = Object.FindFirstObjectByType<GameRoot>();
                home = ScreenTree(game);
                Click(home.Q<Button>("Home_Button_Settings"));
                settings = home.Q("SettingsOverlay");
                Assert.That(settings.Q<SliderInt>("MasterVolume").value, Is.EqualTo(57));
                Assert.That(settings.Q<SliderInt>("MusicVolume").value, Is.EqualTo(35));
                Assert.That(settings.Q<DropdownField>("LanguageMode").value, Is.EqualTo("English"));
                language = settings.Q<DropdownField>("LanguageMode");
                language.value = "System default";
                Assert.That(PlayerPrefs.GetString(SettingsKey), Does.Contain("\"languageMode\":0"));
                language.value = "简体中文";
                Assert.That(settings.Q<Label>("SettingsTitle").text, Is.EqualTo("设置"));
            }
            finally
            {
                if (original == null) PlayerPrefs.DeleteKey(SettingsKey);
                else PlayerPrefs.SetString(SettingsKey, original);
                PlayerPrefs.Save();
                if (System.IO.File.Exists(walletPath)) System.IO.File.Delete(walletPath);
            }
        }

        [UnityTest]
        public IEnumerator SettingsFitsBothPortraitPanelsAndReceivesInput()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null;
            var game = Object.FindFirstObjectByType<GameRoot>();
            var actualPanel = game.CurrentScreen.GetComponent<UIDocument>().panelSettings;
            foreach (var size in new[] { new Vector2Int(750, 1334), new Vector2Int(780, 1688) })
            {
                var host = new GameObject("SettingsPortraitTest");
                var target = new RenderTexture(size.x, size.y, 24);
                Assert.That(target.Create(), Is.True);
                var panel = Object.Instantiate(actualPanel);
                panel.targetTexture = target;
                try
                {
                    var home = host.AddComponent<HomeScreenController>();
                    home.Setup(panel, game.CardCollection, BattleProgression.Load(), _ => false, null, null);
                    var tree = host.GetComponent<UIDocument>().rootVisualElement;
                    Click(tree.Q<Button>("Home_Button_Settings"));
                    var artboard = tree.Q("HomeArtboard");
                    var modal = tree.Q(className: "settings-panel");
                    for (int i = 0; i < 15 && !(modal.worldBound.height > 0f); i++) yield return null;
                    Assert.That(modal.worldBound.height, Is.GreaterThan(0f));
                    Assert.That(artboard.worldBound.Contains(modal.worldBound.center), Is.True);
                    Assert.That(modal.worldBound.yMin, Is.GreaterThanOrEqualTo(artboard.worldBound.yMin));
                    Assert.That(modal.worldBound.yMax, Is.LessThanOrEqualTo(artboard.worldBound.yMax));
                    Assert.That(modal.worldBound.xMin, Is.GreaterThanOrEqualTo(artboard.worldBound.xMin));
                    Assert.That(modal.worldBound.xMax, Is.LessThanOrEqualTo(artboard.worldBound.xMax));
                    var close = tree.Q<Button>("SettingsClose");
                    var picked = tree.panel.Pick(close.worldBound.center);
                    Assert.That(picked == close || close.Contains(picked), Is.True);
                    CapturePreview(target, size);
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

        private static void CapturePreview(RenderTexture target, Vector2Int size)
        {
            string folder = System.Environment.GetEnvironmentVariable("PINBALL_SETTINGS_CAPTURE");
            if (string.IsNullOrEmpty(folder)) return;
            RenderTexture previous = RenderTexture.active;
            var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                image.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, $"Settings-{size.x}x{size.y}.png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
            }
        }

        private static VisualElement ScreenTree(GameRoot game) =>
            game.CurrentScreen.GetComponent<UIDocument>().rootVisualElement;

        private static void Click(Button button)
        {
            Assert.That(button, Is.Not.Null);
            var method = typeof(Clickable).GetMethod("Invoke", BindingFlags.Instance | BindingFlags.NonPublic);
            method.Invoke(button.clickable, new object[] { null });
        }
    }
}
