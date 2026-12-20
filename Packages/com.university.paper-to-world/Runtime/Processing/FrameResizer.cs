using System;
using System.Threading;
using PaperToWorld.Core;

namespace PaperToWorld.Processing
{
    public static class FrameResizer
    {
        /// <summary>Area filtering preserves thin ink when reducing resolution. Input is immutable.</summary>
        public static ImageFrame Fit(ImageFrame source,int maximumEdge,CancellationToken token=default)
        {
            if(source==null)throw new ArgumentNullException(nameof(source));
            if(maximumEdge<1||maximumEdge>ImageFrame.MaximumDimension)throw new ArgumentOutOfRangeException(nameof(maximumEdge));
            token.ThrowIfCancellationRequested();
            if(Math.Max(source.Width,source.Height)<=maximumEdge)return source;
            double scale=(double)maximumEdge/Math.Max(source.Width,source.Height);
            int width=Math.Max(1,(int)Math.Round(source.Width*scale)),height=Math.Max(1,(int)Math.Round(source.Height*scale));
            var result=new RgbaPixel[width*height];
            if (NativePaperProcessor.TryResize(source, result, width, height, token)) return new ImageFrame(width,height,result);
            double sx=(double)source.Width/width,sy=(double)source.Height/height;
            for(int y=0;y<height;y++)
            {
                token.ThrowIfCancellationRequested();double top=y*sy,bottom=(y+1)*sy;
                for(int x=0;x<width;x++)
                {
                    double left=x*sx,right=(x+1)*sx,r=0,g=0,b=0,alpha=0;
                    for(int iy=(int)top;iy<Math.Min(source.Height,(int)Math.Ceiling(bottom));iy++)
                    for(int ix=(int)left;ix<Math.Min(source.Width,(int)Math.Ceiling(right));ix++)
                    {
                        var p=source[ix,iy];double weight=(Math.Min(right,ix+1)-Math.Max(left,ix))*(Math.Min(bottom,iy+1)-Math.Max(top,iy));
                        double aw=p.A*weight;alpha+=aw;r+=p.R*aw;g+=p.G*aw;b+=p.B*aw;
                    }
                    result[y*width+x]=alpha<0.5?new RgbaPixel(0,0,0,0):new RgbaPixel((byte)Math.Round(r/alpha),(byte)Math.Round(g/alpha),(byte)Math.Round(b/alpha),
                        (byte)Math.Max(0,Math.Min(255,Math.Round(alpha/(sx*sy)))));
                }
            }
            return new ImageFrame(width,height,result);
        }
    }
}
