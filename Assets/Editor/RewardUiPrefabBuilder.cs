using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite.Editor
{
    [InitializeOnLoad]
    public static class RewardUiPrefabBuilder
    {
        private const string PrefabPath = "Assets/Prefabs/UI/RewardUI.prefab";
        private const string UxmlPath = "Assets/UI/Toolkit/Rewards/RewardChoice.uxml";
        private const string PanelSettingsPath = "Assets/UI/Toolkit/Rewards/RewardPanelSettings.asset";
        private const string ArtCatalogPath = "Assets/Resources/UI/Rewards/RewardArtCatalog.asset";
        private const string UiRootPrefabPath = "Assets/Resources/Prefabs/UI.prefab";

        static RewardUiPrefabBuilder() => EditorApplication.delayCall += EnsurePrefabExists;

        [MenuItem("Pinball Roguelite/UI/Rebuild Reward UI Toolkit Prefab (Overwrites Layout)")]
        public static void Rebuild()
        {
            EnsureFolder("Assets/Prefabs"); EnsureFolder("Assets/Prefabs/UI");
            EnsureFolder("Assets/Resources"); EnsureFolder("Assets/Resources/UI"); EnsureFolder("Assets/Resources/UI/Rewards");
            PanelSettings panelSettings = EnsurePanelSettings();
            ConfigurePanelSettings(panelSettings);
            ConfigureImportedSprites();
            RewardArtCatalog artCatalog = EnsureArtCatalog();
            VisualTreeAsset visualTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            if (visualTree == null) throw new FileNotFoundException("RewardChoice.uxml is missing.", UxmlPath);

            GameObject root = new GameObject("RewardUI");
            UIDocument document = root.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = visualTree;
            RewardUIController controller = root.AddComponent<RewardUIController>();
            SerializedObject serializedController = new SerializedObject(controller);
            serializedController.FindProperty("_document").objectReferenceValue = document;
            serializedController.FindProperty("_artCatalog").objectReferenceValue = artCatalog;
            serializedController.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            RegisterPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void EnsurePrefabExists()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            ConfigurePanelSettings(EnsurePanelSettings());
            ConfigureImportedSprites();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) Rebuild(); else RegisterPrefab();
        }

        private static PanelSettings EnsurePanelSettings()
        {
            PanelSettings settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings != null) return settings;
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            return settings;
        }

        private static void ConfigurePanelSettings(PanelSettings settings)
        {
            SerializedObject serialized = new SerializedObject(settings);
            serialized.FindProperty("m_ScaleMode").enumValueIndex = 2;
            serialized.FindProperty("m_ReferenceResolution").vector2IntValue = new Vector2Int(750, 1334);
            serialized.FindProperty("m_ScreenMatchMode").enumValueIndex = 0;
            serialized.FindProperty("m_Match").floatValue = 0f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        private static RewardArtCatalog EnsureArtCatalog()
        {
            RewardArtCatalog catalog = AssetDatabase.LoadAssetAtPath<RewardArtCatalog>(ArtCatalogPath);
            if (catalog == null) { catalog = ScriptableObject.CreateInstance<RewardArtCatalog>(); AssetDatabase.CreateAsset(catalog, ArtCatalogPath); }
            SerializedObject serialized = new SerializedObject(catalog);
            SetSprite(serialized, "_background", "Assets/Art/UI/Rewards/Backgrounds/ui_reward_background.png");
            SetSprite(serialized, "_title", "Assets/Art/UI/Rewards/Decorations/ui_reward_title.png");
            SetSprite(serialized, "_confirmButton", "Assets/Art/UI/Rewards/Buttons/ui_reward_confirm_button.png");
            SetSprite(serialized, "_selectionCheck", "Assets/Art/UI/Rewards/Decorations/ui_reward_choice_check.png");
            SetSprite(serialized, "_attackCard", "Assets/Art/UI/Rewards/Cards/ui_reward_card_attack.png");
            SetSprite(serialized, "_collisionCard", "Assets/Art/UI/Rewards/Cards/ui_reward_card_collision.png");
            SetSprite(serialized, "_generalCard", "Assets/Art/UI/Rewards/Cards/ui_reward_card_general.png");
            serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssetIfDirty(catalog);
            return catalog;
        }

        private static void ConfigureImportedSprites()
        {
            string[] paths = { "Assets/Art/UI/Rewards/Backgrounds/ui_reward_background.png", "Assets/Art/UI/Rewards/Buttons/ui_reward_confirm_button.png", "Assets/Art/UI/Rewards/Cards/ui_reward_card_attack.png", "Assets/Art/UI/Rewards/Cards/ui_reward_card_collision.png", "Assets/Art/UI/Rewards/Cards/ui_reward_card_general.png", "Assets/Art/UI/Rewards/Decorations/ui_reward_choice_check.png", "Assets/Art/UI/Rewards/Decorations/ui_reward_title.png" };
            foreach (string path in paths)
            {
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed; importer.filterMode = FilterMode.Bilinear; importer.maxTextureSize = 2048;
                ConfigurePlatform(importer, "Standalone"); ConfigurePlatform(importer, "WebGL"); importer.SaveAndReimport();
            }
        }

        private static void ConfigurePlatform(TextureImporter importer, string platform)
        {
            TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platform);
            settings.name = platform; settings.overridden = true; settings.maxTextureSize = 2048; settings.format = TextureImporterFormat.RGBA32;
            settings.textureCompression = TextureImporterCompression.Uncompressed; settings.crunchedCompression = false; importer.SetPlatformTextureSettings(settings);
        }

        private static void SetSprite(SerializedObject target, string property, string path)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new FileNotFoundException($"Reward PSD export missing or not imported as Sprite: {path}");
            target.FindProperty(property).objectReferenceValue = sprite;
        }

        private static void RegisterPrefab()
        {
            GameObject uiRoot = PrefabUtility.LoadPrefabContents(UiRootPrefabPath);
            RewardUiPrefabRegistry registry = uiRoot.GetComponent<RewardUiPrefabRegistry>();
            if (registry == null) registry = uiRoot.AddComponent<RewardUiPrefabRegistry>();
            RewardUIController prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<RewardUIController>();
            SerializedObject serialized = new SerializedObject(registry);
            serialized.FindProperty("_rewardUiPrefab").objectReferenceValue = prefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(uiRoot, UiRootPrefabPath); PrefabUtility.UnloadPrefabContents(uiRoot);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/'); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
