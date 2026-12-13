using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PinballRoguelite
{
    public sealed class CoreTriggerSelectionScreen : MonoBehaviour
    {
        private const float PanelReadyTimeout = 1f;

        public event Action<TriggerId> CoreSelected;

        private CoreSelectionUIController _view;

        public void Setup(CoreSelectionUIController prefab)
        {
            if (prefab == null) throw new MissingReferenceException("CoreSelectionUI prefab is required for opening-core selection.");
            _view = Instantiate(prefab, transform);
            _view.name = "CoreTriggerSelectionUI";
            StartCoroutine(OpenWhenReady());
        }

        private IEnumerator OpenWhenReady()
        {
            List<TriggerDefinition> offers = new List<TriggerDefinition>
            {
                TriggerCatalog.Get(TriggerId.Explosion),
                TriggerCatalog.Get(TriggerId.Lightning),
                TriggerCatalog.Get(TriggerId.Burn),
                TriggerCatalog.Get(TriggerId.Lifesteal)
            };
            float elapsed = 0f;
            while (elapsed < PanelReadyTimeout)
            {
                if (_view != null && _view.TryInitialize(offers, SelectCore)) yield break;
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            throw new MissingReferenceException("CoreSelectionUI could not bind its four card elements.");
        }

        private void SelectCore(TriggerId triggerId)
        {
            CoreSelected?.Invoke(triggerId);
        }

        private void Update()
        {
            // The opening selection has its own UIDocument.  On some editor/input-module
            // combinations a full-screen Toolkit panel consumes the click before Button.clicked.
            // Route the identical authored hit test as a fallback so the run can always enter
            // the real V4 gameplay screen after confirming a core.
            if (Input.GetMouseButtonDown(0))
                _view?.TryProcessScreenPosition(Input.mousePosition);
        }

        private void OnDisable()
        {
            if (_view == null) return;
            _view.Hide();
            if (_view.gameObject.activeSelf) _view.gameObject.SetActive(false);
        }
    }
}
