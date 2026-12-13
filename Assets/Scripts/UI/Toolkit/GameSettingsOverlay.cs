using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    internal sealed class GameSettingsOverlay
    {
        private const string Hidden = "settings-hidden";
        private readonly GameSettings settings;
        private readonly VisualElement root;
        private readonly VisualElement main;
        private readonly VisualElement support;
        private readonly Label feedback;
        private readonly SliderInt master;
        private readonly SliderInt music;
        private readonly Toggle vibration;
        private readonly DropdownField language;
        private bool showingSupport;
        private string feedbackZh, feedbackEn;

        internal GameSettingsOverlay(VisualElement host, GameSettings settings, Action close, StoreRuntime store = null, Action onRestored = null)
        {
            this.settings = settings;
            var layout = Resources.Load<VisualTreeAsset>("UI/Toolkit/Settings/GameSettingsOverlay");
            var template = layout.Instantiate();
            template.style.position = Position.Absolute;
            template.StretchToParentSize();
            host.Add(template);
            root = template.Q("SettingsOverlay");
            main = root.Q("SettingsMain");
            support = root.Q("SettingsSupport");
            feedback = root.Q<Label>("SettingsFeedback");
            master = root.Q<SliderInt>("MasterVolume");
            music = root.Q<SliderInt>("MusicVolume");
            vibration = root.Q<Toggle>("VibrationEnabled");
            language = root.Q<DropdownField>("LanguageMode");
            master.SetValueWithoutNotify(settings.MasterVolume);
            music.SetValueWithoutNotify(settings.MusicVolume);
            vibration.SetValueWithoutNotify(settings.VibrationEnabled);
            vibration.SetEnabled(settings.SupportsVibration);

            master.RegisterValueChangedCallback(evt =>
            {
                settings.SetMasterVolume(evt.newValue);
                Text("MasterVolumeReadout", $"{settings.MasterVolume}%");
            });
            music.RegisterValueChangedCallback(evt =>
            {
                settings.SetMusicVolume(evt.newValue);
                Text("MusicVolumeReadout", $"{settings.MusicVolume}%");
            });
            vibration.RegisterValueChangedCallback(evt => settings.SetVibration(evt.newValue));
            language.RegisterValueChangedCallback(evt =>
            {
                int index = language.choices.IndexOf(evt.newValue);
                if (index >= 0) settings.SetLanguage((GameLanguage)index);
            });
            root.Q<Button>("SettingsClose").clicked += close;
            root.Q<Button>("SettingsBack").clicked += () => ShowSupport(false);
            root.Q<Button>("SupportPrivacy").clicked += () => ShowSupport(true);
            var restore = root.Q<Button>("RestorePurchases");
            restore.clicked += async () =>
            {
                if (store?.CanRestore != true)
                {
                    ShowFeedback("购买服务暂未开放", "Purchase services are not available yet.");
                    return;
                }
                restore.SetEnabled(false);
                var result = await store.RestoreAsync();
                if (root.panel == null) return;
                restore.SetEnabled(true);
                string message = StoreScreenController.ResultMessage(result);
                ShowFeedback(message, message);
                onRestored?.Invoke();
            };
            root.Q<Button>("ContactSupport").clicked += () => OpenLink(settings.Config.supportAddress, true);
            root.Q<Button>("PrivacyPolicy").clicked += () => OpenLink(settings.Config.privacyUrl, false);
            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                if (showingSupport) ShowSupport(false);
                else close();
                evt.StopPropagation();
            });
            RefreshLanguage();
            root.Q<Button>("SettingsClose").Focus();
        }

        private void ShowSupport(bool show)
        {
            showingSupport = show;
            main.EnableInClassList(Hidden, show);
            support.EnableInClassList(Hidden, !show);
            feedback.AddToClassList(Hidden);
            RefreshLanguage();
            root.Q<Button>(show ? "SettingsBack" : "SupportPrivacy").Focus();
        }

        internal void RefreshLanguage()
        {
            Text("SettingsTitle", showingSupport ? L("支持与隐私", "Support & Privacy") : L("设置", "Settings"));
            Text("SettingsAudioTitle", L("音频", "Audio"));
            Text("MasterVolumeLabel", L("主音量", "Master volume"));
            Text("MusicVolumeLabel", L("音乐", "Music"));
            Text("MasterVolumeReadout", $"{settings.MasterVolume}%");
            Text("MusicVolumeReadout", $"{settings.MusicVolume}%");
            master.tooltip = L("主音量", "Master volume");
            music.tooltip = L("音乐", "Music");
            Text("SettingsControlsTitle", L("操作与语言", "Controls & Language"));
            vibration.label = L("震动", "Vibration");
            Text("VibrationAvailability", settings.SupportsVibration ? "" :
                L("此设备不支持游戏震动", "Vibration is unavailable on this device."));
            Text("LanguageModeLabel", L("语言", "Language"));
            language.choices = new List<string> { L("跟随系统", "System default"), "简体中文", "English" };
            language.SetValueWithoutNotify(language.choices[(int)settings.LanguageMode]);
            Text("SettingsOtherTitle", L("其他", "Other"));
            Text("SupportPrivacy", L("支持与隐私", "Support & Privacy"));
            Text("RestorePurchases", L("恢复购买", "Restore purchases"));
            Text("ContactSupport", L("联系支持", "Contact support"));
            Text("PrivacyPolicy", L("隐私政策", "Privacy policy"));
            root.Q<Button>("SettingsClose").tooltip = L("关闭", "Close");
            SetLinkState("ContactSupport", "ContactSupportStatus", settings.Config.supportAddress, true);
            SetLinkState("PrivacyPolicy", "PrivacyPolicyStatus", settings.Config.privacyUrl, false);
            Text("SettingsVersion", L($"游戏版本 {Application.version}", $"Version {Application.version}"));
            Text("SettingsBack", L("返回", "Back"));
            feedback.text = L(feedbackZh, feedbackEn);
        }

        private void SetLinkState(string button, string label, string address, bool allowsEmail)
        {
            bool configured = TryGetLink(address, allowsEmail, out _);
            root.Q<Button>(button).SetEnabled(configured);
            Text(label, configured ? "" : L("尚未配置", "Not configured"));
        }

        private static bool TryGetLink(string address, bool allowsEmail, out Uri uri)
        {
            address = address?.Trim();
            if (allowsEmail && !string.IsNullOrEmpty(address) && !address.Contains(":") && address.Contains("@"))
                address = "mailto:" + address;
            return Uri.TryCreate(address, UriKind.Absolute, out uri) &&
                ((uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(uri.Host)) ||
                (allowsEmail && uri.Scheme == Uri.UriSchemeMailto && !string.IsNullOrEmpty(uri.Host) &&
                    !string.IsNullOrEmpty(uri.UserInfo)));
        }

        private void OpenLink(string address, bool allowsEmail)
        {
            if (!TryGetLink(address, allowsEmail, out var link))
            {
                ShowFeedback("尚未配置", "Not configured");
                return;
            }
            if (link.Scheme == Uri.UriSchemeHttps && Application.internetReachability == NetworkReachability.NotReachable)
            {
                ShowFeedback("当前网络不可用，请连接网络后重试。", "No network connection. Connect and try again.");
                return;
            }
            try
            {
                Application.OpenURL(link.AbsoluteUri);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Settings] Could not open a support link: {exception.GetType().Name}");
                ShowFeedback("无法打开链接，请稍后重试。", "Could not open the link. Please try again.");
            }
        }

        private void ShowFeedback(string zh, string en)
        {
            feedbackZh = zh;
            feedbackEn = en;
            feedback.text = L(zh, en);
            feedback.RemoveFromClassList(Hidden);
        }

        private string L(string zh, string en) => settings.IsEnglish ? en : zh;

        private void Text(string name, string value) => root.Q<TextElement>(name).text = value;
    }
}
