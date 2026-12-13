using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PinballRoguelite.Editor
{
    [InitializeOnLoad]
    public static class StarTriggerRewardUiPrefabBuilder
    {
        private const string PrefabPath = "Assets/Prefabs/UI/StarTriggerRewardUI.prefab";
        private const string UxmlPath = "Assets/UI/Toolkit/StarTriggers/StarTriggerReward.uxml";
        private const string PanelSettingsPath = "Assets/UI/Toolkit/StarTriggers/StarTriggerRewardPanelSettings.asset";
        private const string RewardArtCatalogPath = "Assets/Resources/UI/Rewards/RewardArtCatalog.asset";
        private const string UiRootPrefabPath = "Assets/Resources/Prefabs/UI.prefab";
        private const string TriggerResourcesPath = "Assets/Resources/Triggers";

        static StarTriggerRewardUiPrefabBuilder() => EditorApplication.delayCall += EnsurePrefabExists;

        [MenuItem("Pinball Roguelite/UI/Rebuild Star Trigger Reward UI Prefab (Overwrites Layout)")]
        public static void Rebuild()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/UI");
            EnsureFolder("Assets/UI");
            EnsureFolder("Assets/UI/Toolkit");
            EnsureFolder("Assets/UI/Toolkit/StarTriggers");
            EnsureFolder("Assets/Resources");
            EnsureFolder(TriggerResourcesPath);
            PanelSettings panelSettings = EnsurePanelSettings();
            ConfigurePanelSettings(panelSettings);
            EnsureTriggerAssets();
            RewardArtCatalog artCatalog = AssetDatabase.LoadAssetAtPath<RewardArtCatalog>(RewardArtCatalogPath);
            if (artCatalog == null) throw new FileNotFoundException("RewardArtCatalog is missing.", RewardArtCatalogPath);
            VisualTreeAsset visualTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            if (visualTree == null) throw new FileNotFoundException("StarTriggerReward.uxml is missing.", UxmlPath);

            GameObject root = new GameObject("StarTriggerRewardUI");
            UIDocument document = root.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = visualTree;
            document.sortingOrder = 40;
            StarTriggerRewardUIController controller = root.AddComponent<StarTriggerRewardUIController>();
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
            EnsureFolder(TriggerResourcesPath);
            EnsureTriggerAssets();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) Rebuild();
            else RegisterPrefab();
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
        }

        private static void EnsureTriggerAssets()
        {
            EnsureDefinition(TriggerId.Explosion, "Explosion", "爆炸柱", "碰撞额外造成 5 点伤害", "爆", new Color(1f, .32f, .10f), 5, 0, 0, 0);
            EnsureDefinition(TriggerId.Lightning, "Lightning", "雷电柱", "连锁 3 次，每次 2 点伤害", "雷", new Color(.30f, .72f, 1f), 2, 3, 0, 0);
            EnsureDefinition(TriggerId.Burn, "Burn", "燃烧柱", "叠加 1 层燃烧，敌回合受伤", "火", new Color(1f, .54f, .08f), 0, 0, 1, 0);
            EnsureDefinition(TriggerId.Lifesteal, "Lifesteal", "吸血柱", "额外 2 点伤害并恢复 2 HP", "吸", new Color(.25f, .92f, .48f), 2, 0, 0, 2);
            EnsureDefinition(TriggerId.Chain, "Chain", "连锁柱", "随机额外触发另一颗特殊柱", "链", new Color(.78f, .42f, 1f), 0, 0, 0, 0);
            TriggerTuning tuning = AssetDatabase.LoadAssetAtPath<TriggerTuning>($"{TriggerResourcesPath}/TriggerTuning.asset");
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<TriggerTuning>();
                AssetDatabase.CreateAsset(tuning, $"{TriggerResourcesPath}/TriggerTuning.asset");
            }
        }

        private static void EnsureDefinition(TriggerId id, string assetName, string displayName, string description, string icon, Color color,
            int damage, int lightningHits, int burnStacks, int heal)
        {
            string path = $"{TriggerResourcesPath}/Trigger_{assetName}.asset";
            TriggerDefinition definition = AssetDatabase.LoadAssetAtPath<TriggerDefinition>(path);
            if (definition == null)
            {
                definition = ScriptableObject.CreateInstance<TriggerDefinition>();
                AssetDatabase.CreateAsset(definition, path);
            }
            SerializedObject serialized = new SerializedObject(definition);
            serialized.FindProperty("_id").enumValueIndex = (int)id;
            serialized.FindProperty("_displayName").stringValue = displayName;
            serialized.FindProperty("_description").stringValue = description;
            serialized.FindProperty("_temporaryIconText").stringValue = icon;
            serialized.FindProperty("_feedbackColor").colorValue = color;
            serialized.FindProperty("_directDamage").intValue = damage;
            serialized.FindProperty("_lightningHitCount").intValue = lightningHits;
            serialized.FindProperty("_burnStacks").intValue = burnStacks;
            serialized.FindProperty("_healAmount").intValue = heal;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(definition);
        }

        private static void RegisterPrefab()
        {
            GameObject uiRoot = PrefabUtility.LoadPrefabContents(UiRootPrefabPath);
            StarTriggerRewardUiPrefabRegistry registry = uiRoot.GetComponent<StarTriggerRewardUiPrefabRegistry>();
            if (registry == null) registry = uiRoot.AddComponent<StarTriggerRewardUiPrefabRegistry>();
            StarTriggerRewardUIController prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<StarTriggerRewardUIController>();
            SerializedObject serialized = new SerializedObject(registry);
            serialized.FindProperty("_starTriggerRewardUiPrefab").objectReferenceValue = prefab;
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
