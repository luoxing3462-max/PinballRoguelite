using System;
using System.Globalization;
using UnityEngine;

namespace PinballRoguelite
{
    [Serializable]
    public sealed class PlayerProfile
    {
        public const string DefaultName = "冒险家";
        public const int MaxNameLength = 16;
        public const string HiddenRegion = "hidden";

        [SerializeField] private string profileId;
        [SerializeField] private string displayName = DefaultName;
        [SerializeField] private string selectedAvatarId;
        [SerializeField] private string selectedAvatarFrameId;
        [SerializeField] private string regionCode = "";

        public string ProfileId => profileId;
        public string DisplayName => displayName;
        public string SelectedAvatarId => selectedAvatarId;
        public string SelectedAvatarFrameId => selectedAvatarFrameId;
        public string RegionCode => regionCode;

        internal PlayerProfile(string id, string name, string avatar, string frame, string region)
        {
            profileId = id;
            displayName = name;
            selectedAvatarId = avatar;
            selectedAvatarFrameId = frame;
            regionCode = region;
        }

        internal static PlayerProfile Normalize(PlayerProfile profile, bool createId, Func<string, bool> owned = null)
        {
            var catalog = ProfileCatalog.Instance;
            string id = profile?.ProfileId;
            if (string.IsNullOrWhiteSpace(id) && createId) id = Guid.NewGuid().ToString("N");
            if (!TryNormalizeName(profile?.DisplayName, out var name)) name = DefaultName;
            var avatar = catalog.FindAvatar(profile?.SelectedAvatarId);
            var frame = catalog.FindFrame(profile?.SelectedAvatarFrameId);
            string region = profile?.RegionCode ?? "";
            return new PlayerProfile(id, name, avatar != null && (avatar.unlocked || owned?.Invoke("avatar:" + avatar.id) == true) ? avatar.id : catalog.defaultAvatarId,
                frame != null && (frame.unlocked || owned?.Invoke("frame:" + frame.id) == true) ? frame.id : catalog.defaultFrameId,
                IsRegionCode(region) ? region : "");
        }

        internal static bool TryNormalizeName(string value, out string name)
        {
            name = null;
            if (value == null || value.Length > 64) return false;
            for (int i = 0; i < value.Length; i++)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(value, i);
                if (category == UnicodeCategory.Control || category == UnicodeCategory.Format ||
                    category == UnicodeCategory.LineSeparator || category == UnicodeCategory.ParagraphSeparator ||
                    category == UnicodeCategory.Surrogate) return false;
                if (char.IsHighSurrogate(value[i])) i++;
            }
            var trimmed = value.Trim();
            int count = new StringInfo(trimmed).LengthInTextElements;
            if (count == 0 || count > MaxNameLength) return false;
            name = trimmed;
            return true;
        }

        internal static bool IsRegionCode(string code) => code != null && (code.Length == 0 || code == HiddenRegion ||
            (code.Length == 2 && code[0] >= 'A' && code[0] <= 'Z' && code[1] >= 'A' && code[1] <= 'Z'));
    }

    [Serializable]
    internal sealed class ProfileCosmetic
    {
        public string id, name, english, image, color;
        public bool unlocked;
        public bool placeholder;
        [NonSerialized] private Texture2D texture;
        [NonSerialized] private bool loaded;
        internal Texture2D Texture
        {
            get
            {
                if (!loaded && !string.IsNullOrEmpty(image))
                {
                    texture = Resources.Load<Texture2D>(image);
                    loaded = true;
                }
                return texture;
            }
        }
    }

    [Serializable]
    internal sealed class ProfileCatalog
    {
        public string defaultAvatarId, defaultFrameId;
        public ProfileCosmetic[] avatars, frames;
        private static ProfileCatalog instance;
        internal static ProfileCatalog Instance => instance ??= Load();

        private static ProfileCatalog Load()
        {
            var asset = Resources.Load<TextAsset>("UI/Toolkit/Profile/ProfileCosmetics");
            var catalog = asset == null ? null : JsonUtility.FromJson<ProfileCatalog>(asset.text);
            if (catalog?.avatars == null || catalog.frames == null ||
                catalog.FindAvatar(catalog.defaultAvatarId)?.unlocked != true ||
                catalog.FindFrame(catalog.defaultFrameId)?.unlocked != true)
                throw new InvalidOperationException("Profile cosmetic defaults are missing or locked.");
            return catalog;
        }

        internal ProfileCosmetic FindAvatar(string id) => Array.Find(avatars, item => item.id == id);
        internal ProfileCosmetic FindFrame(string id) => Array.Find(frames, item => item.id == id);
    }
}
