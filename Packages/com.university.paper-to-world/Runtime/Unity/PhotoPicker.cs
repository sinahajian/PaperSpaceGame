using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using PaperToWorld.Core;
using UnityEngine;

namespace PaperToWorld.Unity
{
    /// <summary>Native mobile photo picker. Returned files are temporary copies in the app cache.</summary>
    public sealed class PhotoPicker : MonoBehaviour
    {
        private TaskCompletionSource<string> pending;
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void PTWPickPhoto(string receiver);
        [DllImport("__Internal")] private static extern void PTWTakePhoto(string receiver);
#endif
        public Task<string> PickAsync(CancellationToken token) => SelectAsync(false, token);
        public Task<string> CaptureAsync(CancellationToken token) => SelectAsync(true, token);

        private Task<string> SelectAsync(bool capture, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (pending != null) throw new InvalidOperationException("A photo picker is already open.");
            pending = new TaskCompletionSource<string>();
            var task = pending.Task;
            try
            {
#if UNITY_EDITOR
                string path = UnityEditor.EditorUtility.OpenFilePanel(capture ? "Camera unavailable in Editor — choose a test photo" : "Choose a paper drawing", "", "");
                Complete(string.IsNullOrEmpty(path) ? "cancel:" : "ok:" + path);
#elif UNITY_ANDROID
                using (var picker = new AndroidJavaClass("com.university.papertoworld.PhotoPicker"))
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    picker.CallStatic(capture ? "capture" : "pick", activity, gameObject.name);
#elif UNITY_IOS
                if (capture) PTWTakePhoto(gameObject.name);
                else PTWPickPhoto(gameObject.name);
#else
                throw new DrawingException(DrawingError.UnsupportedPlatform,
                    "Use the file path field on this platform. Native photo selection is available on Android, iOS and in the Editor.");
#endif
            }
            catch (Exception exception) { pending?.TrySetException(exception); pending = null; }
            return AwaitSelection(task, token);
        }

        private static async Task<string> AwaitSelection(Task<string> task, CancellationToken token)
        {
            // Keep the native operation pending until its callback, preventing stale callbacks from
            // completing a newer request. Cancellation stops the caller, not the operating-system UI.
            var cancelled = new TaskCompletionSource<bool>();
            using (token.Register(() => cancelled.TrySetResult(true)))
            {
                if (await Task.WhenAny(task, cancelled.Task) != task) throw new OperationCanceledException(token);
                token.ThrowIfCancellationRequested();
                return await task;
            }
        }

        // UnitySendMessage entry point; native bridges use ok:, cancel: or error: prefixes.
        public void OnPhotoPicked(string result) => Complete(result);
        private void Complete(string result)
        {
            var completion = pending;
            pending = null;
            if (completion == null) return;
            if (result.StartsWith("ok:", StringComparison.Ordinal)) completion.TrySetResult(result.Substring(3));
            else if (result.StartsWith("cancel:", StringComparison.Ordinal)) completion.TrySetResult(null);
            else completion.TrySetException(new DrawingException(DrawingError.InvalidImage,
                result.StartsWith("error:", StringComparison.Ordinal) ? result.Substring(6) : "Photo selection failed."));
        }
        private void OnDestroy() { pending?.TrySetCanceled(); pending = null; }
    }
}
