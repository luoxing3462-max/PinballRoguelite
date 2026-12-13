using System;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PinballRoguelite.Editor
{
    /// <summary>
    /// Creates an isolated scene for recording animations against the already-rigged
    /// Cerberus PSB.  It deliberately never edits the PSB importer data, bone data,
    /// Sprite Skin bindings, or source artwork.
    /// </summary>
    [InitializeOnLoad]
    public static class CerberusAnimationTestBuilder
    {
        private const string PsbPath = "Assets/Art/Characters/Enemies/Cerberus/Source/PSB/Enemy_Cerberus.psb";
        private const string PrefabPath = "Assets/Art/Characters/Enemies/Cerberus/Prefabs/Cerberus.prefab";
        private const string ControllerPath = "Assets/Art/Characters/Enemies/Cerberus/Animations/Controllers/Cerberus_Animator.controller";
        private const string ScenePath = "Assets/Scenes/AnimationTest.unity";
        private const string IdleClipPath = "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Idle/Cerberus_Idle.anim";
        private const string AttackClipPath = "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Attack/Cerberus_Attack.anim";
        private const string HitClipPath = "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Hit/Cerberus_Hit.anim";
        private const string DeathClipPath = "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Death/Cerberus_Death.anim";
        private static readonly string OneShotRequestPath = Path.GetFullPath(
            Path.Combine(Application.dataPath, "../Cache/cerberus-animation-test/build.request"));

        static CerberusAnimationTestBuilder()
        {
            // The request marker is created only by this setup task. It lets the open
            // Unity instance build the assets after compilation without touching the
            // user's currently open scene or leaving a persistent auto-builder behind.
            EditorApplication.delayCall += RunOneShotRequest;
        }

        private static void RunOneShotRequest()
        {
            if (!File.Exists(OneShotRequestPath))
                return;

            try
            {
                CreateAnimationTest();
                File.Delete(OneShotRequestPath);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        [MenuItem("Pinball Roguelite/Animation/Create Cerberus Animation Test")]
        public static void CreateAnimationTest()
        {
            EnsureDirectories();
            AssetDatabase.ImportAsset(PsbPath, ImportAssetOptions.ForceSynchronousImport);

            var sourceCharacter = FindImportedCharacter();
            if (sourceCharacter == null)
            {
                throw new InvalidOperationException(
                    $"The rigged Cerberus GameObject sub-asset was not generated from '{PsbPath}'. " +
                    "Open its Sprite Editor / Skinning Editor once, save it, then run this command again.");
            }

            var idle = EnsureClip(IdleClipPath, true);
            var attack = EnsureClip(AttackClipPath, false);
            var hit = EnsureClip(HitClipPath, false);
            var death = EnsureClip(DeathClipPath, false);
            var controller = EnsureController(idle, attack, hit, death);
            EnsurePrefab(sourceCharacter, controller);
            EnsureScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("CERBERUS ANIMATION TEST PASS: created the isolated animation test scene, prefab, controller and empty clips.");
        }

        private static void EnsureDirectories()
        {
            foreach (var relativePath in new[]
                     {
                         "Assets/Scenes",
                         "Assets/Art/Characters/Enemies/Cerberus/Prefabs",
                         "Assets/Art/Characters/Enemies/Cerberus/Animations/Controllers",
                         "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Idle",
                         "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Attack",
                         "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Hit",
                         "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Death"
                     })
                Directory.CreateDirectory(relativePath);
        }

        private static GameObject FindImportedCharacter()
        {
            var mainAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PsbPath);
            if (mainAsset != null)
                return mainAsset;

            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(PsbPath))
            {
                if (asset is GameObject gameObject)
                    return gameObject;
            }

            return null;
        }

        private static AnimationClip EnsureClip(string path, bool loops)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(path), frameRate = 60f };
                AssetDatabase.CreateAsset(clip, path);
            }

            var serializedClip = new SerializedObject(clip);
            var settings = serializedClip.FindProperty("m_AnimationClipSettings");
            if (settings != null)
            {
                settings.FindPropertyRelative("m_LoopTime").boolValue = loops;
                serializedClip.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static AnimatorController EnsureController(AnimationClip idle, AnimationClip attack, AnimationClip hit, AnimationClip death)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null)
                return controller;

            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var stateMachine = controller.layers[0].stateMachine;
            foreach (var childState in stateMachine.states)
                stateMachine.RemoveState(childState.state);

            var idleState = AddState(stateMachine, "Idle", idle, new Vector3(260f, 80f, 0f));
            AddState(stateMachine, "Attack", attack, new Vector3(500f, -40f, 0f));
            AddState(stateMachine, "Hit", hit, new Vector3(500f, 80f, 0f));
            AddState(stateMachine, "Death", death, new Vector3(500f, 200f, 0f));
            stateMachine.defaultState = idleState;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorState AddState(AnimatorStateMachine stateMachine, string name, Motion motion, Vector3 position)
        {
            var state = stateMachine.AddState(name, position);
            state.motion = motion;
            state.writeDefaultValues = false;
            return state;
        }

        private static void EnsurePrefab(GameObject sourceCharacter, RuntimeAnimatorController controller)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
                return;

            var instance = PrefabUtility.InstantiatePrefab(sourceCharacter) as GameObject;
            if (instance == null)
                throw new InvalidOperationException("Unity could not instantiate the imported Cerberus character hierarchy.");

            try
            {
                instance.name = "Cerberus";
                var animator = instance.GetComponent<Animator>();
                if (animator == null)
                    animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static void EnsureScene()
        {
            // A scene can be serialized safely while the user has an unsaved Untitled
            // scene open. In that case it may not yet have an imported SceneAsset, so
            // checking the file first avoids Unity trying to create an additive scene.
            if (File.Exists(Path.GetFullPath(ScenePath)) || AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                return;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
                throw new InvalidOperationException("The Cerberus prefab must exist before creating its animation test scene.");

            var previousActiveScene = SceneManager.GetActiveScene();
            var testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(testScene);
                var root = new GameObject("AnimationTestRoot");
                var character = PrefabUtility.InstantiatePrefab(prefab, testScene) as GameObject;
                if (character == null)
                    throw new InvalidOperationException("Unity could not instantiate Cerberus into AnimationTest.");

                character.transform.SetParent(root.transform, false);
                character.transform.localPosition = Vector3.zero;
                CreateCamera(character.transform);
                EditorSceneManager.SaveScene(testScene, ScenePath);
            }
            finally
            {
                if (previousActiveScene.IsValid() && previousActiveScene.isLoaded)
                    SceneManager.SetActiveScene(previousActiveScene);
                EditorSceneManager.CloseScene(testScene, true);
            }
        }

        private static void CreateCamera(Transform characterRoot)
        {
            var cameraObject = new GameObject("AnimationTestCamera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.11f, 0.13f, 0.19f, 1f);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 10f;

            var hasBounds = false;
            var bounds = new Bounds(characterRoot.position, Vector3.one * 2f);
            foreach (var renderer in characterRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, -5f);
            var aspect = Mathf.Max(0.5f, camera.aspect);
            camera.orthographicSize = Mathf.Max(2.5f, Mathf.Max(bounds.extents.y * 1.35f, bounds.extents.x * 1.35f / aspect));
        }
    }
}
