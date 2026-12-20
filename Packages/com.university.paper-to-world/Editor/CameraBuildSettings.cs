using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace PaperToWorld.Editor
{
    public sealed class CameraBuildSettings : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.iOS && string.IsNullOrWhiteSpace(PlayerSettings.iOS.cameraUsageDescription))
                throw new BuildFailedException("Paper to World: set Camera Usage Description in iOS Player Settings before building.");
        }
    }
}
