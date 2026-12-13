using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    internal sealed class PlayerProfileScreen
    {
        private readonly V4CardCollection wallet;
        private readonly Action changed;
        private readonly VisualElement root, main, editor, artboard, avatarGrid, frameGrid;
        private readonly ScrollView selection;
        private readonly TextField input;
        private readonly ListView results;
        private readonly Button closeButton, confirmButton, avatarTab, frameTab;
        private readonly List<(ProfileCosmetic item, Button button, VisualElement preview)> tiles = new();
        private readonly List<RegionOption> filtered = new();
        private IVisualElementScheduledItem hideFeedback;
        private bool showingFrames, editingRegion, editorOpen, compact;
        private int columns = 3;
        private string regionCandidate;
        private Button returnFocus;
        private static RegionOption[] allRegions;

        private sealed class RegionOption
        {
            public string code, english, chinese;
            public string Name => L(chinese ?? english, english);
            public override string ToString() => code.Length == 2 ? $"{Name} ({code})" : Name;
        }

        internal PlayerProfileScreen(VisualElement host, V4CardCollection wallet, Action onClose, Action changed)
        {
            this.wallet = wallet;
            this.changed = changed;
            var template = Resources.Load<VisualTreeAsset>("UI/Toolkit/Profile/ProfileScreen").Instantiate();
            template.style.position = Position.Absolute;
            template.StretchToParentSize();
            host.Add(template);
            root = template.Q("ProfileScreenRoot");
            artboard = root.Q("ProfileArtboard");
            main = root.Q("ProfileMain");
            editor = root.Q("Profile_Editor");
            avatarGrid = root.Q("Profile_AvatarGrid");
            frameGrid = root.Q("Profile_AvatarFrameGrid");
            selection = root.Q<ScrollView>("ProfileSelectionContent");
            input = root.Q<TextField>("Profile_EditorInput");
            input.maxLength = 64;
            results = root.Q<ListView>("Profile_RegionResults");
            results.makeItem = () => new Label { pickingMode = PickingMode.Ignore };
            results.bindItem = (element, index) => ((Label)element).text = filtered[index].ToString();
            results.itemsSource = filtered;
            results.selectionChanged += items =>
            {
                if (items.FirstOrDefault() is RegionOption option)
                {
                    regionCandidate = option.code;
                    Label("Profile_EditorStatus").text = option.Name;
                }
            };
            input.RegisterValueChangedCallback(_ =>
            {
                if (editingRegion) FilterRegions();
                else Label("Profile_EditorStatus").text = NameHint;
            });
            closeButton = ButtonWithText("Profile_Button_Close", "×", "×", onClose);
            closeButton.tooltip = L("返回主页", "Return home");
            var edit = ButtonWithText("Profile_Button_EditName", "编辑", "Edit", () => OpenEditor(false));
            edit.tooltip = L("编辑昵称", "Edit nickname");
            ButtonWithText("Profile_Button_CopyUID", "复制", "Copy", CopyUid);
            ButtonWithText("Profile_Button_EditRegion", "修改", "Change", () => OpenEditor(true));
            avatarTab = ButtonWithText("Profile_Tab_Avatar", "头像选择", "Avatars", () => ShowTab(false));
            frameTab = ButtonWithText("Profile_Tab_AvatarFrame", "头像框选择", "Frames", () => ShowTab(true));
            ButtonWithText("Profile_EditorCancel", "取消", "Cancel", CloseEditor);
            confirmButton = ButtonWithText("Profile_EditorConfirm", "确认", "Save", SaveEditor);
            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                if (editorOpen) CloseEditor();
                else onClose();
                evt.StopPropagation();
            });
            root.RegisterCallback<GeometryChangedEvent>(evt => Fit(evt.newRect.width, evt.newRect.height));
            avatarGrid.RegisterCallback<GeometryChangedEvent>(_ => SizeTiles());
            frameGrid.RegisterCallback<GeometryChangedEvent>(_ => SizeTiles());
            BuildTiles(ProfileCatalog.Instance.avatars, avatarGrid, false);
            BuildTiles(ProfileCatalog.Instance.frames, frameGrid, true);
            ShowTab(false);
            wallet.AccountExperienceChanged += RefreshLevel;
            root.RegisterCallback<DetachFromPanelEvent>(_ => wallet.AccountExperienceChanged -= RefreshLevel);
            Refresh();
            closeButton.Focus();
        }

        private Button ButtonWithText(string name, string zh, string en, Action onClick)
        {
            var button = root.Q<Button>(name);
            button.text = L(zh, en);
            button.clicked += onClick;
            return button;
        }

        private void Fit(float width, float height)
        {
            if (width <= 0 || height <= 0) return;
            compact = width / height < .43f;
            columns = width / height < .4f ? 2 : 3;
            float designWidth = compact ? 520f : 750f;
            float scale = Mathf.Min(width / designWidth, height / 1000f);
            artboard.style.width = designWidth;
            artboard.style.height = height / scale;
            artboard.style.scale = new Scale(new Vector3(scale, scale, 1f));
            artboard.EnableInClassList("profile-compact", compact);
            RefreshUid();
            SizeTiles();
        }

        private void SizeTiles()
        {
            foreach (var (_, button, preview) in tiles)
            {
                float width = button.parent.layout.width;
                if (float.IsNaN(width) || width <= 0) continue;
                float tileWidth = Mathf.Floor(width / columns) - 14f;
                float square = Mathf.Clamp(tileWidth - 36f, 46f, 140f);
                button.style.width = tileWidth;
                preview.style.width = square;
                preview.style.height = square;
            }
        }

        private void BuildTiles(ProfileCosmetic[] items, VisualElement grid, bool frames)
        {
            foreach (var item in items)
            {
                var button = new Button(() => Select(item, frames))
                {
                    name = (frames ? "Profile_Frame_" : "Profile_Avatar_") + item.id,
                    tooltip = CosmeticName(item)
                };
                button.AddToClassList("profile-tile");
                bool unlocked = wallet.IsProfileCosmeticUnlocked(item, frames);
                button.SetEnabled(unlocked);
                var preview = new VisualElement { pickingMode = PickingMode.Ignore };
                preview.AddToClassList("profile-avatar");
                var portrait = new VisualElement { name = "portrait", pickingMode = PickingMode.Ignore };
                var frame = new VisualElement { name = "frame", pickingMode = PickingMode.Ignore };
                portrait.AddToClassList("profile-portrait");
                frame.AddToClassList("profile-frame");
                preview.Add(portrait);
                preview.Add(frame);
                button.Add(preview);
                var label = new Label(CosmeticName(item) + (unlocked ? "" : L(" · 锁定", " · Locked")))
                    { pickingMode = PickingMode.Ignore };
                label.AddToClassList("profile-tile-label");
                button.Add(label);
                grid.Add(button);
                tiles.Add((item, button, preview));
            }
        }

        private static string L(string zh, string en) => GameText.IsEnglish ? en : zh;
        private static string CosmeticName(ProfileCosmetic item) => L(item.name, item.english);
        internal static string DisplayName(PlayerProfile profile) => profile.DisplayName == PlayerProfile.DefaultName
            ? L(PlayerProfile.DefaultName, "Adventurer") : profile.DisplayName;
        private Label Label(string name) => root.Q<Label>(name);
        private static string NameHint => L("输入 1–16 个字符", "Enter 1–16 characters");

        private void ShowTab(bool frames)
        {
            showingFrames = frames;
            avatarGrid.style.display = frames ? DisplayStyle.None : DisplayStyle.Flex;
            frameGrid.style.display = frames ? DisplayStyle.Flex : DisplayStyle.None;
            avatarTab.EnableInClassList("profile-selected", !frames);
            frameTab.EnableInClassList("profile-selected", frames);
            var catalog = ProfileCatalog.Instance;
            var note = Label("Profile_PlaceholderNote");
            note.style.display = Array.Exists(frames ? catalog.frames : catalog.avatars, item => item.placeholder)
                ? DisplayStyle.Flex : DisplayStyle.None;
            note.text = frames ? L("基础头像框预览", "Starter frame previews") :
                L("当前头像为占位素材", "Current avatars use placeholder art");
            selection.scrollOffset = Vector2.zero;
        }

        private void Select(ProfileCosmetic item, bool frames)
        {
            if (editorOpen || frames != showingFrames || !wallet.IsProfileCosmeticUnlocked(item, frames)) return;
            bool saved = frames ? wallet.TryUpdateProfile(frameId: item.id) : wallet.TryUpdateProfile(avatarId: item.id);
            if (!saved)
            {
                Feedback(L("保存失败，请重试", "Could not save. Try again."));
                return;
            }
            Refresh();
            changed();
        }

        private void Refresh()
        {
            var profile = wallet.Profile;
            var catalog = ProfileCatalog.Instance;
            var avatar = catalog.FindAvatar(profile.SelectedAvatarId);
            var frame = catalog.FindFrame(profile.SelectedAvatarFrameId);
            Label("Profile_Text_PlayerName").text = DisplayName(profile);
            Label("Profile_Text_Region").text = L("地区 ", "Region ") + RegionName(profile.RegionCode);
            RefreshUid();
            DrawAppearance(root.Q("Profile_AvatarDisplayRoot"), root.Q("Profile_Image_Avatar"),
                root.Q("Profile_Image_AvatarFrame"), avatar, frame, 8);
            foreach (var (item, button, preview) in tiles)
            {
                bool frames = button.parent == frameGrid;
                button.EnableInClassList("profile-selected", item.id ==
                    (frames ? profile.SelectedAvatarFrameId : profile.SelectedAvatarId));
                DrawAppearance(preview, preview.Q("portrait"), preview.Q("frame"),
                    frames ? avatar : item, frames ? item : null, 6);
            }

            RefreshLevel();
        }

        private void RefreshLevel()
        {
            int level = wallet.AccountLevel;
            int required = AccountGrowth.XpToNext(level);
            int progress = Mathf.Clamp(wallet.AccountTotalXP - AccountGrowth.XpAtLevel(level), 0, required);
            Label("Profile_Text_Level").text = $"Lv.{level}";
            Label("Profile_Text_ExpValue").text = required == 0 ? "MAX" : $"{progress} / {required} XP";
            root.Q("Profile_ExpBar_Fill").style.width = Length.Percent(required == 0 ? 100f : 100f * progress / required);
        }

        private void RefreshUid()
        {
            string id = wallet.Profile.ProfileId ?? "";
            string formatted = compact && id.Length > 16 ? id.Insert(16, "\n") : id;
            Label("Profile_Text_UID").text = "UID\n" + formatted;
        }

        internal static void DrawAppearance(VisualElement tile, VisualElement portrait, VisualElement frameLayer,
            ProfileCosmetic avatar, ProfileCosmetic frame, float stroke)
        {
            Color color = Color.clear;
            bool colored = !string.IsNullOrEmpty(avatar?.color) && ColorUtility.TryParseHtmlString(avatar.color, out color);
            tile.style.backgroundColor = colored ? color : Color.clear;
            var texture = avatar?.Texture;
            portrait.style.backgroundImage = texture == null ? new StyleBackground(StyleKeyword.None) : new StyleBackground(texture);
            var frameTexture = frame?.Texture;
            frameLayer.style.backgroundImage = frameTexture == null ? new StyleBackground(StyleKeyword.None) : new StyleBackground(frameTexture);
            bool outlined = frameTexture == null && !string.IsNullOrEmpty(frame?.color) && ColorUtility.TryParseHtmlString(frame.color, out color);
            frameLayer.style.borderTopWidth = frameLayer.style.borderRightWidth =
                frameLayer.style.borderBottomWidth = frameLayer.style.borderLeftWidth = outlined ? stroke : 0;
            if (outlined)
                frameLayer.style.borderTopColor = frameLayer.style.borderRightColor =
                    frameLayer.style.borderBottomColor = frameLayer.style.borderLeftColor = color;
        }

        private void CopyUid()
        {
            try
            {
                GUIUtility.systemCopyBuffer = wallet.Profile.ProfileId;
                Feedback(L("UID 已复制", "UID copied"));
            }
            catch (Exception)
            {
                Feedback(L("无法访问剪贴板", "Clipboard unavailable"));
            }
        }

        private void Feedback(string message)
        {
            var label = Label("Profile_Feedback");
            label.text = message;
            hideFeedback?.Pause();
            hideFeedback = label.schedule.Execute(() => label.text = "").StartingIn(2400);
        }

        private void OpenEditor(bool region)
        {
            if (editorOpen) return;
            editorOpen = true;
            editingRegion = region;
            returnFocus = root.Q<Button>(region ? "Profile_Button_EditRegion" : "Profile_Button_EditName");
            regionCandidate = wallet.Profile.RegionCode;
            editor.style.display = DisplayStyle.Flex;
            main.SetEnabled(false);
            Label("Profile_EditorTitle").text = region ? L("选择地区", "Choose region") : L("编辑昵称", "Edit nickname");
            input.SetValueWithoutNotify(region ? "" : wallet.Profile.DisplayName);
            input.tooltip = region ? L("搜索国家或地区", "Search countries or regions") : NameHint;
            results.style.display = region ? DisplayStyle.Flex : DisplayStyle.None;
            Label("Profile_EditorStatus").text = region ? RegionName(regionCandidate) : NameHint;
            confirmButton.SetEnabled(true);
            if (region) FilterRegions();
            input.Focus();
        }

        private void CloseEditor()
        {
            editorOpen = false;
            editor.style.display = DisplayStyle.None;
            main.SetEnabled(true);
            returnFocus.Focus();
        }

        private void SaveEditor()
        {
            if (!editorOpen) return;
            if (!editingRegion && !PlayerProfile.TryNormalizeName(input.value, out _))
            {
                Label("Profile_EditorStatus").text = L("请输入 1–16 个可显示字符", "Enter 1–16 visible characters.");
                return;
            }
            bool saved = editingRegion ? wallet.TryUpdateProfile(regionCode: regionCandidate) :
                wallet.TryUpdateProfile(displayName: input.value);
            if (!saved)
            {
                Label("Profile_EditorStatus").text = L("保存失败，请重试", "Could not save. Try again.");
                return;
            }
            Refresh();
            changed();
            CloseEditor();
        }

        private void FilterRegions()
        {
            string search = (input.value ?? "").Trim();
            filtered.Clear();
            foreach (var option in Regions())
                if (option.ToString().IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    option.english.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (option.chinese?.IndexOf(search, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0)
                    filtered.Add(option);
            results.ClearSelection();
            results.RefreshItems();
            if (filtered.Count > 0) results.ScrollToItem(0);
        }

        private static string RegionName(string code)
        {
            if (string.IsNullOrEmpty(code)) return L("未设置", "Not set");
            if (code == PlayerProfile.HiddenRegion) return L("已隐藏", "Hidden");
            return Array.Find(Regions(), option => option.code == code)?.Name ?? code;
        }

        private static RegionOption[] Regions()
        {
            if (allRegions != null) return allRegions;
            var options = new Dictionary<string, RegionOption>();
            foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
            {
                RegionInfo region;
                try { region = new RegionInfo(culture.Name); }
                catch (ArgumentException) { continue; }
                string code = region.TwoLetterISORegionName;
                if (code.Length != 2 || !PlayerProfile.IsRegionCode(code) || options.ContainsKey(code)) continue;
                options.Add(code, new RegionOption { code = code, english = region.EnglishName });
            }
            Add("CN", "China", "中国");
            Add("US", "United States", "美国");
            Add("GB", "United Kingdom", "英国");
            Add("JP", "Japan", "日本");
            Add("KR", "South Korea", "韩国");
            Add("SG", "Singapore", "新加坡");
            Add("CA", "Canada", "加拿大");
            Add("AU", "Australia", "澳大利亚");
            Add("FR", "France", "法国");
            Add("DE", "Germany", "德国");
            return allRegions = new[]
            {
                new RegionOption { code = "", english = "Not set", chinese = "未设置" },
                new RegionOption { code = PlayerProfile.HiddenRegion, english = "Hide region", chinese = "隐藏地区" }
            }.Concat(options.Values.OrderBy(option => option.english, StringComparer.OrdinalIgnoreCase)).ToArray();

            void Add(string code, string english, string chinese) =>
                options[code] = new RegionOption { code = code, english = english, chinese = chinese };
        }
    }
}
