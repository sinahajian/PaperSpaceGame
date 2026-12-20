#ifdef NDEBUG
#undef NDEBUG
#endif
#include <cassert>
#include <cmath>
#include <algorithm>
#include <cstdint>
#include <iostream>
#include <vector>
struct Pixel {uint8_t r,g,b,a;};
extern "C" int ptw_version();
extern "C" int ptw_classify(const Pixel*,int,int,int,int,uint8_t*,int) noexcept;
extern "C" int ptw_flood(int,const uint8_t*,uint8_t*,int*,int,int,int,int) noexcept;
extern "C" int ptw_ink_mask(const Pixel*,int,int,int,uint8_t*,int) noexcept;
extern "C" int ptw_refine(Pixel*,uint8_t*,int,int,const double*,Pixel*,uint8_t*,int,int) noexcept;
extern "C" int ptw_groups(const uint8_t*,int,int,int,int*,int) noexcept;
extern "C" int ptw_page(const int*,int,int,int,int*) noexcept;
extern "C" int ptw_warp(const Pixel*,int,int,const double*,Pixel*,int,int,int,int) noexcept;
extern "C" int ptw_cutout(const Pixel*,const uint8_t*,uint8_t*,int,int,const int*,int,int,Pixel*,int,int*,int*,int) noexcept;
extern "C" int ptw_resize(const Pixel*,int,int,Pixel*,int,int,int,int) noexcept;
int main(){
 assert(ptw_version()==1);
 std::vector<Pixel> pixels(100,{255,255,255,255});std::vector<uint8_t> output(100,9);
 assert(ptw_classify(pixels.data(),10,10,220,30,output.data(),100)==0);
 for(auto value:output)assert(value==1);
 for(auto& pixel:pixels)pixel={0,0,0,255};
 assert(ptw_classify(pixels.data(),10,10,220,30,output.data(),100)==0);
 for(auto value:output)assert(value==0);
 for(auto& pixel:pixels)pixel={0,0,255,0};
 assert(ptw_classify(pixels.data(),10,10,220,30,output.data(),100)==0);
 for(auto value:output)assert(value==1);
 output.assign(100,17);
 assert(ptw_classify(pixels.data(),10,10,220,30,output.data(),99)==-1);
 for(auto value:output)assert(value==17);
 assert(ptw_classify(nullptr,10,10,220,30,output.data(),100)==-1);
 assert(ptw_classify(pixels.data(),2049,10,220,30,output.data(),100)==-1);
 std::vector<uint8_t> ink(100,0),seen(100,0);std::vector<int> queue(100,-1);
 ink[11]=ink[13]=ink[88]=1;
 assert(ptw_flood(11,ink.data(),seen.data(),queue.data(),10,10,2,100)==2);
 assert(seen[11]&&seen[13]&&!seen[88]);
 assert(ptw_flood(88,ink.data(),seen.data(),queue.data(),10,10,1,99)==-1);
 assert(!seen[88]);
 ink.assign(100,1);seen.assign(100,0);
 assert(ptw_flood(0,ink.data(),seen.data(),queue.data(),10,10,1,100)==100);
 // Faint circular ridge on uneven lighting must remain connected and complete.
 const int w=100,h=80;
 std::vector<Pixel> faint(w*h);std::vector<uint8_t> ridge(w*h),seenRidge(w*h);
 std::vector<int> ridgeQueue(w*h);
 int expected=0,seed=-1;
 for(int y=0;y<h;y++)for(int x=0;x<w;x++){
  double r=std::sqrt((x-50)*(x-50)+(y-40)*(y-40));
  bool stroke=std::abs(r-15)<0.8;int v=170+x/2-(stroke?14:0);
  faint[y*w+x]={(uint8_t)v,(uint8_t)v,(uint8_t)v,255};
  if(stroke){expected++;seed=y*w+x;}
 }
 assert(ptw_ink_mask(faint.data(),w,h,30,ridge.data(),w*h)==0);
 int detected=0;for(auto v:ridge)detected+=v;
 assert(detected==expected);
 assert(ptw_flood(seed,ridge.data(),seenRidge.data(),ridgeQueue.data(),w,h,2,w*h)==expected);
 // Hard shadow, smooth round shadow, and transparent color are not ink.
 for(int mode=0;mode<3;mode++){
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
   double r=std::sqrt((x-50)*(x-50)+(y-40)*(y-40));
   int v=mode==0?(x<50?110:240):120+int(120*std::min(1.0,std::max(0.0,(r-12)/8)));
   faint[y*w+x]={(uint8_t)v,(uint8_t)v,(uint8_t)v,(uint8_t)(mode==2?0:255)};
  }
  assert(ptw_ink_mask(faint.data(),w,h,30,ridge.data(),w*h)==0);
  for(auto v:ridge)assert(!v);
 }
 ridge.assign(w*h,17);
 assert(ptw_ink_mask(faint.data(),w,h,30,ridge.data(),w*h-1)==-1);
 for(auto v:ridge)assert(v==17);
 // Two partial views share the top edge. The second recovers the old left edge.
 std::vector<Pixel> saved(w*h),view(w*h,{240,240,240,255});
 std::vector<uint8_t> ages(w*h),evidence(w*h);
 double corners[]={0,0,99,0,99,79,0,79};
 auto prepare=[&](int mode){
  evidence.assign(w*h,0);view.assign(w*h,{240,240,240,255});
  for(int y=20;y<=50;y++)for(int x=25;x<=65;x++){
   bool stroke=y==20||(mode==0?x==25:(x==65||y==50));
   if(stroke){evidence[y*w+x]=1;view[y*w+x]={50,50,50,255};}
  }
 };
 // Use a square grid; y coordinates normalize to 0..99 as well.
 saved.resize(10000);ages.resize(10000);
 prepare(0);assert(ptw_refine(view.data(),evidence.data(),w,h,corners,saved.data(),ages.data(),100,w*h)==0);
 prepare(1);assert(ptw_refine(view.data(),evidence.data(),w,h,corners,saved.data(),ages.data(),100,w*h)==1);
 assert(evidence[35*w+25]&&evidence[35*w+65]);
 // Old-only evidence expires after two further scans; observations are never fed back as fresh ink.
 prepare(1);assert(ptw_refine(view.data(),evidence.data(),w,h,corners,saved.data(),ages.data(),100,w*h)==1);
 prepare(1);assert(ptw_refine(view.data(),evidence.data(),w,h,corners,saved.data(),ages.data(),100,w*h)==1);
 assert(!evidence[35*w+25]);
 evidence.assign(w*h,0);view.assign(w*h,{240,240,240,255});
 assert(ptw_refine(view.data(),evidence.data(),w,h,corners,saved.data(),ages.data(),100,w*h)==0);
 for(auto v:evidence)assert(!v);
 double invalid[]={0,0,99,0,0,0,0,79};
 ages.assign(10000,17);
 assert(ptw_refine(view.data(),evidence.data(),w,h,invalid,saved.data(),ages.data(),100,w*h)==-1);
 for(auto v:ages)assert(v==17);
 // Run grouping matches flood connectivity, including nearby disconnected parts.
 std::vector<int> labels(w*h);evidence.assign(w*h,0);
 for(int y=10;y<20;y++)evidence[y*w+20]=evidence[y*w+25]=evidence[y*w+60]=1;
 assert(ptw_groups(evidence.data(),w,h,6,labels.data(),w*h)>0);
 assert(labels[10*w+20]==labels[10*w+25]&&labels[10*w+20]!=labels[10*w+60]);
 seenRidge.assign(w*h,0);
 for(int i=0;i<w*h;i++)if(evidence[i]&&!seenRidge[i]){
  int count=ptw_flood(i,evidence.data(),seenRidge.data(),ridgeQueue.data(),w,h,6,w*h);
  for(int q=0;q<count;q++)assert(labels[ridgeQueue[q]]==labels[i]);
 }
 // Native page hull, projective sampler, alpha interpolation and transparent cutout.
 int page[]={11,18,81,88},quad[8]={};
 assert(ptw_page(page,4,10,10,quad)==4);
 assert(quad[0]==1&&quad[1]==1&&quad[4]==8&&quad[5]==8);
 Pixel source[]={ {255,0,0,0},{0,0,255,255},{0,0,255,255},{0,0,255,255} };
 Pixel warped[9];double identity[]={1,0,0,0,1,0,0,0};
 assert(ptw_warp(source,2,2,identity,warped,3,3,4,9)==0);
 assert(warped[0].a==0&&warped[1].b==255&&warped[1].r==0&&warped[1].a==128);
 double singular[]={1,0,0,0,1,0,-2,0};
 assert(ptw_warp(source,2,2,singular,warped,3,3,4,9)==-1);
 std::vector<Pixel> ringPixels(100,{240,240,240,255});
 std::vector<uint8_t> ringInk(100),claims(100);std::vector<int> ringIndices;
 for(int y=2;y<=7;y++)for(int x=2;x<=7;x++)if(x==2||x==7||y==2||y==7){
  int i=y*10+x;ringPixels[i]={20,20,20,255};ringInk[i]=1;ringIndices.push_back(i);
 }
 // An enclosed colored detail is claimed with the outer outline.
 ringInk[44]=1;ringPixels[44]={200,20,90,255};
 int bounds[6]={};
 int edgeCount=ptw_cutout(ringPixels.data(),ringInk.data(),claims.data(),10,10,ringIndices.data(),int(ringIndices.size()),1,nullptr,0,bounds,nullptr,0);
 assert(edgeCount==40&&bounds[4]==8&&bounds[5]==8);
 std::vector<Pixel> cutout(64);std::vector<int> edges(edgeCount*4);
 assert(ptw_cutout(ringPixels.data(),ringInk.data(),claims.data(),10,10,ringIndices.data(),int(ringIndices.size()),1,cutout.data(),64,bounds,edges.data(),int(edges.size()))==edgeCount);
 assert(!cutout[0].a&&claims[44]&&cutout[3*8+3].r==200&&cutout[3*8+3].a==255);
 claims.assign(100,0);
 assert(ptw_cutout(ringPixels.data(),ringInk.data(),claims.data(),10,10,ringIndices.data(),int(ringIndices.size()),1,cutout.data(),63,bounds,edges.data(),int(edges.size()))==-1);
 for(auto v:claims)assert(!v);
 // Randomized run labels must agree with reference flood partitions at every radius.
 uint32_t rng=1234;
 for(int reach:{2,6,16}){
  evidence.assign(w*h,0);seenRidge.assign(w*h,0);
  for(auto& value:evidence){rng=rng*1664525+1013904223;value=(rng>>24)<12;}
  assert(ptw_groups(evidence.data(),w,h,reach,labels.data(),w*h)>=0);
  std::vector<int> usedLabels;
  for(int i=0;i<w*h;i++)if(evidence[i]&&!seenRidge[i]){
   assert(std::find(usedLabels.begin(),usedLabels.end(),labels[i])==usedLabels.end());usedLabels.push_back(labels[i]);
   int count=ptw_flood(i,evidence.data(),seenRidge.data(),ridgeQueue.data(),w,h,reach,w*h);
   for(int q=0;q<count;q++)assert(labels[ridgeQueue[q]]==labels[i]);
  }
 }
 Pixel reduced[1];
 assert(ptw_resize(source,2,2,reduced,1,1,4,1)==0);
 assert(reduced[0].r==0&&reduced[0].b==255&&reduced[0].a==191);
 assert(ptw_resize(source,2,2,reduced,1,1,4,0)==-1);
 std::cout<<"Native ABI, masks, registration/fusion/expiry, grouping, page hull, warp and transparent cutout guards passed.\n";
}
