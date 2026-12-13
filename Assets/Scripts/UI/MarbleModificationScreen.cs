using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public sealed class MarbleModificationScreen : MonoBehaviour
    {
        public event Action<int, string> ReplacementChosen;
        public event Action Declined;

        private IReadOnlyList<string> _equipped;
        private MarbleDefinition _candidate;

        public void Setup(IReadOnlyList<MarbleDefinition> candidates, IReadOnlyList<string> equipped)
        {
            _equipped = equipped;
            UiFactory.CreateImage("Background", transform, GamePalette.Background, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiFactory.CreateText("Title", transform, "弹珠改造", 52, Color.white, TextAnchor.MiddleCenter, new Vector2(.06f, .83f), new Vector2(.94f, .95f), Vector2.zero, Vector2.zero);
            UiFactory.CreateText("Subtitle", transform, "选择一颗新弹珠，再决定替换槽位 A 或 B", 27, GamePalette.Cyan, TextAnchor.MiddleCenter, new Vector2(.08f, .75f), new Vector2(.92f, .83f), Vector2.zero, Vector2.zero);
            for (int index = 0; index < candidates.Count; index++)
            {
                MarbleDefinition definition = candidates[index];
                float top = .69f - index * .19f;
                UiFactory.CreateButton("MarbleCandidate_" + definition.Id, transform, definition.DisplayName + "\n" + definition.Description,
                    definition.Color, 29, new Vector2(.10f, top - .15f), new Vector2(.90f, top), Vector2.zero, Vector2.zero, () => ShowReplacementChoice(definition));
            }
            UiFactory.CreateButton("Decline", transform, "放弃新弹珠", GamePalette.PanelLight, 26, new Vector2(.25f, .08f), new Vector2(.75f, .15f), Vector2.zero, Vector2.zero, () => Declined?.Invoke());
        }

        private void ShowReplacementChoice(MarbleDefinition candidate)
        {
            _candidate = candidate;
            foreach (Transform child in transform) Destroy(child.gameObject);
            UiFactory.CreateImage("Background", transform, GamePalette.Background, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiFactory.CreateText("Title", transform, "选择替换槽位", 52, Color.white, TextAnchor.MiddleCenter, new Vector2(.06f, .83f), new Vector2(.94f, .95f), Vector2.zero, Vector2.zero);
            UiFactory.CreateText("Subtitle", transform, "获得 " + candidate.DisplayName + "，请选择替换位置", 27, GamePalette.Cyan, TextAnchor.MiddleCenter, new Vector2(.08f, .75f), new Vector2(.92f, .83f), Vector2.zero, Vector2.zero);
            for (int slotIndex = 0; slotIndex < 2; slotIndex++)
            {
                int selectedSlot = slotIndex;
                MarbleDefinition current = MarbleCatalog.Get(_equipped != null && _equipped.Count > slotIndex ? _equipped[slotIndex] : MarbleCatalog.Normal);
                float top = .62f - slotIndex * .23f;
                UiFactory.CreateButton("ReplaceSlot_" + slotIndex, transform, $"替换槽位 {(slotIndex == 0 ? "A" : "B")}\n{current.DisplayName} → {candidate.DisplayName}",
                    candidate.Color, 31, new Vector2(.12f, top - .18f), new Vector2(.88f, top), Vector2.zero, Vector2.zero, () => ReplacementChosen?.Invoke(selectedSlot, _candidate.Id));
            }
            UiFactory.CreateButton("Decline", transform, "放弃新弹珠", GamePalette.PanelLight, 26, new Vector2(.25f, .10f), new Vector2(.75f, .17f), Vector2.zero, Vector2.zero, () => Declined?.Invoke());
        }
    }
}
