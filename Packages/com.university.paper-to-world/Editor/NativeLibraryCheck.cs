using PaperToWorld.Processing;
using UnityEditor;

namespace PaperToWorld.Editor
{
    /// <summary>Tools > Paper Space Game > Check native library.</summary>
    public static class NativeLibraryCheck
    {
        [MenuItem("Tools/Paper Space Game/Check native library")]
        private static void Check()
        {
            bool native = NativePaperProcessor.IsAvailable;
            EditorUtility.DisplayDialog("Native library",
                native
                    ? "The C++ library is loaded. Photos are processed with native acceleration."
                    : "The C++ library is not available in this Editor, so the managed fallback is used. " +
                      "Results are the same, only slower.",
                "OK");
        }
    }
}
