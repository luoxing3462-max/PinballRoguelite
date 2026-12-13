using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.UIElements;

namespace PinballRoguelite
{
    internal static class GameText
    {
        [Serializable]
        private sealed class TableData
        {
            public Translation[] entries;
        }

        [Serializable]
        private sealed class Translation
        {
            public string key;
            public string english;
        }

        private static StringTable englishTable;
        internal static bool IsEnglish => GameSettings.Current?.IsEnglish == true;

        internal static string Tr(string source)
        {
            if (string.IsNullOrEmpty(source) || !IsEnglish) return source;
            if (englishTable == null)
            {
                englishTable = ScriptableObject.CreateInstance<StringTable>();
                englishTable.SharedData = ScriptableObject.CreateInstance<SharedTableData>();
                englishTable.LocaleIdentifier = new LocaleIdentifier("en");
                var asset = Resources.Load<TextAsset>("Settings/GameText");
                if (asset != null)
                    foreach (var row in JsonUtility.FromJson<TableData>(asset.text).entries)
                        englishTable.AddEntry(row.key, row.english);
            }
            return englishTable.GetEntry(source)?.Value ?? source;
        }

        internal static string Format(string source, params object[] args) => string.Format(Tr(source), args);

        internal static void LocalizeTree(VisualElement root)
        {
            root.Query<TextElement>().ForEach(element => element.text = Tr(element.text));
            root.Query<VisualElement>().ForEach(element =>
            {
                if (!string.IsNullOrEmpty(element.tooltip)) element.tooltip = Tr(element.tooltip);
            });
        }
    }
}
