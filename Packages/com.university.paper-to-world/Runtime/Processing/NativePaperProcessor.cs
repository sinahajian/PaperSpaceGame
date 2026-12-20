using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using PaperToWorld.Core;

namespace PaperToWorld.Processing
{
    /// <summary>
    /// Optional C++ acceleration for resizing, perspective sampling, grouping and cutting out drawings.
    /// Each <c>Try*</c> method returns false when the native library is missing, disabled or the wrong
    /// version; the caller then runs the matching managed code, which gives the same result.
    /// </summary>
    public static class NativePaperProcessor
    {
#if !UNITY_EDITOR && (UNITY_IOS || UNITY_WEBGL)
        private const string Library = "__Internal";
#else
        private const string Library = "PaperToWorldNative";
#endif
        private const int AbiVersion = 1;
        private static int availability; // 0 = not checked yet, 1 = usable, -1 = missing or incompatible

        /// <summary>Set to false to force the managed code paths (used by tests).</summary>
        public static bool Enabled { get; set; } = true;

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int ptw_version();

        /// <summary>True when the native library loads and reports the expected version. Checked once.</summary>
        public static bool IsAvailable
        {
            get
            {
                int state = Volatile.Read(ref availability);
                if (state == 0)
                {
                    try { state = ptw_version() == AbiVersion ? 1 : -1; }
                    catch (Exception error) when (IsLoadFailure(error)) { state = -1; }
                    Volatile.Write(ref availability, state);
                }
                return state > 0;
            }
        }

        private static bool Usable => Enabled && IsAvailable;

        private static bool IsLoadFailure(Exception error) =>
            error is DllNotFoundException || error is EntryPointNotFoundException || error is BadImageFormatException;

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ptw_resize([In] RgbaPixel[] pixels, int width, int height,
            [Out] RgbaPixel[] output, int outputWidth, int outputHeight, int inputCapacity, int outputCapacity);
        internal static bool TryResize(ImageFrame source, RgbaPixel[] output, int width, int height, CancellationToken token)
        {
            if (!Usable) return false;
            token.ThrowIfCancellationRequested();
            try
            {
                var pixels = source.CopyPixels();
                int status = ptw_resize(pixels, source.Width, source.Height, output, width, height, pixels.Length, output.Length);
                token.ThrowIfCancellationRequested();
                return status == 0;
            }
            catch (Exception error) when (IsLoadFailure(error)) { return false; }
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ptw_warp([In] RgbaPixel[] pixels, int width, int height, [In] double[] matrix,
            [Out] RgbaPixel[] output, int outputWidth, int outputHeight, int inputCapacity, int outputCapacity);
        internal static bool TryWarp(ImageFrame source, double[] matrix, RgbaPixel[] output,
            int width, int height, CancellationToken token)
        {
            if (!Usable) return false;
            token.ThrowIfCancellationRequested();
            try
            {
                var pixels = source.CopyPixels();
                int status = ptw_warp(pixels, source.Width, source.Height, matrix, output,
                    width, height, pixels.Length, output.Length);
                token.ThrowIfCancellationRequested();
                return status == 0;
            }
            catch (Exception error) when (IsLoadFailure(error)) { return false; }
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ptw_cutout([In] RgbaPixel[] pixels, IntPtr foreground, IntPtr claimed,
            int width, int height, [In] int[] component, int count, int padding,
            [Out] RgbaPixel[] output, int outputCapacity, [Out] int[] bounds, [Out] int[] edges, int edgeCapacity);
        internal static bool TryCreateDrawing(int[] component, RgbaPixel[] pixels, bool[] foreground,
            bool[] claimed, int width, int height, ExtractionSettings settings, CancellationToken token,
            out DetectedDrawing drawing)
        {
            drawing = null;
            if (!Usable) return false;
            token.ThrowIfCancellationRequested();
            var a = default(GCHandle); var b = default(GCHandle);
            try
            {
                var bounds = new int[6];
                a = GCHandle.Alloc(foreground, GCHandleType.Pinned); b = GCHandle.Alloc(claimed, GCHandleType.Pinned);
                int count = ptw_cutout(pixels, a.AddrOfPinnedObject(), b.AddrOfPinnedObject(), width, height,
                    component, component.Length, settings.Padding, null, 0, bounds, null, 0);
                if (count < 0) return false;
                var output = new RgbaPixel[bounds[4] * bounds[5]];
                var edges = new int[count * 4];
                count = ptw_cutout(pixels, a.AddrOfPinnedObject(), b.AddrOfPinnedObject(), width, height,
                    component, component.Length, settings.Padding, output, output.Length, bounds, edges, edges.Length);
                token.ThrowIfCancellationRequested();
                if (count < 0) return false;
                var outline = new List<OutlineSegment>(count);
                for (int i = 0; i < count; i++) outline.Add(new OutlineSegment(edges[i * 4], edges[i * 4 + 1], edges[i * 4 + 2], edges[i * 4 + 3]));
                drawing = new DetectedDrawing(new PixelBounds(bounds[0], bounds[1], bounds[2], bounds[3]),
                    new ImageFrame(bounds[4], bounds[5], output), outline);
                return true;
            }
            catch (Exception error) when (IsLoadFailure(error)) { return false; }
            finally { if (a.IsAllocated) a.Free(); if (b.IsAllocated) b.Free(); }
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ptw_groups([In] byte[] ink, int width, int height,
            int reach, [Out] int[] labels, int capacity);
        internal static bool TryGroups(bool[] ink, int width, int height, int reach,
            CancellationToken token, out int[] labels)
        {
            labels = null;
            if (!Usable) return false;
            token.ThrowIfCancellationRequested();
            try
            {
                var mask = new byte[ink.Length]; var result = new int[ink.Length];
                for (int i = 0; i < mask.Length; i++) mask[i] = (byte)(ink[i] ? 1 : 0);
                if (ptw_groups(mask, width, height, reach, result, mask.Length) < 0) return false;
                token.ThrowIfCancellationRequested();
                labels = result; return true;
            }
            catch (Exception error) when (IsLoadFailure(error)) { return false; }
        }
    }
}
