using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PaperToWorld.Application;
using PaperToWorld.Core;
using UnityEngine;

namespace PaperToWorld.Unity
{
    /// <summary>Loads a local PNG/JPEG. The caller chooses the file; no platform picker dependency.</summary>
    public sealed class FileImageSource : IImageSource
    {
        private const long MaximumFileBytes = 20 * 1024 * 1024;
        private readonly string path;
        public FileImageSource(string path) { this.path = path; }

        public async Task<ImageFrame> ReadAsync(CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new DrawingException(DrawingError.InvalidImage, "Choose an existing PNG or JPEG file.");
            if (new FileInfo(path).Length > MaximumFileBytes)
                throw new DrawingException(DrawingError.InvalidImage, "Choose an image smaller than 20 MB.");
#if UNITY_WEBGL && !UNITY_EDITOR
            await Task.Yield(); // single-threaded: no worker threads in the browser
            var bytes = File.ReadAllBytes(path);
#else
            var bytes = await Task.Run(() => { token.ThrowIfCancellationRequested(); return File.ReadAllBytes(path); }, token);
#endif
            token.ThrowIfCancellationRequested();
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, bytes, false))
                    throw new DrawingException(DrawingError.InvalidImage, "The selected file could not be decoded as an image.");
                return TextureFrameConverter.Read(texture);
            }
            finally { UnityEngine.Object.Destroy(texture); }
        }
    }
}
