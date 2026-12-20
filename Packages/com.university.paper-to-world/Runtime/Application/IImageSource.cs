using System.Threading;
using System.Threading.Tasks;
using PaperToWorld.Core;

namespace PaperToWorld.Application
{
    /// <summary>Anything that can hand over one photo: a file, a texture, a native picker result.</summary>
    public interface IImageSource
    {
        Task<ImageFrame> ReadAsync(CancellationToken cancellationToken);
    }
}
