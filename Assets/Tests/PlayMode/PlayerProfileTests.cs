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
    public sealed class PlayerProfileTests
    {
        private static void UseWallet(GameRoot game, V4CardCollection wallet)
        {
            typeof(GameRoot).GetField("<CardCollection>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(game, wallet);
            game.ShowHome();
        }

        private static VisualElement Tree(GameRoot game) =>
            game.CurrentScreen.GetComponent<UIDocument>().rootVisualElement;

        private static void Click(VisualElement tree, string name)
        {
            var button = tree.Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            Assert.That(button.enabledInHierarchy, Is.True, name);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        [UnityTest]
        public IEnumerator PlayerProfileEditsPersistAndShareAccountProgress()
        {
            string path = Path.Combine(Path.GetTempPath(), "profile-" + System.Guid.NewGuid() + ".json");
            string clipboard = GUIUtility.systemCopyBuffer;
            try
            {
                File.WriteAllText(path, "{\"gold\":123,\"purchased\":[\"CARD_01\"],\"clearedTerritories\":[\"demon-castle\"]}");
                var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
                Assert.That(wallet.DebugAwardGrowthXp(153), Is.True);
                Assert.That(wallet.TrySpendSkillPoint("SKILL_01"), Is.True);
                yield return SceneManager.LoadSceneAsync("Main");
                var game = Object.FindFirstObjectByType<GameRoot>();
                UseWallet(game, wallet);
                yield return null;
                var tree = Tree(game);
                Click(tree, "Home_Button_ChapterNext");
                string chapter = tree.Q<Label>("Home_Text_ChapterTitle").text;
                Click(tree, "Home_Button_PlayerAvatar");
                yield return null;
                Assert.That(tree.Q("ProfileScreenRoot"), Is.Not.Null);
                Assert.That(tree.Q("Profile_AvatarGrid").childCount, Is.EqualTo(9));
                Assert.That(tree.Q("Profile_AvatarFrameGrid").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(tree.Q<Label>("Profile_Text_Level").text, Is.EqualTo("Lv.5"));
                int required = AccountGrowth.XpToNext(5);
                Assert.That(tree.Q<Label>("Profile_Text_ExpValue").text, Is.EqualTo($"26 / {required} XP"));
                Assert.That(tree.Q("Profile_ExpBar_Fill").style.width.value.value,
                    Is.EqualTo(2600f / required).Within(.01f));
                Assert.That(tree.Q("Profile_Avatar_bear").ClassListContains("profile-selected"), Is.True);
                string uid = wallet.Profile.ProfileId;
                Assert.That(uid, Has.Length.EqualTo(32));
                Click(tree, "Profile_Button_CopyUID");
                Assert.That(GUIUtility.systemCopyBuffer, Is.EqualTo(uid));

                Click(tree, "Profile_Avatar_ghost");
                Assert.That(tree.Q("Profile_Avatar_ghost").ClassListContains("profile-selected"), Is.True);
                Click(tree, "Profile_Tab_AvatarFrame");
                Click(tree, "Profile_Frame_gold");
                Assert.That(tree.Q("Profile_Frame_gold").ClassListContains("profile-selected"), Is.True);
                Assert.That(tree.Q("Profile_Image_AvatarFrame").style.borderTopWidth.value, Is.EqualTo(8f));
                Assert.That(tree.Q("Profile_Image_Avatar").style.backgroundImage.value.texture.name, Does.Contain("Ghost"));
                Click(tree, "Profile_Frame_none");
                Assert.That(tree.Q("Profile_Image_AvatarFrame").style.borderTopWidth.value, Is.Zero);
                Click(tree, "Profile_Frame_gold");
                Click(tree, "Profile_Tab_Avatar");
                Assert.That(tree.Q("Profile_Avatar_ghost").ClassListContains("profile-selected"), Is.True);

                Click(tree, "Profile_Button_EditName");
                var input = tree.Q<TextField>("Profile_EditorInput");
                input.value = "Cancelled";
                Click(tree, "Profile_EditorCancel");
                Assert.That(wallet.Profile.DisplayName, Is.EqualTo(PlayerProfile.DefaultName));
                Click(tree, "Profile_Button_EditName");
                input.value = "   ";
                Click(tree, "Profile_EditorConfirm");
                Assert.That(wallet.Profile.DisplayName, Is.EqualTo(PlayerProfile.DefaultName));
                input.value = "invalid\u202ename";
                Click(tree, "Profile_EditorConfirm");
                Assert.That(wallet.Profile.DisplayName, Is.EqualTo(PlayerProfile.DefaultName));
                input.value = "  星火  ";
                Click(tree, "Profile_EditorConfirm");
                Assert.That(wallet.Profile.DisplayName, Is.EqualTo("星火"));
                Assert.That(tree.Q<Label>("Home_Text_Username").text, Is.EqualTo("星火"));

                Click(tree, "Profile_Button_EditRegion");
                input.value = "China";
                var results = tree.Q<ListView>("Profile_RegionResults");
                results.SetSelection(0);
                Click(tree, "Profile_EditorConfirm");
                Assert.That(wallet.Profile.RegionCode, Is.EqualTo("CN"));
                Click(tree, "Profile_Button_EditRegion");
                results.SetSelection(1);
                Click(tree, "Profile_EditorConfirm");
                Assert.That(wallet.Profile.RegionCode, Is.EqualTo(PlayerProfile.HiddenRegion));
                Click(tree, "Profile_Button_Close");
                Assert.That(tree.Q("ProfileScreenRoot"), Is.Null);
                Assert.That(tree.Q<Label>("Home_Text_ChapterTitle").text, Is.EqualTo(chapter));
                Assert.That(tree.Q("Home_Image_PlayerAvatar").style.backgroundImage.value.texture.name, Does.Contain("Ghost"));
                Assert.That(tree.Q("Home_Image_PlayerAvatarFrame").style.borderTopWidth.value, Is.EqualTo(4f));
                Click(tree, "Home_Button_PlayerAvatar");
                Assert.That(wallet.Profile.ProfileId, Is.EqualTo(uid));
                Click(tree, "Profile_Button_Close");

                var reloaded = new V4CardCollection(wallet.Catalog, path);
                Assert.That(reloaded.Gold, Is.EqualTo(123));
                Assert.That(reloaded.IsUnlocked(System.Array.Find(wallet.Catalog.cards, c => c.id == "CARD_01")), Is.True);
                Assert.That(reloaded.HasClearedTerritory("demon-castle"), Is.True);
                Assert.That(reloaded.GrowthRank("SKILL_01"), Is.EqualTo(1));
                Assert.That(reloaded.Profile.ProfileId, Is.EqualTo(uid));
                Assert.That(reloaded.Profile.DisplayName, Is.EqualTo("星火"));
                Assert.That(reloaded.Profile.SelectedAvatarId, Is.EqualTo("ghost"));
                Assert.That(reloaded.Profile.SelectedAvatarFrameId, Is.EqualTo("gold"));
                Assert.That(reloaded.Profile.RegionCode, Is.EqualTo(PlayerProfile.HiddenRegion));
                UseWallet(game, reloaded);
                yield return null;
                tree = Tree(game);
                Click(tree, "Home_Button_PlayerAvatar");
                Assert.That(reloaded.DebugAwardGrowthXp(7143), Is.True);
                Assert.That(tree.Q<Label>("Profile_Text_ExpValue").text, Is.EqualTo("MAX"));
                Assert.That(tree.Q("Profile_ExpBar_Fill").style.width.value.value, Is.EqualTo(100f));
            }
            finally
            {
                GUIUtility.systemCopyBuffer = clipboard;
                File.Delete(path);
            }
        }

        private static void Capture(RenderTexture target, Vector2Int size)
        {
            string output = System.Environment.GetEnvironmentVariable("PINBALL_PROFILE_CAPTURE");
            if (string.IsNullOrEmpty(output)) return;
            var oldTarget = RenderTexture.active;
            var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(output, $"Profile-{size.x}x{size.y}.png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = oldTarget;
                Object.Destroy(image);
            }
        }

        [UnityTest]
        public IEnumerator PlayerProfileFitsPortraitAndNarrowViewports()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            var game = Object.FindFirstObjectByType<GameRoot>();
            var home = game.CurrentScreen.GetComponent<UIDocument>();
            string path = Path.Combine(Path.GetTempPath(), "profile-layout-" + System.Guid.NewGuid() + ".json");
            var wallet = new V4CardCollection(V4CardCatalog.Load(), path);
            try
            {
                foreach (var size in new[] { new Vector2Int(750, 1334), new Vector2Int(780, 1688),
                    new Vector2Int(430, 1300) })
                {
                    var target = new RenderTexture(size.x, size.y, 24);
                    Assert.That(target.Create(), Is.True);
                    var panel = Object.Instantiate(home.panelSettings);
                    panel.targetTexture = target;
                    var host = new GameObject("ProfileLayout");
                    try
                    {
                        host.AddComponent<HomeScreenController>().Setup(panel, wallet,
                            BattleProgression.Load(), _ => false, null, null);
                        var tree = host.GetComponent<UIDocument>().rootVisualElement;
                        Click(tree, "Home_Button_PlayerAvatar");
                        var profile = tree.Q("ProfileScreenRoot");
                        for (int i = 0; i < 15 && profile.worldBound.height <= 0; i++) yield return null;
                        yield return null;
                        yield return null;
                        var close = profile.Q<Button>("Profile_Button_Close");
                        var avatar = profile.Q("Profile_AvatarDisplayRoot").worldBound;
                        Assert.That(avatar.width, Is.EqualTo(avatar.height).Within(.5f));
                        Assert.That(profile.worldBound.Contains(close.worldBound.center), Is.True);
                        Assert.That(tree.panel.Pick(close.worldBound.center), Is.SameAs(close));
                        var a = profile.Q<Button>("Profile_Avatar_bear").worldBound;
                        var c = profile.Q<Button>("Profile_Avatar_imp").worldBound;
                        Assert.That(c.yMin, size.x < 500 ? Is.GreaterThan(a.yMin) : Is.EqualTo(a.yMin).Within(.5f));
                        var scroll = profile.Q<ScrollView>("ProfileSelectionContent");
                        Assert.That(scroll.worldBound.yMax, Is.LessThanOrEqualTo(profile.worldBound.yMax + 1f));
                        Capture(target, size);
                        Click(tree, "Profile_Button_Close");
                        Assert.That(tree.Q("ProfileScreenRoot"), Is.Null);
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
            finally { File.Delete(path); }
        }
    }
}
