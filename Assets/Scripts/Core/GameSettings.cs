using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace PinballRoguelite
{
    internal enum GameLanguage { System, SimplifiedChinese, English }

    internal sealed class GameSettings
    {
        private const string PreferencesKey = "PinballRoguelite.Settings.v1";

        [Serializable]
        internal sealed class Defaults
        {
            public int masterVolume = 80;
            public int musicVolume = 45;
            public string musicResource = "";
            public string supportAddress = "";
            public string privacyUrl = "";
        }

        [Serializable]
        private sealed class Preferences
        {
            public int masterVolume;
            public int musicVolume;
            public bool vibrationEnabled = true;
            public GameLanguage languageMode;
        }

        private readonly Preferences preferences;
        private readonly AudioMixer mixer;
        private AudioSource music;
        private bool? supportsVibration;
        private static readonly SystemLocaleSelector SystemLocale = new SystemLocaleSelector();
        private static SupportedLocales supportedLocales;
        internal readonly Defaults Config;
        internal static GameSettings Current { get; private set; }
        internal int MasterVolume => preferences.masterVolume;
        internal int MusicVolume => preferences.musicVolume;
        internal bool VibrationEnabled => preferences.vibrationEnabled;
        internal GameLanguage LanguageMode => preferences.languageMode;
        internal bool IsEnglish { get; private set; }
        internal event Action LanguageChanged;

        internal static GameSettings Initialize(GameObject owner)
        {
            Current = new GameSettings();
            Current.AttachAudio(owner);
            return Current;
        }

        private GameSettings()
        {
            Config = new Defaults();
            var defaults = Resources.Load<TextAsset>("Settings/GameSettingsDefaults");
            if (defaults != null) JsonUtility.FromJsonOverwrite(defaults.text, Config);
            preferences = new Preferences { masterVolume = Config.masterVolume, musicVolume = Config.musicVolume };
            string saved = PlayerPrefs.GetString(PreferencesKey, "");
            try
            {
                if (!string.IsNullOrEmpty(saved)) JsonUtility.FromJsonOverwrite(saved, preferences);
            }
            catch (ArgumentException)
            {
                preferences = new Preferences { masterVolume = Config.masterVolume, musicVolume = Config.musicVolume };
            }
            preferences.masterVolume = Mathf.Clamp(preferences.masterVolume, 0, 100);
            preferences.musicVolume = Mathf.Clamp(preferences.musicVolume, 0, 100);
            if (!Enum.IsDefined(typeof(GameLanguage), preferences.languageMode))
                preferences.languageMode = GameLanguage.System;
            mixer = Resources.Load<AudioMixer>("Settings/GameAudio");
            RefreshSystemLanguage();
        }

        private void AttachAudio(GameObject owner)
        {
            music = owner.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            RouteSfxOrMusic(music, "Music");
        }

        internal void StartAudio()
        {
            ApplyAudio();
            if (music == null || string.IsNullOrWhiteSpace(Config.musicResource)) return;
            music.clip = Resources.Load<AudioClip>(Config.musicResource);
            if (music.clip != null) music.Play();
        }

        internal void RouteSfx(AudioSource source) => RouteSfxOrMusic(source, "SFX");

        private void RouteSfxOrMusic(AudioSource source, string bus)
        {
            if (mixer == null) return;
            var groups = mixer.FindMatchingGroups(bus);
            if (groups.Length > 0) source.outputAudioMixerGroup = groups[0];
        }

        private void ApplyAudio()
        {
            AudioListener.volume = MasterVolume / 100f;
            if (music != null)
            {
                music.mute = MusicVolume == 0;
                if (music.outputAudioMixerGroup != null && mixer.SetFloat("MusicVolume", ToDecibels(MusicVolume)))
                    music.volume = 1f;
                else
                    music.volume = MusicVolume / 100f;
            }
        }

        private static float ToDecibels(int percent) => percent == 0 ? -80f : 20f * Mathf.Log10(percent / 100f);

        internal void SetMasterVolume(int value)
        {
            preferences.masterVolume = Mathf.Clamp(value, 0, 100);
            ApplyAudio();
            Save();
        }

        internal void SetMusicVolume(int value)
        {
            preferences.musicVolume = Mathf.Clamp(value, 0, 100);
            ApplyAudio();
            Save();
        }

        internal void SetVibration(bool value)
        {
            preferences.vibrationEnabled = value;
            Save();
        }

        internal void SetLanguage(GameLanguage value)
        {
            if (!Enum.IsDefined(typeof(GameLanguage), value)) return;
            preferences.languageMode = value;
            Save();
            RefreshSystemLanguage();
        }

        internal void RefreshSystemLanguage()
        {
            bool english = LanguageMode == GameLanguage.English ||
                (LanguageMode == GameLanguage.System && ResolveSystemEnglish());
            if (IsEnglish == english) return;
            IsEnglish = english;
            LanguageChanged?.Invoke();
        }

        private void Save() => PlayerPrefs.SetString(PreferencesKey, JsonUtility.ToJson(preferences));
        internal void Flush() => PlayerPrefs.Save();

        private static bool ResolveSystemEnglish()
        {
            supportedLocales ??= new SupportedLocales();
            return SystemLocale.GetStartupLocale(supportedLocales)?.Identifier.Code == "en";
        }

        private sealed class SupportedLocales : ILocalesProvider
        {
            public List<Locale> Locales { get; } = new List<Locale>
                { Locale.CreateLocale("zh"), Locale.CreateLocale("zh-Hans"), Locale.CreateLocale("en") };
            public Locale GetLocale(LocaleIdentifier id) => Locales.Find(locale => locale.Identifier == id);
            public void AddLocale(Locale locale) => Locales.Add(locale);
            public bool RemoveLocale(Locale locale) => Locales.Remove(locale);
        }

        internal bool SupportsVibration => supportsVibration ??= ProbeVibration();

        private static bool ProbeVibration()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var vibrator = activity?.Call<AndroidJavaObject>("getSystemService", "vibrator");
                return vibrator != null && vibrator.Call<bool>("hasVibrator");
            }
            catch (AndroidJavaException)
            {
                return false;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            return Application.isMobilePlatform && SystemInfo.deviceModel.StartsWith("iPhone", StringComparison.Ordinal);
#else
            return false;
#endif
        }

        internal void PlayImportantFeedback()
        {
            if (!VibrationEnabled || !SupportsVibration) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            activity?.Call("runOnUiThread", new AndroidJavaRunnable(PlayAndroidFeedback));
#elif UNITY_IOS && !UNITY_EDITOR
            PinballPlayImpactFeedback();
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void PinballPlayImpactFeedback();
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        private void PlayAndroidFeedback()
        {
            if (!VibrationEnabled) return;
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var window = activity?.Call<AndroidJavaObject>("getWindow");
                using var view = window?.Call<AndroidJavaObject>("getDecorView");
                using var constants = new AndroidJavaClass("android.view.HapticFeedbackConstants");
                view?.Call<bool>("performHapticFeedback", constants.GetStatic<int>("CLOCK_TICK"));
            }
            catch (AndroidJavaException exception)
            {
                Debug.LogWarning($"[Settings] Vibration unavailable: {exception.Message}");
            }
        }
#endif
    }
}
