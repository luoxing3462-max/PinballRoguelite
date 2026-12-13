using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite.Editor
{
    [InitializeOnLoad]
    public static class CoreSelectionUiPrefabBuilder
    {
        private const string PrefabPath = "Assets/Prefabs/UI/CoreSelectionUI.prefab";
        private const string UxmlPath = "Assets/UI/Toolkit/CoreSelection/CoreSelectionUI.uxml";
        private const string PanelSettingsPath = "Assets/UI/Toolkit/CoreSelection/CoreSelectionPanelSettings.asset";
        private const string ArtCatalogPath = "Assets/Resources/UI/CoreSelection/CoreSelectionArtCatalog.asset";
        private const string UiRootPrefabPath = "Assets/Resources/Prefabs/UI.prefab";

        static CoreSelectionUiPrefabBuilder() => EditorApplication.delayCall += EnsurePrefabExists;

        [MenuItem("Pinball Roguelite/UI/Rebuild Core Selection UI Prefab (Overwrites Layout)")]
        public static void Rebuild()
        {
            EnsureFolders();
            PanelSettings panelSettings = EnsurePanelSettings();
            ConfigurePanelSettings(panelSettings);
            ConfigureImportedSprites();
            CoreSelectionArtCatalog artCatalog = EnsureArtCatalog();
            VisualTreeAsset visualTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            if (visualTree == null) throw new FileNotFoundException("CoreSelectionUI.uxml is missing.", UxmlPath);

            GameObject root = new GameObject("CoreSelectionUI");
            UIDocument document = root.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = visualTree;
            document.sortingOrder = 45;
            CoreSelectionUIController controller = root.AddComponent<CoreSelectionUIController>();
            SerializedObject serialized = new SerializedObject(controller);
            serialized.FindProperty("_document").objectReferenceValue = document;
            serialized.FindProperty("_artCatalog").objectReferenceValue = artCatalog;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            RegisterPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void EnsurePrefabExists()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            EnsureFolders();
            ConfigurePanelSettings(EnsurePanelSettings());
            ConfigureImportedSprites();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
                Rebuild();
            else
                RegisterPrefab();
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/UI");
            EnsureFolder("Assets/UI");
            EnsureFolder("Assets/UI/Toolkit");
            EnsureFolder("Assets/UI/Toolkit/CoreSelection");
            EnsureFolder("Assets/Resources");
            EnsureFolder("Assets/Resources/UI");
            EnsureFolder("Assets/Resources/UI/CoreSelection");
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

        private static CoreSelectionArtCatalog EnsureArtCatalog()
        {
            CoreSelectionArtCatalog catalog = AssetDatabase.LoadAssetAtPath<CoreSelectionArtCatalog>(ArtCatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CoreSelectionArtCatalog>();
                AssetDatabase.CreateAsset(catalog, ArtCatalogPath);
            }
            SerializedObject serialized = new SerializedObject(catalog);
            SetSprite(serialized, "_background", "Assets/Art/UI/CoreSelection/Backgrounds/ui_core_selection_background.png");
            SetSprite(serialized, "_header", "Assets/Art/UI/CoreSelection/Headers/ui_core_selection_header.png");
            SetSprite(serialized, "_selectionCheck", "Assets/Art/UI/CoreSelection/Decorations/ui_core_selection_confirm_label.png");
            SetSprite(serialized, "_confirmButton", "Assets/Art/UI/CoreSelection/Buttons/ui_core_selection_confirm_button.png");
            SetSprite(serialized, "_explosionCard", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_explosion.png");
            SetSprite(serialized, "_explosionRibbon", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_explosion_ribbon.png");
            SetSprite(serialized, "_lightningCard", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lightning.png");
            SetSprite(serialized, "_lightningRibbon", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lightning_ribbon.png");
            SetSprite(serialized, "_burnCard", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_burn.png");
            SetSprite(serialized, "_burnRibbon", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_burn_ribbon.png");
            SetSprite(serialized, "_lifestealCard", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lifesteal.png");
            SetSprite(serialized, "_lifestealRibbon", "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lifesteal_ribbon.png");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            return catalog;
        }

        private static void ConfigureImportedSprites()
        {
            string[] paths =
            {
                "Assets/Art/UI/CoreSelection/Backgrounds/ui_core_selection_background.png",
                "Assets/Art/UI/CoreSelection/Headers/ui_core_selection_header.png",
                "Assets/Art/UI/CoreSelection/Decorations/ui_core_selection_confirm_label.png",
                "Assets/Art/UI/CoreSelection/Buttons/ui_core_selection_confirm_button.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_explosion.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_explosion_ribbon.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lightning.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lightning_ribbon.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_burn.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_burn_ribbon.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lifesteal.png",
                "Assets/Art/UI/CoreSelection/Cards/ui_core_card_lifesteal_ribbon.png"
            };
            foreach (string path in paths)
            {
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 2048;
                ConfigurePlatform(importer, "Standalone");
                ConfigurePlatform(importer, "WebGL");
                importer.SaveAndReimport();
            }
        }

        private static void ConfigurePlatform(TextureImporter importer, string platform)
        {
            TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platform);
            settings.name = platform;
            settings.overridden = true;
            settings.maxTextureSize = 2048;
            settings.format = TextureImporterFormat.RGBA32;
            settings.textureCompression = TextureImporterCompression.Uncompressed;
            settings.crunchedCompression = false;
            importer.SetPlatformTextureSettings(settings);
        }

        private static void SetSprite(SerializedObject target, string propertyName, string path)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null)
                throw new FileNotFoundException($"Core-selection PSD export missing or not imported as Sprite: {path}");
            target.FindProperty(propertyName).objectReferenceValue = sprite;
        }

        private static void RegisterPrefab()
        {
            GameObject uiRoot = PrefabUtility.LoadPrefabContents(UiRootPrefabPath);
            CoreSelectionUiPrefabRegistry registry = uiRoot.GetComponent<CoreSelectionUiPrefabRegistry>();
            if (registry == null) registry = uiRoot.AddComponent<CoreSelectionUiPrefabRegistry>();
            CoreSelectionUIController prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<CoreSelectionUIController>();
            SerializedObject serialized = new SerializedObject(registry);
            serialized.FindProperty("_coreSelectionUiPrefab").objectReferenceValue = prefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(uiRoot, UiRootPrefabPath);
            PrefabUtility.UnloadPrefabContents(uiRoot);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
