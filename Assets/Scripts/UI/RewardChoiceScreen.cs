using System;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public sealed class RewardChoiceScreen : MonoBehaviour
    {
        public event Action<RunEffectId> ChoiceSelected;

        private RewardUIController _toolkitView;

        public void Setup(RewardUIController prefab, string title, string subtitle, IReadOnlyList<EffectOffer> offers)
        {
            if (prefab == null) throw new MissingReferenceException("RewardUI.prefab is not assigned.");
            _toolkitView = Instantiate(prefab, transform);
            _toolkitView.name = "RewardUI";
            _toolkitView.Initialize(title, subtitle, offers, OnRewardConfirmed);
        }

        private void OnDisable()
        {
            if (_toolkitView == null) return;
            _toolkitView.Hide();
            if (_toolkitView.gameObject.activeSelf) _toolkitView.gameObject.SetActive(false);
        }

        private void OnRewardConfirmed(RunEffectId effectId)
        {
            ChoiceSelected?.Invoke(effectId);
        }
    }
}
