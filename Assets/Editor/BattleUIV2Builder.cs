using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UIElements;

namespace PinballRoguelite.Editor
{
    public static class BattleUIV2Builder
    {
        private const string PrefabPath = "Assets/Prefabs/UI/BattleUI_V2.prefab";
        private const string UxmlPath = "Assets/UI/Toolkit/BattleV2/BattleScreenV2.uxml";
        private const string PanelSettingsPath = "Assets/UI/Toolkit/BattleV2/BattleUIV2PanelSettings.asset";
        private const string TestScenePath = "Assets/Scenes/BattleUIV2_Test.unity";
        private const string FontPath = "Assets/UI/Gameplay/Fonts/方正粗圆_GBK.ttf";

        [MenuItem("Pinball Roguelite/UI/Build Battle UI V2 Test")]
        public static void BuildTestArtifacts()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/UI");
            BattleArtCatalog artCatalog = BattleArtCatalogBuilder.EnsureCatalog();
            PanelSettings panelSettings = EnsurePanelSettings();
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Font dynamicFont = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (uxml == null) throw new FileNotFoundException("BattleScreenV2.uxml is missing.", UxmlPath);
            if (dynamicFont == null) throw new FileNotFoundException("方正粗圆_GBK.ttf is missing.", FontPath);

            GameObject root = new GameObject("BattleUI_V2");
            UIDocument document = root.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            BattleUIV2Controller controller = root.AddComponent<BattleUIV2Controller>();
            controller.ApplyPrefabBindings(document, artCatalog, dynamicFont, true);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            CreateTestScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("PINBALL BATTLE UI V2: prefab and isolated visual test scene are ready.");
        }

        [MenuItem("Pinball Roguelite/UI/Build Battle UI V2 Preview Player")]
        public static void BuildPreviewPlayer()
        {
            BuildTestArtifacts();
            string previewDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Cache", "BattleUIV2Preview"));
            Directory.CreateDirectory(previewDirectory);
            string playerPath = Path.Combine(previewDirectory, "BattleUIV2Preview.exe");
            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { TestScenePath },
                locationPathName = playerPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException($"BattleUI V2 preview build failed: {report.summary.result}.");

            Debug.Log($"PINBALL BATTLE UI V2: preview player written to {playerPath}.");
        }

        [MenuItem("Pinball Roguelite/UI/Connect Battle UI V2 To Runtime")]
        public static void ConnectToRuntime()
        {
            const string uiRootPath = "Assets/Resources/Prefabs/UI.prefab";
            GameObject uiRoot = AssetDatabase.LoadAssetAtPath<GameObject>(uiRootPath);
            GameObject battleUiV2 = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (uiRoot == null) throw new FileNotFoundException("Runtime UI root is missing.", uiRootPath);
            if (battleUiV2 == null) throw new FileNotFoundException("BattleUI_V2 prefab is missing.", PrefabPath);

            GameplayUiPrefabRegistry registry = uiRoot.GetComponent<GameplayUiPrefabRegistry>();
            BattleUIV2Controller controller = battleUiV2.GetComponent<BattleUIV2Controller>();
            if (registry == null) throw new MissingComponentException("UI.prefab is missing GameplayUiPrefabRegistry.");
            if (controller == null) throw new MissingComponentException("BattleUI_V2.prefab is missing BattleUIV2Controller.");

            SerializedObject serializedRegistry = new SerializedObject(registry);
            serializedRegistry.FindProperty("_battleUiV2Prefab").objectReferenceValue = controller;
            serializedRegistry.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(registry);
            PrefabUtility.SavePrefabAsset(uiRoot);
            AssetDatabase.SaveAssets();
            Debug.Log("PINBALL BATTLE UI V2: runtime registry now points to BattleUI_V2.");
        }

        private static PanelSettings EnsurePanelSettings()
        {
            PanelSettings panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (panelSettings == null)
            {
                panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panelSettings, PanelSettingsPath);
            }

            // Use the exact same serialized configuration pattern as the working
            // standalone LevelMap and MarbleSelection Toolkit panels.  This
            // avoids the DPI-driven scaling that caused the previous screens to
            // overflow a 750x1334 Game View.
            SerializedObject serialized = new SerializedObject(panelSettings);
            serialized.FindProperty("m_ScaleMode").enumValueIndex = 2;
            serialized.FindProperty("m_ReferenceResolution").vector2IntValue = new Vector2Int(750, 1334);
            serialized.FindProperty("m_ScreenMatchMode").enumValueIndex = 0;
            serialized.FindProperty("m_Match").floatValue = 0f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(panelSettings);
            return panelSettings;
        }

        private static void CreateTestScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject cameraObject = new GameObject("Preview Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            cameraObject.tag = "MainCamera";

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (instance == null) throw new MissingReferenceException("BattleUI_V2 prefab could not be instantiated for its test scene.");
            instance.name = "BattleUI_V2";
            new GameObject("BattleUIV2PreviewCapture").AddComponent<BattleUIV2PreviewCapture>();
            EditorSceneManager.SaveScene(scene, TestScenePath);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
