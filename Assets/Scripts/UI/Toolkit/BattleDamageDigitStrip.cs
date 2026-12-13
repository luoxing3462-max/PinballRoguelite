using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    /// <summary>
    /// Builds the central HUD damage value from the supplied 0–9 art sheet. This is presentation
    /// only: gameplay continues to provide the calculated integer through SetAttackPreview.
    /// </summary>
    public sealed class BattleDamageDigitStrip
    {
        private const string DigitsResourcePath = "UI/Battle/HUD/num_1";
        private const int DigitCount = 10;

        private readonly VisualElement container;
        private readonly List<VisualElement> digitElements = new List<VisualElement>();
        private readonly Sprite[] digitSprites = new Sprite[DigitCount];
        private float targetDigitWidth;
        private float targetDigitHeight;

        public BattleDamageDigitStrip(VisualElement digitsContainer)
        {
            container = digitsContainer;
            Texture2D digitsTexture = Resources.Load<Texture2D>(DigitsResourcePath);
            if (digitsTexture == null)
            {
                Debug.LogError($"Missing HUD damage digit art at Resources/{DigitsResourcePath}.png");
                return;
            }

            float sourceDigitWidth = (float)digitsTexture.width / DigitCount;
            targetDigitWidth = sourceDigitWidth;
            targetDigitHeight = digitsTexture.height;
            for (int digit = 0; digit < DigitCount; digit++)
                digitSprites[digit] = Sprite.Create(digitsTexture, new Rect(sourceDigitWidth * digit, 0f, sourceDigitWidth, digitsTexture.height),
                    new Vector2(.5f, .5f), 100f);
        }

        public void SetValue(int value)
        {
            if (container == null || digitSprites[0] == null) return;
            string valueText = Mathf.Max(0, value).ToString();
            EnsureElements(valueText.Length);
            for (int index = 0; index < digitElements.Count; index++)
            {
                bool isVisible = index < valueText.Length;
                VisualElement element = digitElements[index];
                element.style.display = isVisible ? DisplayStyle.Flex : DisplayStyle.None;
                if (isVisible) element.style.backgroundImage = new StyleBackground(digitSprites[valueText[index] - '0']);
            }
        }

        public void Dispose()
        {
            foreach (Sprite sprite in digitSprites)
                if (sprite != null) Object.Destroy(sprite);
        }

        private void EnsureElements(int count)
        {
            while (digitElements.Count < count)
            {
                var element = new VisualElement { pickingMode = PickingMode.Ignore };
                element.AddToClassList("attack-preview-digit");
                element.style.width = targetDigitWidth;
                element.style.height = targetDigitHeight;
                container.Add(element);
                digitElements.Add(element);
            }
        }
    }
}
