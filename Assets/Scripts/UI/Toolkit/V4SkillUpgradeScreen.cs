using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    public sealed class V4SkillUpgradeScreen : MonoBehaviour
    {
        private readonly List<(GrowthNode node, Button button, Label label)> buttons = new();
        private V4CardCollection account;
        private GrowthNode selected;
        private VisualElement root, details, viewport, safe, artboard;
        private Button buy;
        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

        public void Setup(PanelSettings panel, V4CardCollection cards, Action back)
        {
            account = cards;
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            document.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/Toolkit/SkillUpgrade/SkillUpgrade");
            root = document.rootVisualElement;
            viewport = root.Q("TalentViewport");
            safe = root.Q("TalentSafeArea");
            artboard = root.Q("TalentArtboard");
            details = root.Q("TalentDetails");
            buy = root.Q<Button>("TalentBuy");
            buy.clicked += Buy;
            var backButton = root.Q<Button>("TalentBack");
            backButton.tooltip = L("返回主页", "Return home");
            backButton.clicked += back;
            var close = root.Q<Button>("TalentClose");
            close.text = L("关闭", "Close");
            close.clicked += () => details.style.display = DisplayStyle.None;
            viewport.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            viewport.schedule.Execute(() =>
            {
                if (lastSafeArea != Screen.safeArea || lastScreenSize.x != Screen.width ||
                    lastScreenSize.y != Screen.height) Fit();
            }).Every(250);
            BuildTree(root.Q<ScrollView>("TalentScroll"));
            Refresh();
        }

        private void Fit()
        {
            float width = viewport.layout.width, height = viewport.layout.height;
            if (!(width > 0) || !(height > 0) || Screen.width <= 0 || Screen.height <= 0) return;
            lastSafeArea = Screen.safeArea;
            lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            safe.style.left = width * lastSafeArea.xMin / Screen.width;
            safe.style.right = width * (1 - lastSafeArea.xMax / Screen.width);
            safe.style.top = height * (1 - lastSafeArea.yMax / Screen.height);
            safe.style.bottom = height * lastSafeArea.yMin / Screen.height;
            float scale = Mathf.Min(width * lastSafeArea.width / Screen.width / 750f,
                height * lastSafeArea.height / Screen.height / 1334f);
            if (scale > 0) artboard.style.scale = new Scale(new Vector3(scale, scale, 1));
        }

        private void BuildTree(ScrollView scroll)
        {
            var config = AccountGrowth.Config;
            var icon = Resources.Load<Texture2D>("UI/Toolkit/SkillUpgrade/Layers/SkillTree_LeftNode_01_PlaceholderIcon");
            for (int stage = 1; stage <= config.stageLevels.Length; stage++)
            {
                var section = new VisualElement();
                section.AddToClassList("growth-stage");
                var heading = new Label(L($"阶段 {stage} · Lv.{config.stageLevels[stage - 1]}",
                    $"Stage {stage} · Lv.{config.stageLevels[stage - 1]}"));
                heading.AddToClassList("growth-stage-title");
                section.Add(heading);
                var row = new VisualElement();
                row.AddToClassList("growth-columns");
                var left = new VisualElement();
                var right = new VisualElement();
                left.AddToClassList("growth-column");
                right.AddToClassList("growth-column");
                row.Add(left);
                row.Add(right);
                foreach (var node in config.nodes)
                {
                    if (node.stage != stage) continue;
                    var button = new Button(() => Open(node)) { name = node.id };
                    button.AddToClassList("growth-node");
                    button.EnableInClassList("growth-node-core", node.core);
                    var art = new Label(icon == null ? "◆" : "") { pickingMode = PickingMode.Ignore };
                    art.AddToClassList("growth-icon");
                    if (icon != null) art.style.backgroundImage = new StyleBackground(icon);
                    button.Add(art);
                    var label = new Label { pickingMode = PickingMode.Ignore };
                    label.AddToClassList("growth-node-label");
                    button.Add(label);
                    (node.core ? right : left).Add(button);
                    buttons.Add((node, button, label));
                }
                section.Add(row);
                scroll.Add(section);
            }
        }

        private static string L(string zh, string en) => GameText.IsEnglish ? en : zh;
        private static string Name(GrowthNode node) => L(node.name, node.english);

        private void Refresh()
        {
            int level = account.AccountLevel;
            root.Q<Label>("AccountLevel").text = $"Lv.{level}";
            root.Q<Label>("SkillPoints").text = L($"技能点 {account.AvailableSkillPoints}", $"Points {account.AvailableSkillPoints}");
            var bar = root.Q<ProgressBar>("AccountExperience");
            int required = AccountGrowth.XpToNext(level);
            int progress = account.AccountTotalXP - AccountGrowth.XpAtLevel(level);
            bar.value = required == 0 ? 1 : progress / (float)required;
            bar.title = required == 0 ? L("满级", "Max level") : $"{progress} / {required} XP";
            foreach (var (node, button, label) in buttons)
            {
                int rank = account.GrowthRank(node.id);
                bool locked = level < AccountGrowth.Config.RequiredLevel(node);
                button.EnableInClassList("growth-node-locked", locked);
                label.text = Name(node) + (node.core && rank > 0 ? L("\n永久激活", "\nActive") : $"\n{rank}/{node.maxRank}");
            }
        }

        private void Open(GrowthNode node)
        {
            selected = node;
            details.style.display = DisplayStyle.Flex;
            RefreshDetails();
        }

        private void RefreshDetails(string feedback = null)
        {
            var config = AccountGrowth.Config;
            int rank = account.GrowthRank(selected.id), level = config.RequiredLevel(selected);
            bool locked = account.AccountLevel < level, capped = rank == selected.maxRank;
            root.Q<Label>("TalentTitle").text = Name(selected);
            root.Q<Label>("TalentDescription").text = L(selected.description, selected.englishDescription);
            string unit = selected.id == "SKILL_03" ? "" : "%";
            root.Q<Label>("TalentCurrent").text = selected.core
                ? (rank == 0 ? L("未激活", "Inactive") : L("永久激活", "Permanently active"))
                : L($"当前 {rank}/{selected.maxRank} · +{rank * selected.perRank}{unit}",
                    $"Current {rank}/{selected.maxRank} · +{rank * selected.perRank}{unit}");
            root.Q<Label>("TalentNext").text = selected.core ? CoreEffect(config) : capped ? "" :
                L($"下一级 +{selected.perRank}{unit}", $"Next level +{selected.perRank}{unit}");
            root.Q<Label>("TalentStatus").text = feedback ?? (locked ? L($"Lv.{level} 解锁", $"Unlocks at Lv.{level}")
                : capped ? L("已完成", "Complete") : account.AvailableSkillPoints == 0
                    ? L("技能点不足", "No skill points") : L("消耗 1 技能点", "Costs 1 skill point"));
            buy.text = selected.core ? L("解锁", "Unlock") : L("升级", "Upgrade");
            buy.SetEnabled(!locked && !capped && account.AvailableSkillPoints > 0);
        }

        private string CoreEffect(AccountGrowth config) => selected.id switch
        {
            "TALENT_01" => L($"{config.criticalChance}% 概率造成 {config.criticalMultiplier}% 伤害",
                $"{config.criticalChance}% chance to deal {config.criticalMultiplier}% damage"),
            "TALENT_02" => $"+{config.focusBonus}%",
            "TALENT_03" => $"{config.carryAmmo} → {config.tacticalCarryAmmo}",
            _ => ""
        };

        private void Buy()
        {
            if (selected == null || !buy.enabledSelf) return;
            bool saved = account.TrySpendSkillPoint(selected.id);
            Refresh();
            RefreshDetails(saved ? null : L("升级失败，请重试", "Upgrade failed. Try again."));
        }
    }
}
