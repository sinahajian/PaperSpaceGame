#include <algorithm>
#include <cmath>
#include <cstdint>
#include <vector>
#include <new>
#if defined(_WIN32)
#define PTW_API extern "C" __declspec(dllexport)
#else
#define PTW_API extern "C" __attribute__((visibility("default")))
#endif
struct Pixel { uint8_t r,g,b,a; };
static_assert(sizeof(Pixel)==4,"RGBA layout");
static int percentile(const int* h,int n,int fallback,int p) {
 if(!n)return fallback;int target=(n*p+99)/100,sum=0;
 for(int i=0;i<256;i++){sum+=h[i];if(sum>=target)return i;}return fallback;
}
PTW_API int ptw_version(){return 1;}
// No global buffers: independent frames can execute concurrently. Exceptions never cross the ABI.
PTW_API int ptw_classify(const Pixel* pixels,int w,int h,int threshold,int difference,uint8_t* mask,int pixel_count) noexcept {
 if(!pixels||!mask||w<1||h<1||w>2048||h>2048||pixel_count!=w*h||threshold<0||threshold>255||difference<0||difference>255)return -1;
 #if defined(__cpp_exceptions)
 try {
 #endif
 int histogram[256]={},samples=0;
 for(int i=0;i<w*h;i++){auto p=pixels[i];int lo=std::min({p.r,p.g,p.b}),hi=std::max({p.r,p.g,p.b});
 if(!p.a||lo<80||hi-lo>difference)continue;histogram[lo]++;samples++;}
 int ref=percentile(histogram,samples,255,85),floor=std::max(80,ref*2/5);
 int step=std::max(8,std::min(64,std::min(w,h)/6)),cols=(w-1)/step+1,rows=(h-1)/step+1;
 std::vector<int> light(cols*rows);
 for(int gy=0;gy<rows;gy++)for(int gx=0;gx<cols;gx++){
 std::fill(histogram,histogram+256,0);samples=0;
 for(int y=std::max(0,gy*step-step);y<=std::min(h-1,gy*step+step);y++)
 for(int x=std::max(0,gx*step-step);x<=std::min(w-1,gx*step+step);x++){
 auto p=pixels[y*w+x];int lo=std::min({p.r,p.g,p.b}),hi=std::max({p.r,p.g,p.b});
 if(!p.a||lo<floor||hi-lo>difference)continue;histogram[lo]++;samples++;}
 light[gy*cols+gx]=percentile(histogram,samples,ref,60);}
 for(int y=0;y<h;y++){
 int y0=y/step,y1=std::min(rows-1,y0+1);double fy=(y%step)/(double)step;
 for(int x=0;x<w;x++){
 int x0=x/step,x1=std::min(cols-1,x0+1);double fx=(x%step)/(double)step;
 double lower=light[y0*cols+x0]*(1-fx)+light[y0*cols+x1]*fx;
 double upper=light[y1*cols+x0]*(1-fx)+light[y1*cols+x1]*fx;
 double illumination=lower*(1-fy)+upper*fy;auto p=pixels[y*w+x];
 int lo=std::min({p.r,p.g,p.b}),hi=std::max({p.r,p.g,p.b});
 mask[y*w+x]=!p.a||(lo>=floor&&lo*255.0>=threshold*illumination&&hi-lo<=difference);
 }}return 0;
 #if defined(__cpp_exceptions)
 } catch(...) {return -2;}
 #endif
}

// Caller-owned masks and queue: no heap allocations or persistent native memory.
PTW_API int ptw_flood(int seed,const uint8_t* mask,uint8_t* visited,int* queue,
                     int w,int h,int reach,int capacity) noexcept {
 if(!mask||!visited||!queue||w<1||h<1||w>2048||h>2048||capacity!=w*h||
    seed<0||seed>=capacity||(reach<1||reach>16)||!mask[seed]||visited[seed])return -1;
 int head=0,tail=1;queue[0]=seed;visited[seed]=1;
 while(head<tail){int i=queue[head++],x=i%w,y=i/w;
  for(int dy=-reach;dy<=reach;dy++)for(int dx=-reach;dx<=reach;dx++){
   if((!dx&&!dy)||(reach==1&&dx&&dy))continue;
   int nx=x+dx,ny=y+dy;if(nx<0||ny<0||nx>=w||ny>=h)continue;
   int next=ny*w+nx;if(!mask[next]||visited[next])continue;
   visited[next]=1;queue[tail++]=next;
  }
 }return tail;
}

static int low(Pixel p) noexcept { return std::min({p.r,p.g,p.b}); }
static int high(Pixel p) noexcept { return std::max({p.r,p.g,p.b}); }
// Bilateral ridge evidence separates faint pen strokes from broad illumination edges.
// Match the managed fallback exactly. Output is caller-owned; no allocations.
PTW_API int ptw_ink_mask(const Pixel* pixels,int w,int h,int difference,
                         uint8_t* mask,int capacity) noexcept {
 if(!pixels||!mask||w<1||h<1||w>2048||h>2048||capacity!=w*h||difference<0||difference>255)return -1;
 for(int y=0;y<h;y++)for(int x=0;x<w;x++){
  int i=y*w+x;auto p=pixels[i];int lo=low(p),hi=high(p);
  bool ink=p.a&&(hi<=55||(hi-lo>difference&&(hi-lo)*5>hi));
  if(p.a&&!ink)for(int direction=0;direction<4&&!ink;direction++){
   int dx=direction==1?0:1,dy=direction==0?0:direction==3?-1:1;
   for(int d=1;d<=6&&!ink;d++){
    int ax=x-dx*d,ay=y-dy*d,bx=x+dx*d,by=y+dy*d;
    if(ax<0||ax>=w||ay<0||ay>=h||bx<0||bx>=w||by<0||by>=h)continue;
    auto a=pixels[ay*w+ax],b=pixels[by*w+bx];int contrast=std::max(6,hi/32);
    if(!a.a||!b.a||low(a)<hi+contrast||low(b)<hi+contrast)continue;
    int tx=-dy,ty=dx,cx=x-tx*d,cy=y-ty*d,ex=x+tx*d,ey=y+ty*d;
    if(cx<0||cx>=w||cy<0||cy>=h||ex<0||ex>=w||ey<0||ey>=h)continue;
    int cv=255,ev=255;
    for(int offset=-1;offset<=1;offset++){
     int ux=cx+dx*offset,uy=cy+dy*offset,vx=ex+dx*offset,vy=ey+dy*offset;
     if(ux>=0&&ux<w&&uy>=0&&uy<h&&pixels[uy*w+ux].a)cv=std::min(cv,high(pixels[uy*w+ux]));
     if(vx>=0&&vx<w&&vy>=0&&vy<h&&pixels[vy*w+vx].a)ev=std::min(ev,high(pixels[vy*w+vx]));
    }
    ink=cv<=hi+contrast/2&&ev<=hi+contrast/2;
   }
  }
  mask[i]=ink;
 }
 return 0;
}

// Persistent evidence belongs to the caller, one session per pair of buffers.
// Corners are counterclockwise: bottom-left, bottom-right, top-right, top-left.
// The homography registers camera perspective to a fixed paper-relative grid.
PTW_API int ptw_refine(Pixel* pixels,uint8_t* ink,int w,int h,const double* corners,
                      Pixel* saved,uint8_t* ages,int edge,int capacity) noexcept {
 if(!pixels||!ink||!corners||!saved||!ages||w<2||h<2||w>2048||h>2048||
    capacity!=w*h||edge<16||edge>1024)return -1;
 double x[4],y[4];
 for(int i=0;i<4;i++){
  x[i]=corners[2*i];y[i]=corners[2*i+1];
  if(!std::isfinite(x[i])||!std::isfinite(y[i])||x[i]<0||x[i]>=w||y[i]<0||y[i]>=h)return -1;
 }
 for(int i=0;i<4;i++){
  int j=(i+1)%4,k=(i+2)%4;
  if((x[j]-x[i])*(y[k]-y[j])-(y[j]-y[i])*(x[k]-x[j])<=0)return -1;
 }
 double dx1=x[1]-x[2],dx2=x[3]-x[2],dx3=x[0]-x[1]+x[2]-x[3];
 double dy1=y[1]-y[2],dy2=y[3]-y[2],dy3=y[0]-y[1]+y[2]-y[3];
 double den=dx1*dy2-dx2*dy1;if(std::abs(den)<1e-9)return -1;
 double g=(dx3*dy2-dx2*dy3)/den,j=(dx1*dy3-dx3*dy1)/den;
 double a=x[1]-x[0]+g*x[1],b=x[3]-x[0]+j*x[3],c=x[0];
 double d=y[1]-y[0]+g*y[1],e=y[3]-y[0]+j*y[3],f=y[0];
 // Inverse projective transform, with its common determinant cancelled.
 double inv[9]={e-f*j,c*j-b,b*f-c*e,f*g-d,a-c*g,c*d-a*f,d*j-e*g,b*g-a*j,a*e-b*d};
 auto locate=[&](int px,int py){
  double z=inv[6]*px+inv[7]*py+inv[8];if(std::abs(z)<1e-9)return -1;
  double u=(inv[0]*px+inv[1]*py+inv[2])/z,v=(inv[3]*px+inv[4]*py+inv[5])/z;
  if(u<0||u>1||v<0||v>1)return -1;
  return int(std::round(v*(edge-1)))*edge+int(std::round(u*(edge-1)));
 };
 #if defined(__cpp_exceptions)
 try {
 #endif
 std::vector<Pixel> current(edge*edge,Pixel{0,0,0,0});
 std::vector<int> points;
 // Gather rather than scatter: normalized grids must not acquire holes when
 // a thin stroke is observed at a different camera distance or angle.
 for(int cy=0;cy<edge;cy++)for(int cx=0;cx<edge;cx++){
  double u=double(cx)/(edge-1),v=double(cy)/(edge-1),z=g*u+j*v+1;
  if(std::abs(z)<1e-9)continue;
  int px=int(std::round((a*u+b*v+c)/z)),py=int(std::round((d*u+e*v+f)/z));
  if(px<0||px>=w||py<0||py>=h||!ink[py*w+px])continue;
  int k=cy*edge+cx;points.push_back(k);current[k]=pixels[py*w+px];
 }
 int oldCount=0;for(int k=0;k<edge*edge;k++)if(ages[k])oldCount++;
 // Residual translation registration after perspective normalization. Require
 // actual shared ink before combining frames; unrelated pages must not be ORed.
 int best=-1,sx=0,sy=0;
 for(int oy=-4;oy<=4;oy++)for(int ox=-4;ox<=4;ox++){
  int score=0;
  for(int k:points){int px=k%edge+ox,py=k/edge+oy;
   if(px>=0&&px<edge&&py>=0&&py<edge&&ages[py*edge+px])score++;
  }
  if(score>best||(score==best&&ox*ox+oy*oy<sx*sx+sy*sy)){best=score;sx=ox;sy=oy;}
 }
 bool compatible=oldCount>0&&!points.empty()&&best>=std::max(3,int(std::min(oldCount,int(points.size()))*0.15));
 std::vector<Pixel> next(edge*edge,Pixel{0,0,0,0});
 std::vector<uint8_t> nextAge(edge*edge,0);
 if(compatible)for(int py=0;py<edge;py++)for(int px=0;px<edge;px++){
  int ox=px+sx,oy=py+sy;if(ox<0||ox>=edge||oy<0||oy>=edge)continue;
  int src=oy*edge+ox,dst=py*edge+px;
  if(ages[src]>1){next[dst]=saved[src];nextAge[dst]=ages[src]-1;}
 }
 for(int k:points){next[k]=current[k];nextAge[k]=3;}
 for(int py=0;py<h;py++)for(int px=0;px<w;px++){
  int i=py*w+px;if(ink[i])continue;
  int k=locate(px,py);
  if(k>=0&&nextAge[k]&&!current[k].a){pixels[i]=next[k];ink[i]=1;}
 }
 std::copy(next.begin(),next.end(),saved);std::copy(nextAge.begin(),nextAge.end(),ages);
 return compatible?1:0;
 #if defined(__cpp_exceptions)
 }catch(...){return -2;}
 #endif
}

// Run-based grouping avoids scanning a (2*reach+1)^2 neighborhood for every
// pixel of a filled drawing. Labels join nearby parts without painting bridges.
PTW_API int ptw_groups(const uint8_t* ink,int w,int h,int reach,int* labels,int capacity) noexcept {
 if(!ink||!labels||w<1||h<1||w>2048||h>2048||capacity!=w*h||reach<2||reach>16)return -1;
 #if defined(__cpp_exceptions)
 try {
 #endif
 struct Run{int y,left,right,parent;};
 std::vector<Run> runs;std::vector<int> rows(h+1,0);
 auto root=[&](int k){while(runs[k].parent!=k){runs[k].parent=runs[runs[k].parent].parent;k=runs[k].parent;}return k;};
 for(int y=0;y<h;y++){
  rows[y]=int(runs.size());int left=-1,last=-1;
  for(int x=0;x<w;x++)if(ink[y*w+x]){
   if(left>=0&&x-last>reach){int k=int(runs.size());runs.push_back({y,left,last,k});left=-1;}
   if(left<0)left=x;last=x;
  }
  if(left>=0){int k=int(runs.size());runs.push_back({y,left,last,k});}
  rows[y+1]=int(runs.size());
  for(int py=std::max(0,y-reach);py<y;py++){
   int start=rows[py];
   for(int k=rows[y];k<rows[y+1];k++){
    while(start<rows[py+1]&&runs[start].right<runs[k].left-reach)start++;
    for(int q=start;q<rows[py+1]&&runs[q].left<=runs[k].right+reach;q++){
     int a=root(k),b=root(q);if(a!=b)runs[b].parent=a;
    }
   }
  }
 }
 std::fill(labels,labels+capacity,0);
 for(int k=0;k<int(runs.size());k++){
  const auto& r=runs[k];int label=root(k)+1;
  for(int x=r.left;x<=r.right;x++)if(ink[r.y*w+x])labels[r.y*w+x]=label;
 }
 return int(runs.size());
 #if defined(__cpp_exceptions)
 }catch(...){return -2;}
 #endif
}

// Apple precompiled headers define a legacy global Point with short h/v fields.
// Keep implementation types private and explicitly named to avoid that collision.
namespace {
struct PtwHullPoint { int x,y; };
static int64_t cross(PtwHullPoint a,PtwHullPoint b,PtwHullPoint c) noexcept {
 return int64_t(b.x-a.x)*(c.y-a.y)-int64_t(b.y-a.y)*(c.x-a.x);
}
} // namespace

PTW_API int ptw_page(const int* indices,int count,int w,int h,int* corners) noexcept {
 if(!indices||!corners||w<1||h<1||w>2048||h>2048||count<4||count>w*h)return -1;
 #if defined(__cpp_exceptions)
 try {
 #endif
 std::vector<int> minimum(h,w),maximum(h,-1);
 for(int k=0;k<count;k++){
  int i=indices[k];if(i<0||i>=w*h)return -1;int x=i%w,y=i/w;
  minimum[y]=std::min(minimum[y],x);maximum[y]=std::max(maximum[y],x);
 }
 std::vector<PtwHullPoint> points,hull;
 for(int y=0;y<h;y++)if(maximum[y]>=0){points.push_back({minimum[y],y});if(maximum[y]!=minimum[y])points.push_back({maximum[y],y});}
 std::sort(points.begin(),points.end(),[](PtwHullPoint a,PtwHullPoint b){return a.x==b.x?a.y<b.y:a.x<b.x;});
 for(auto p:points){while(hull.size()>=2&&cross(hull[hull.size()-2],hull.back(),p)<=0)hull.pop_back();hull.push_back(p);}
 auto lower=hull.size();
 for(int k=int(points.size())-2;k>=0;k--){auto p=points[k];while(hull.size()>lower&&cross(hull[hull.size()-2],hull.back(),p)<=0)hull.pop_back();hull.push_back(p);}
 if(!hull.empty())hull.pop_back();if(hull.size()<4)return 0;
 while(hull.size()>4){int remove=0;int64_t area=INT64_MAX;
  for(int k=0;k<int(hull.size());k++){auto value=std::abs(cross(hull[(k+hull.size()-1)%hull.size()],hull[k],hull[(k+1)%hull.size()]));if(value<area){area=value;remove=k;}}
  hull.erase(hull.begin()+remove);
 }
 int start=0;for(int k=1;k<4;k++)if(hull[k].x+hull[k].y<hull[start].x+hull[start].y)start=k;
 for(int k=0;k<4;k++){corners[2*k]=hull[(start+k)%4].x;corners[2*k+1]=hull[(start+k)%4].y;}
 return 4;
 #if defined(__cpp_exceptions)
 }catch(...){return -2;}
 #endif
}

PTW_API int ptw_warp(const Pixel* pixels,int w,int h,const double* matrix,
                    Pixel* output,int ow,int oh,int inputCapacity,int outputCapacity) noexcept {
 if(!pixels||!output||!matrix||w<1||h<1||w>2048||h>2048||ow<2||oh<2||ow>2048||oh>2048||
    inputCapacity!=w*h||outputCapacity!=ow*oh)return -1;
 for(int k=0;k<8;k++)if(!std::isfinite(matrix[k])||std::abs(matrix[k])>1e12)return -1;
 // A homography denominator is linear on the rectangle, so its corner extrema suffice.
 double zmin=std::min({1.0,1+matrix[6],1+matrix[7],1+matrix[6]+matrix[7]});
 double zmax=std::max({1.0,1+matrix[6],1+matrix[7],1+matrix[6]+matrix[7]});
 if(zmin<=1e-9&&zmax>=-1e-9)return -1;
 for(int y=0;y<oh;y++)for(int x=0;x<ow;x++){
  double u=double(x)/(ow-1),v=double(y)/(oh-1),z=matrix[6]*u+matrix[7]*v+1;
  double sx=std::clamp((matrix[0]*u+matrix[1]*v+matrix[2])/z,0.0,double(w-1));
  double sy=std::clamp((matrix[3]*u+matrix[4]*v+matrix[5])/z,0.0,double(h-1));
  int x0=int(sx),y0=int(sy),x1=std::min(w-1,x0+1),y1=std::min(h-1,y0+1);
  double fx=sx-x0,fy=sy-y0,r=0,g=0,b=0,alpha=0;
  auto add=[&](Pixel p,double weight){double aw=p.a*weight;alpha+=aw;r+=p.r*aw;g+=p.g*aw;b+=p.b*aw;};
  add(pixels[y0*w+x0],(1-fx)*(1-fy));add(pixels[y0*w+x1],fx*(1-fy));
  add(pixels[y1*w+x0],(1-fx)*fy);add(pixels[y1*w+x1],fx*fy);
  // nearbyint matches C# Math.Round (nearest, ties to even).
  output[y*ow+x]=alpha<0.5?Pixel{0,0,0,0}:Pixel{uint8_t(std::nearbyint(r/alpha)),uint8_t(std::nearbyint(g/alpha)),uint8_t(std::nearbyint(b/alpha)),uint8_t(std::nearbyint(alpha))};
 }
 return 0;
}

// Bounds, border contours, enclosed details, transparent cropping and claims.
// Caller supplies sufficient output/edge capacity; guards precede all output writes.
PTW_API int ptw_cutout(const Pixel* pixels,const uint8_t* foreground,uint8_t* claimed,
                      int w,int h,const int* component,int count,int padding,
                      Pixel* output,int outputCapacity,int* bounds,int* edges,int edgeCapacity) noexcept {
 if(!pixels||!foreground||!claimed||!component||!bounds||w<1||h<1||w>2048||h>2048||
    count<1||count>w*h||padding<0||padding>2048)return -1;
 bool query=!output&&!edges&&outputCapacity==0&&edgeCapacity==0;
 if(!query&&(!output||!edges))return -1;
 #if defined(__cpp_exceptions)
 try {
 #endif
 int minx=w,miny=h,maxx=0,maxy=0;
 for(int k=0;k<count;k++){
  int i=component[k];if(i<0||i>=w*h)return -1;
  minx=std::min(minx,i%w);maxx=std::max(maxx,i%w);miny=std::min(miny,i/w);maxy=std::max(maxy,i/w);
 }
 int left=std::max(0,minx-padding),bottom=std::max(0,miny-padding),right=std::min(w-1,maxx+padding),top=std::min(h-1,maxy+padding);
 int cw=right-left+1,ch=top-bottom+1,mw=cw+2,mh=ch+2;
 if(!query&&outputCapacity<int64_t(cw)*ch)return -1;
 std::vector<uint8_t> members(w*h,0);
 for(int k=0;k<count;k++)members[component[k]]=1;
 int required=0;
 for(int k=0;k<count;k++){
  int i=component[k],x=i%w,y=i/w;
  required+=(x==0||!members[i-1])+(x==w-1||!members[i+1])+(y==0||!members[i-w])+(y==h-1||!members[i+w]);
 }
 if(query){
  bounds[0]=minx;bounds[1]=miny;bounds[2]=maxx-minx+1;bounds[3]=maxy-miny+1;bounds[4]=cw;bounds[5]=ch;
  return required;
 }
 if(edgeCapacity<int64_t(required)*4)return -1;
 std::vector<uint8_t> outside(mw*mh,0);
 std::vector<int> queue;queue.reserve(mw*mh);queue.push_back(0);outside[0]=1;
 auto open=[&](int x,int y){return x==0||y==0||x==mw-1||y==mh-1||!members[(bottom+y-1)*w+left+x-1];};
 for(size_t head=0;head<queue.size();head++){
  int i=queue[head],x=i%mw,y=i/mw;
  const int dx[]={-1,1,0,0},dy[]={0,0,-1,1};
  for(int k=0;k<4;k++){int nx=x+dx[k],ny=y+dy[k];
   if(nx<0||nx>=mw||ny<0||ny>=mh)continue;int next=ny*mw+nx;
   if(!outside[next]&&open(nx,ny)){outside[next]=1;queue.push_back(next);}
  }
 }
 int n=0;
 auto edge=[&](int x1,int y1,int x2,int y2){edges[n++]=x1;edges[n++]=y1;edges[n++]=x2;edges[n++]=y2;};
 for(int k=0;k<count;k++){
  int i=component[k],x=i%w,y=i/w;
  if(x==0||!members[i-1])edge(x,y,x,y+1);
  if(x==w-1||!members[i+1])edge(x+1,y,x+1,y+1);
  if(y==0||!members[i-w])edge(x,y,x+1,y);
  if(y==h-1||!members[i+w])edge(x,y+1,x+1,y+1);
 }
 for(int y=0;y<ch;y++)for(int x=0;x<cw;x++){
  int i=(bottom+y)*w+left+x;bool keep=foreground[i]&&(members[i]||!outside[(y+1)*mw+x+1]);
  output[y*cw+x]=pixels[i];if(!keep)output[y*cw+x].a=0;else claimed[i]=1;
 }
 bounds[0]=minx;bounds[1]=miny;bounds[2]=maxx-minx+1;bounds[3]=maxy-miny+1;
 bounds[4]=cw;bounds[5]=ch;return n/4;
 #if defined(__cpp_exceptions)
 }catch(...){return -2;}
 #endif
}

PTW_API int ptw_resize(const Pixel* pixels,int w,int h,Pixel* output,int ow,int oh,
                      int inputCapacity,int outputCapacity) noexcept {
 if(!pixels||!output||w<1||h<1||w>2048||h>2048||ow<1||oh<1||ow>w||oh>h||
    inputCapacity!=w*h||outputCapacity!=ow*oh)return -1;
 double sx=double(w)/ow,sy=double(h)/oh;
 for(int y=0;y<oh;y++)for(int x=0;x<ow;x++){
  double top=y*sy,bottom=(y+1)*sy,left=x*sx,right=(x+1)*sx,r=0,g=0,b=0,alpha=0;
  for(int iy=int(top);iy<std::min(h,int(std::ceil(bottom)));iy++)
  for(int ix=int(left);ix<std::min(w,int(std::ceil(right)));ix++){
   auto p=pixels[iy*w+ix];
   double weight=(std::min(right,double(ix+1))-std::max(left,double(ix)))*(std::min(bottom,double(iy+1))-std::max(top,double(iy)));
   double aw=p.a*weight;alpha+=aw;r+=p.r*aw;g+=p.g*aw;b+=p.b*aw;
  }
  output[y*ow+x]=alpha<0.5?Pixel{0,0,0,0}:Pixel{uint8_t(std::nearbyint(r/alpha)),uint8_t(std::nearbyint(g/alpha)),uint8_t(std::nearbyint(b/alpha)),uint8_t(std::clamp(std::nearbyint(alpha/(sx*sy)),0.0,255.0))};
 }
 return 0;
}
