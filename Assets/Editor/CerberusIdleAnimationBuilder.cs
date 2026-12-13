using System;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PinballRoguelite.Editor
{
    /// <summary>
    /// Authors only editable Transform curves for the existing PSB-generated Cerberus rig.
    /// It never writes PSB import data, Sprite Skin bindings, bone geometry, or weights.
    /// The one-shot request is intentionally checked only after Unity completes a domain reload.
    /// </summary>
    [InitializeOnLoad]
    public static class CerberusIdleAnimationBuilder
    {
        private const float Duration = 1.8f;
        private const string PrefabPath = "Assets/Art/Characters/Enemies/Cerberus/Prefabs/Cerberus.prefab";
        private const string ClipPath = "Assets/Art/Characters/Enemies/Cerberus/Animations/Clips/Idle/Cerberus_Idle.anim";
        private const string ControllerPath = "Assets/Art/Characters/Enemies/Cerberus/Animations/Controllers/Cerberus_Animator.controller";
        private static readonly string OneShotRequestPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Cache/cerberus-animation-test/build-idle.request"));

        static CerberusIdleAnimationBuilder()
        {
            EditorApplication.delayCall += RunOneShotRequest;
        }

        [MenuItem("Pinball Roguelite/Animation/Rebuild Cerberus Idle Curves")]
        public static void RebuildIdleCurves()
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (clip == null || prefab == null || controller == null)
                throw new InvalidOperationException("Cerberus prefab, Idle clip, and Animator Controller must exist before creating the Idle animation.");

            GameObject previewInstance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (previewInstance == null) throw new InvalidOperationException("Unity could not instantiate the existing Cerberus prefab for animation authoring.");

            try
            {
                Transform body = FindBone(previewInstance.transform, "bone_1");
                Transform rightHead = FindBone(previewInstance.transform, "bone_1/bone_2");
                Transform tail = FindBone(previewInstance.transform, "bone_1/bone_4");
                Transform leftHead = FindBone(previewInstance.transform, "bone_1/bone_5");

                ClearCurves(clip);
                SetOffsetCurve(clip, "bone_1", "m_LocalPosition.y", body.localPosition.y,
                    new[] { 0f, 0.45f, 0.9f, 1.35f, Duration }, new[] { 0f, 0.025f, 0f, -0.025f, 0f });
                SetScaleCurve(clip, "bone_1", "m_LocalScale.x", body.localScale.x,
                    new[] { 0f, 0.45f, 0.9f, 1.35f, Duration }, new[] { 1f, 1.01f, 1.015f, 1.005f, 1f });
                SetScaleCurve(clip, "bone_1", "m_LocalScale.y", body.localScale.y,
                    new[] { 0f, 0.45f, 0.9f, 1.35f, Duration }, new[] { 1f, 1.02f, 1.01f, 0.99f, 1f });

                SetOffsetCurve(clip, "bone_1/bone_5", "localEulerAnglesRaw.z", SignedAngle(leftHead.localEulerAngles.z),
                    new[] { 0f, 0.45f, 0.9f, 1.35f, Duration }, new[] { 0f, 3f, 0f, -3f, 0f });
                SetOffsetCurve(clip, "bone_1/bone_2", "localEulerAnglesRaw.z", SignedAngle(rightHead.localEulerAngles.z),
                    new[] { 0f, 0.3f, 0.75f, 1.2f, 1.65f, Duration }, new[] { -2.35f, 0f, 4f, 0f, -4f, -2.35f });
                SetOffsetCurve(clip, "bone_1/bone_4", "localEulerAnglesRaw.z", SignedAngle(tail.localEulerAngles.z),
                    new[] { 0f, 0.225f, 0.45f, 0.675f, 0.9f, 1.125f, 1.35f, 1.575f, Duration }, new[] { 0f, 8f, 0f, -8f, 0f, 8f, 0f, -8f, 0f });

                ConfigureClip(clip);
                SetIdleAsDefault(controller, clip);
                ValidateClip(clip);
                ValidatePreviewSample(clip, previewInstance, body, leftHead, rightHead, tail);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("CERBERUS IDLE PASS: authored 1.8-second looping Transform curves for the existing bone_1, bone_2, bone_4, and bone_5 rig.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(previewInstance);
            }
        }

        private static void RunOneShotRequest()
        {
            if (!File.Exists(OneShotRequestPath)) return;
            try
            {
                RebuildIdleCurves();
                File.Delete(OneShotRequestPath);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private static Transform FindBone(Transform root, string path)
        {
            Transform bone = root.Find(path);
            if (bone == null) throw new InvalidOperationException($"Cerberus rig does not contain the expected existing bone path '{path}'.");
            return bone;
        }

        private static void ClearCurves(AnimationClip clip)
        {
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                AnimationUtility.SetEditorCurve(clip, binding, null);
            foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                AnimationUtility.SetObjectReferenceCurve(clip, binding, null);
        }

        private static void SetOffsetCurve(AnimationClip clip, string path, string property, float baseline, float[] times, float[] offsets)
        {
            SetCurve(clip, path, property, times, AddBaseline(baseline, offsets));
        }

        private static void SetScaleCurve(AnimationClip clip, string path, string property, float baseline, float[] times, float[] multipliers)
        {
            var values = new float[multipliers.Length];
            for (int index = 0; index < multipliers.Length; index++) values[index] = baseline * multipliers[index];
            SetCurve(clip, path, property, times, values);
        }

        private static float[] AddBaseline(float baseline, float[] offsets)
        {
            var values = new float[offsets.Length];
            for (int index = 0; index < offsets.Length; index++) values[index] = baseline + offsets[index];
            return values;
        }

        private static void SetCurve(AnimationClip clip, string path, string property, float[] times, float[] values)
        {
            if (times.Length != values.Length) throw new ArgumentException("Animation curve times and values must have the same length.");
            var keys = new Keyframe[times.Length];
            for (int index = 0; index < keys.Length; index++) keys[index] = new Keyframe(times[index], values[index], 0f, 0f);
            var curve = new AnimationCurve(keys);
            for (int index = 1; index < curve.length - 1; index++) curve.SmoothTangents(index, 0f);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), curve);
        }

        private static void ConfigureClip(AnimationClip clip)
        {
            clip.frameRate = 60f;
            var serializedClip = new SerializedObject(clip);
            SerializedProperty settings = serializedClip.FindProperty("m_AnimationClipSettings");
            settings.FindPropertyRelative("m_StartTime").floatValue = 0f;
            settings.FindPropertyRelative("m_StopTime").floatValue = Duration;
            settings.FindPropertyRelative("m_LoopTime").boolValue = true;
            settings.FindPropertyRelative("m_LoopBlend").boolValue = true;
            serializedClip.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(clip);
        }

        private static void SetIdleAsDefault(AnimatorController controller, AnimationClip clip)
        {
            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
            AnimatorState idleState = null;
            foreach (ChildAnimatorState childState in stateMachine.states)
                if (childState.state.name == "Idle") idleState = childState.state;
            if (idleState == null) throw new InvalidOperationException("Cerberus Animator Controller is missing its Idle state.");
            idleState.motion = clip;
            stateMachine.defaultState = idleState;
            EditorUtility.SetDirty(controller);
        }

        private static void ValidateClip(AnimationClip clip)
        {
            if (!clip.isLooping || Mathf.Abs(clip.length - Duration) > 0.001f)
                throw new InvalidOperationException("Cerberus Idle must be a 1.8-second looping clip.");
            if (AnimationUtility.GetCurveBindings(clip).Length != 6)
                throw new InvalidOperationException("Cerberus Idle must contain six editable Transform curves.");
        }

        private static void ValidatePreviewSample(AnimationClip clip, GameObject previewInstance, Transform body, Transform leftHead, Transform rightHead, Transform tail)
        {
            float baseBodyY = body.localPosition.y;
            float baseLeftZ = SignedAngle(leftHead.localEulerAngles.z);
            float baseRightZ = SignedAngle(rightHead.localEulerAngles.z);
            float baseTailZ = SignedAngle(tail.localEulerAngles.z);
            Animator animator = previewInstance.GetComponent<Animator>();
            bool animatorWasEnabled = animator != null && animator.enabled;
            if (animator != null) animator.enabled = false;

            try
            {
                AnimationMode.StartAnimationMode();
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(previewInstance, clip, 0.45f);
                AnimationMode.EndSampling();

                float bodyDelta = Mathf.Abs(body.localPosition.y - baseBodyY);
                float leftDelta = Mathf.Abs(Mathf.DeltaAngle(baseLeftZ, SignedAngle(leftHead.localEulerAngles.z)));
                float rightDelta = Mathf.Abs(Mathf.DeltaAngle(baseRightZ, SignedAngle(rightHead.localEulerAngles.z)));

                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(previewInstance, clip, 0.225f);
                AnimationMode.EndSampling();
                float tailDelta = Mathf.Abs(Mathf.DeltaAngle(baseTailZ, SignedAngle(tail.localEulerAngles.z)));
                Debug.Log($"CERBERUS IDLE SAMPLE: body={bodyDelta:F4}, left={leftDelta:F4}, right={rightDelta:F4}, tail={tailDelta:F4}.");

                if (bodyDelta < 0.01f || leftDelta < 0.5f || rightDelta < 0.5f || tailDelta < 0.5f)
                {
                    throw new InvalidOperationException("Cerberus Idle preview sample did not drive all requested existing bones.");
                }
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                if (animator != null) animator.enabled = animatorWasEnabled;
            }
        }

        private static float SignedAngle(float angle) => Mathf.DeltaAngle(0f, angle);
    }
}
