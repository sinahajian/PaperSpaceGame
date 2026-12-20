using System;
using System.Threading;
using System.Threading.Tasks;
using PaperToWorld.Application;
using PaperToWorld.Core;
using PaperToWorld.Processing;
using UnityEngine;

namespace PaperToWorld.Unity
{
    /// <summary>
    /// Scans one photo at a time on a worker thread and owns the texture made from the result (the analyzed photo).
    /// Call <see cref="Stop"/> or destroy the component to release them.
    /// </summary>
    public sealed class PaperScanSession : MonoBehaviour
    {
        [Tooltip("Longest edge, in pixels, used to analyze a photo.")]
        [SerializeField, Range(320, 2048)] private int photoResolution = PhotoScanPipeline.DefaultResolution;
        [Tooltip("Return cutout colors with shadows and color casts removed.")]
        [SerializeField] private bool removeShadows = true;
        [Tooltip("Straighten a tilted page before looking for drawings.")]
        [SerializeField] private bool correctPerspective = true;

        private CancellationTokenSource lifetime;
        private int generation;

        public PaperScan Result { get; private set; }
        public Texture2D Snapshot { get; private set; }
        public bool IsScanning { get; private set; }
        private int PhotoResolution => Mathf.Clamp(photoResolution, 320, ImageFrame.MaximumDimension);

        /// <summary>Reads one photo from <paramref name="source"/> and scans it. A new call cancels the previous one.</summary>
        public async Task LoadAsync(IImageSource source, CancellationToken token)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            Begin(token);
            int current = generation;
            var cancellation = lifetime.Token;
            IsScanning = true;
            try
            {
                var photo = await source.ReadAsync(cancellation);
                cancellation.ThrowIfCancellationRequested();
                await AnalyzeAsync(photo, current, cancellation);
            }
            finally { if (current == generation) IsScanning = false; }
        }

        private async Task AnalyzeAsync(ImageFrame photo, int current, CancellationToken token)
        {
            var settings = new ScanSettings(new ExtractionSettings());
            int resolution = PhotoResolution;
            bool correct = correctPerspective, flatten = removeShadows;
#if UNITY_WEBGL && !UNITY_EDITOR
            await Task.Yield(); // single-threaded: let the status message render before the work
            var scan = PhotoScanPipeline.Run(photo, settings, resolution, correct, flatten, token);
#else
            var scan = await Task.Run(() => PhotoScanPipeline.Run(photo, settings, resolution, correct, flatten, token), token);
#endif
            token.ThrowIfCancellationRequested();
            if (current != generation) return;
            Publish(scan.Scan, scan.Frame);
        }

        private void Publish(PaperScan result, ImageFrame frame)
        {
            // Swap the result and its texture together, so the photo always matches the result.
            var snapshot = TextureFrameConverter.Write(frame);
            ReleaseTextures();
            Snapshot = snapshot;
            Result = result;
        }

        private void Begin(CancellationToken token)
        {
            Stop();
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, destroyCancellationToken);
        }

        /// <summary>Cancels a running scan and releases the result and its textures.</summary>
        public void Stop()
        {
            generation++;
            lifetime?.Cancel();
            lifetime?.Dispose();
            lifetime = null;
            IsScanning = false;
            Result = null;
            ReleaseTextures();
        }

        private void ReleaseTextures()
        {
            if (Snapshot != null) Destroy(Snapshot);
            Snapshot = null;
        }

        private void OnDisable() => Stop();
    }
}
