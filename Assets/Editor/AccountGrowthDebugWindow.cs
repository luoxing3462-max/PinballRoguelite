using UnityEditor;
using UnityEngine;

namespace PinballRoguelite
{
    internal sealed class AccountGrowthDebugWindow : EditorWindow
    {
        private int xp = 25;
        private string result;

        [MenuItem("Tools/Pinball/Account Growth Debug")]
        private static void ShowWindow() => GetWindow<AccountGrowthDebugWindow>("Growth Debug");

        private void OnGUI()
        {
            var root = Application.isPlaying ? Object.FindFirstObjectByType<GameRoot>() : null;
            var wallet = root?.CardCollection;
            if (wallet == null)
            {
                EditorGUILayout.HelpBox("Enter Play Mode to inspect the active account.", MessageType.Info);
                return;
            }
            EditorGUILayout.LabelField($"Lv.{wallet.AccountLevel} / {wallet.AccountTotalXP} XP / {wallet.AvailableSkillPoints} points");
            foreach (int requirement in AccountGrowth.Config.stageLevels)
                EditorGUILayout.LabelField($"Lv.{requirement}", wallet.AccountLevel >= requirement ? "Open" : "Locked");
            xp = EditorGUILayout.IntField("XP to add", xp);
            if (GUILayout.Button("Award XP") && xp > 0) result = wallet.DebugAwardGrowthXp(xp) ? "Saved" : "Save failed";
            if (GUILayout.Button("Refund skill points") &&
                EditorUtility.DisplayDialog("Refund all skills", "Reset skill allocations on the active account?", "Refund", "Cancel"))
                result = wallet.DebugRefundGrowthSkills() ? "Saved" : "Save failed";
            if (GUILayout.Button("Reset test progression") &&
                EditorUtility.DisplayDialog("Reset account growth", "Reset XP and all growth skills on the active account?", "Reset", "Cancel"))
                result = wallet.DebugResetGrowth() ? "Saved" : "Save failed";
            var config = AccountGrowth.Config;
            EditorGUILayout.LabelField($"Critical hits {config.criticalChance}% at {config.criticalMultiplier}% damage");
            EditorGUILayout.LabelField("Battle XP breakdown appears in the Console under [Growth XP].");
            if (!string.IsNullOrEmpty(result)) EditorGUILayout.LabelField(result);
        }
    }
}
