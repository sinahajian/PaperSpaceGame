using System.Threading;
using PaperToWorld.Core;

namespace PaperToWorld.Application
{
    /// <summary>Finds the page and the drawings on it in one frame. Runs on any thread.</summary>
    public interface IPaperDetector
    {
        PaperScan Detect(ImageFrame frame, ScanSettings settings, CancellationToken token);
    }
}
