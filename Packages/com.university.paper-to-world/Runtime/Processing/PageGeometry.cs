using System;
using System.Collections.Generic;
using System.Threading;
using PaperToWorld.Core;

namespace PaperToWorld.Processing
{
    public static class PageGeometry
    {
        private static long Cross(PixelPoint a, PixelPoint b, PixelPoint c) =>
            (long)(b.X-a.X)*(c.Y-a.Y)-(long)(b.Y-a.Y)*(c.X-a.X);

        public static ImageFrame Rectify(ImageFrame source, IReadOnlyList<PixelPoint> corners,
            int maximumEdge=ImageFrame.MaximumDimension, CancellationToken token=default)
        {
            if(source==null)throw new ArgumentNullException(nameof(source));
            if(corners==null||corners.Count!=4)throw new ArgumentException("Four counterclockwise corners are required.",nameof(corners));
            if(maximumEdge<2||maximumEdge>ImageFrame.MaximumDimension)throw new ArgumentOutOfRangeException(nameof(maximumEdge));
            for(int i=0;i<4;i++)
            {
                var p=corners[i];
                if(p.X<0||p.Y<0||p.X>=source.Width||p.Y>=source.Height||Cross(p,corners[(i+1)%4],corners[(i+2)%4])<=0)
                    throw new ArgumentException("Page corners must be distinct, convex, inside the image and counterclockwise.");
            }
            double Distance(PixelPoint a,PixelPoint b)=>Math.Sqrt((double)(a.X-b.X)*(a.X-b.X)+(double)(a.Y-b.Y)*(a.Y-b.Y));
            int w=(int)Math.Ceiling(Math.Max(Distance(corners[0],corners[1]),Distance(corners[3],corners[2])))+1;
            int h=(int)Math.Ceiling(Math.Max(Distance(corners[0],corners[3]),Distance(corners[1],corners[2])))+1;
            double scale=Math.Min(1,(double)maximumEdge/Math.Max(w,h));w=Math.Max(2,(int)Math.Round(w*scale));h=Math.Max(2,(int)Math.Round(h*scale));
            var p0=corners[0];var p1=corners[1];var p2=corners[2];var p3=corners[3];
            double dx1=p1.X-p2.X,dx2=p3.X-p2.X,dx3=p0.X-p1.X+p2.X-p3.X;
            double dy1=p1.Y-p2.Y,dy2=p3.Y-p2.Y,dy3=p0.Y-p1.Y+p2.Y-p3.Y;
            double denominator=dx1*dy2-dx2*dy1;
            if(Math.Abs(denominator)<1e-9)throw new ArgumentException("Degenerate page geometry.");
            double g=(dx3*dy2-dx2*dy3)/denominator,j=(dx1*dy3-dx3*dy1)/denominator;
            double a=p1.X-p0.X+g*p1.X,b=p3.X-p0.X+j*p3.X,d=p1.Y-p0.Y+g*p1.Y,e=p3.Y-p0.Y+j*p3.Y;
            var output=new RgbaPixel[w*h];
            if (NativePaperProcessor.TryWarp(source, new[] { a, b, (double)p0.X, d, e, (double)p0.Y, g, j }, output, w, h, token))
                return new ImageFrame(w,h,output);
            for(int y=0;y<h;y++)
            {
                token.ThrowIfCancellationRequested();double v=(double)y/(h-1);
                for(int x=0;x<w;x++)
                { double u=(double)x/(w-1),z=g*u+j*v+1;output[y*w+x]=Sample(source,(a*u+b*v+p0.X)/z,(d*u+e*v+p0.Y)/z); }
            }
            return new ImageFrame(w,h,output);
        }

        private static RgbaPixel Sample(ImageFrame source,double x,double y)
        {
            x=Math.Max(0,Math.Min(source.Width-1,x));y=Math.Max(0,Math.Min(source.Height-1,y));
            int x0=(int)x,y0=(int)y,x1=Math.Min(source.Width-1,x0+1),y1=Math.Min(source.Height-1,y0+1);
            double fx=x-x0,fy=y-y0,r=0,g=0,b=0,alpha=0;
            void Add(RgbaPixel p,double weight){double aw=p.A*weight;alpha+=aw;r+=p.R*aw;g+=p.G*aw;b+=p.B*aw;}
            Add(source[x0,y0],(1-fx)*(1-fy));Add(source[x1,y0],fx*(1-fy));Add(source[x0,y1],(1-fx)*fy);Add(source[x1,y1],fx*fy);
            return alpha<0.5?new RgbaPixel(0,0,0,0):new RgbaPixel((byte)Math.Round(r/alpha),(byte)Math.Round(g/alpha),(byte)Math.Round(b/alpha),(byte)Math.Round(alpha));
        }
    }
}
