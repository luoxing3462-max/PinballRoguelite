using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace PinballRoguelite
{
    /// <summary>
    /// Test-scene-only capture hook. It is inert unless the preview executable
    /// is started with -captureBattleUIV2 followed by an absolute output path.
    /// It never participates in the production battle flow.
    /// </summary>
    public sealed class BattleUIV2PreviewCapture : MonoBehaviour
    {
        private const string CaptureArgument = "-captureBattleUIV2";

        private void Start()
        {
            string outputPath = TryGetOutputPath();
            if (!string.IsNullOrWhiteSpace(outputPath)) StartCoroutine(Capture(outputPath));
        }

        private static string TryGetOutputPath()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int index = 0; index < arguments.Length - 1; index++)
            {
                if (string.Equals(arguments[index], CaptureArgument, StringComparison.OrdinalIgnoreCase))
                    return arguments[index + 1];
            }

            return null;
        }

        private static IEnumerator Capture(string outputPath)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? Application.persistentDataPath);
            // The runtime assembly intentionally does not reference the optional
            // ScreenCapture module. Resolve it only in this development preview.
            Type screenCaptureType = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule");
            MethodInfo captureMethod = screenCaptureType?.GetMethod("CaptureScreenshot", new[] { typeof(string), typeof(int) });
            if (captureMethod == null)
            {
                Debug.LogError("BattleUI V2 preview cannot find UnityEngine.ScreenCapture.");
                yield break;
            }

            captureMethod.Invoke(null, new object[] { outputPath, 1 });
            yield return new WaitForSeconds(0.75f);
            Application.Quit();
        }
    }
}
