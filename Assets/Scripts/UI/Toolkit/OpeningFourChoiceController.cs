using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    internal sealed class OpeningFourChoiceController
    {
        private readonly TemplateContainer view;
        private readonly VisualElement overlay;
        private readonly VisualElement artboard;
        private readonly Func<V4PegKind, bool> choose;
        private readonly (Button button, V4PegKind kind)[] cards;
        private bool submitted;
        private Label errorLabel;
        private Button reroll;
        private bool preparing;

        public OpeningFourChoiceController(VisualElement parent, float maskOpacity, Func<V4PegKind, bool> choose)
        {
            this.choose = choose;
            var asset = Resources.Load<VisualTreeAsset>("UI/Toolkit/OpeningFourChoice/OpeningFourChoice");
            if (asset == null) throw new MissingReferenceException("OpeningFourChoice.uxml is required for V4.");
            view = asset.CloneTree();
            GameText.LocalizeTree(view);
            view.style.position = Position.Absolute;
            view.StretchToParentSize();
            overlay = view.Q("OpeningFourChoiceOverlay");
            artboard = view.Q("CardSelectionContainer");
            overlay.Q("BlackDimMask").style.backgroundColor = new Color(0f, 0f, 0f, Mathf.Clamp01(maskOpacity));
            cards = new[]
            {
                (view.Q<Button>("Card_Explosion"), V4PegKind.Explosion),
                (view.Q<Button>("Card_Burn"), V4PegKind.Burn),
                (view.Q<Button>("Card_Lightning"), V4PegKind.Lightning),
                (view.Q<Button>("Card_Charge"), V4PegKind.CardCharge)
            };
            foreach (var (button, kind) in cards)
                button.clicked += () => Submit(kind);
            overlay.RegisterCallback<GeometryChangedEvent>(OnViewportChanged);
            parent.Add(view);
        }

        private void OnViewportChanged(GeometryChangedEvent evt)
        {
            float scale = Mathf.Min(evt.newRect.width / 750f, evt.newRect.height / 1334f);
            artboard.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        public void TryClickAtScreenPosition(Vector2 position)
        {
            if (submitted || preparing || overlay.panel == null) return;
            position.y = Screen.height - position.y;
            Vector2 point = RuntimePanelUtils.ScreenToPanel(overlay.panel, position);
            foreach (var (button, kind) in cards)
            {
                if (!button.worldBound.Contains(point)) continue;
                Submit(kind);
                return;
            }
        }

        private void Submit(V4PegKind kind)
        {
            if (submitted) return;
            submitted = true;
            if (!choose(kind)) submitted = false;
        }

        private static string L(string zh, string en) => GameText.IsEnglish ? en : zh;

        internal void AddReroll(Func<bool> apply)
        {
            reroll = new Button(() =>
            {
                if (apply()) reroll.SetEnabled(false);
                else reroll.tooltip = L("没有合法槽位或保存失败", "No legal slot or save failed");
            }) { name = "CoreReroll", text = L("重选", "Reroll") };
            reroll.style.position = Position.Absolute;
            reroll.style.left = 245;
            reroll.style.width = 260;
            reroll.style.top = 1060;
            reroll.style.height = 64;
            reroll.style.fontSize = 27;
            artboard.Add(reroll);
        }

        internal void ApplyReroll(int seed)
        {
            var order = new[] { 0, 1, 2, 3 };
            var random = new System.Random(seed ^ 0x6a09e667);
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            if (order[0] == 0 && order[1] == 1 && order[2] == 2) (order[0], order[1]) = (order[1], order[0]);
            for (int i = 0; i < order.Length; i++)
            {
                var button = cards[order[i]].button;
                button.style.left = i % 2 == 0 ? 75 : 395;
                button.style.top = i < 2 ? 223 : 658;
            }
        }

        internal void ShowPreparation(IReadOnlyList<V4CoreInstallation> cores, Func<int, V4PegKind, bool> finish)
        {
            preparing = true;
            foreach (var card in cards) card.button.style.display = DisplayStyle.None;
            var box = new VisualElement();
            box.style.position = Position.Absolute;
            box.style.left = 70;
            box.style.right = 70;
            box.style.top = 260;
            box.style.backgroundColor = new Color(.97f, .9f, .75f);
            box.style.paddingTop = box.style.paddingBottom = 24;
            box.style.paddingLeft = box.style.paddingRight = 24;
            box.style.fontSize = 26;
            var title = new Label(L("决战整备", "Final Preparation"));
            box.Add(title);
            var status = new Label(L("选择一根已安装的核心柱", "Select an installed core peg"));
            box.Add(status);
            var choices = new VisualElement();
            box.Add(choices);
            var replacements = new VisualElement();
            box.Add(replacements);

            for (int i = 0; i < cores.Count; i++)
            {
                int index = i;
                var core = cores[i];
                var row = new Button(() =>
                {
                    status.text = L("选择槽位 ", "Selected slot ") + (core.slot + 1);
                    replacements.Clear();
                    foreach (var (_, kind) in cards)
                    {
                        if (kind == core.kind) continue;
                        var option = new Button(() =>
                        {
                            if (!finish(index, kind)) status.text = L("保存失败，请重试", "Could not save. Try again.");
                        }) { name = "PreparationType_" + kind, text = TypeName(kind) };
                        option.style.height = 48;
                        replacements.Add(option);
                    }
                }) { name = "PreparationSlot_" + index, text = $"{core.slot + 1}. {TypeName(core.kind)}" };
                row.style.height = 47;
                choices.Add(row);
            }
            var skip = new Button(() =>
            {
                if (!finish(-1, default)) status.text = L("保存失败，请重试", "Could not save. Try again.");
            }) { name = "SkipPreparation", text = L("跳过", "Skip") };
            skip.style.height = 54;
            box.Add(skip);
            artboard.Add(box);
        }

        private static string TypeName(V4PegKind kind) => kind switch
        {
            V4PegKind.Explosion => L("爆炸柱", "Explosion"),
            V4PegKind.Burn => L("燃烧柱", "Burn"),
            V4PegKind.Lightning => L("雷电柱", "Lightning"),
            _ => L("卡牌充能柱", "Card Charge")
        };

        public void ShowError(string message, Action abandon)
        {
            if (errorLabel == null)
            {
                var error = new VisualElement();
                error.style.position = Position.Absolute;
                error.style.left = new Length(5f, LengthUnit.Percent);
                error.style.right = new Length(5f, LengthUnit.Percent);
                error.style.bottom = new Length(5f, LengthUnit.Percent);
                error.style.alignItems = Align.Center;
                errorLabel = new Label();
                errorLabel.style.color = Color.white;
                errorLabel.style.whiteSpace = WhiteSpace.Normal;
                error.Add(errorLabel);
                error.Add(new Button(abandon) { text = GameText.Tr("结束本次出征") });
                overlay.Add(error);
            }
            errorLabel.text = GameText.Tr(message);
        }

        internal void AddVictoryAd(string text, Func<System.Threading.Tasks.Task<StoreResult>> watch)
        {
            var button = new Button { name = "StoreBattleAd", text = text };
            button.style.position = Position.Absolute;
            button.style.left = 145;
            button.style.width = 460;
            button.style.top = 1140;
            button.style.height = 62;
            button.style.fontSize = 24;
            button.clicked += async () =>
            {
                button.SetEnabled(false);
                var result = await watch();
                if (button.panel == null) return;
                button.text = StoreScreenController.ResultMessage(result);
                button.SetEnabled(result == StoreResult.Cancelled || result == StoreResult.Failed);
            };
            artboard.Add(button);
        }

        public void ShowGoldSummary(string text)
        {
            var summary = new Label(text) { name = "BattleGoldSummary", pickingMode = PickingMode.Ignore };
            summary.style.position = Position.Absolute;
            summary.style.left = 0;
            summary.style.right = 0;
            summary.style.top = 64;
            summary.style.color = Color.white;
            summary.style.fontSize = 25;
            summary.style.whiteSpace = WhiteSpace.Normal;
            summary.style.unityTextAlign = TextAnchor.MiddleCenter;
            artboard.Add(summary);
        }

        public void Close() => view.RemoveFromHierarchy();
    }
}
