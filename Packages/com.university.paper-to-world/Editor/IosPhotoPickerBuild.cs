#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace PaperToWorld.Editor
{
    public static class IosPhotoPickerBuild
    {
        [PostProcessBuild(50)]
        public static void AddFrameworks(BuildTarget target, string buildPath)
        {
            if (target != BuildTarget.iOS) return;
            string path = PBXProject.GetPBXProjectPath(buildPath);
            var project = new PBXProject();
            project.ReadFromFile(path);
            string frameworkTarget = project.GetUnityFrameworkTargetGuid();
            project.AddFrameworkToProject(frameworkTarget, "PhotosUI.framework", false);
            project.AddFrameworkToProject(frameworkTarget, "ImageIO.framework", false);
            project.AddFrameworkToProject(frameworkTarget, "AVFoundation.framework", false);
            File.WriteAllText(path, project.WriteToString());
        }
    }
}
#endif
