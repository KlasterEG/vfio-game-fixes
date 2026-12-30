// Low-overhead Direct3D 11 constant-buffer experiment, Windows x64, SCRAPSCRAP on W5700.
// No edits to game code, system libraries or existing COM objects. No remote process access.
// The immediate context and the device returned at creation are wrapped as two local COM objects.
// The context delegates D3D calls synchronously on the calling thread. Deferred contexts pass through.
using U32=unsigned int;
using U64=unsigned __int64;
using L32=long;
using L64=__int64;
using Proc=void(*)();
struct Guid{U32 a;unsigned short b,c;unsigned char d[8];};
struct Desc{U32 bytes,usage,bind,cpu,misc,stride;};
struct Mapped{void* data;U32 row,slice;};
struct MemoryInfo{void* base;void* allocation;U32 initial,partition;U64 bytes;U32 state,protection,type;};
static_assert(sizeof(MemoryInfo)==48 && sizeof(void*)==8 && sizeof(Guid)==16);
extern "C" {
#define WIN __declspec(dllimport)
    WIN L32 GetModuleHandleExW(U32,const wchar_t*,void**);
    WIN U32 GetModuleFileNameW(void*,wchar_t*,U32);
    WIN L32 lstrcmpiW(const wchar_t*,const wchar_t*);
    WIN void* LoadLibraryExW(const wchar_t*,void*,U32);
    WIN Proc GetProcAddress(void*,const char*);
    WIN L32 CompareStringOrdinal(const wchar_t*,int,const wchar_t*,int,L32);
    WIN void* OpenFileMappingW(U32,L32,const wchar_t*);
    WIN L32 UnmapViewOfFile(const void*);
    WIN U32 GetSystemDirectoryW(wchar_t*,U32);
    WIN U32 GetCurrentProcessId();
    WIN U32 GetCurrentThreadId();
    U32 DeltaWrite(void*,const void*,void*,U32);
    void StreamCopy(void* dst,const void* src,U32 n);
    WIN U32 GetLastError();
    WIN void* CreateFileMappingW(void*,void*,U32,U32,U32,const wchar_t*);
    WIN void* MapViewOfFile(void*,U32,U32,U32,U64);
    WIN L32 CloseHandle(void*);
    WIN void* GetProcessHeap();
    WIN void* HeapAlloc(void*,U32,U64);
    WIN int HeapFree(void*,U32,void*);
    WIN U64 VirtualQuery(const void*,MemoryInfo*,U64);
    WIN U64 GetTickCount64();
    WIN L32 QueryPerformanceCounter(L64*);
    void BulkCopy(void* target,const void* source,U32 length);
    void FastClear(void* target,U32 length);
    void WriteFence();
    int EqualBlocks(const void* a,const void* b,U32 length);
    WIN L32 IsProcessorFeaturePresent(U32);
    long _InterlockedCompareExchange(long volatile*,long,long);
    long _InterlockedExchange(long volatile*,long);
    long _InterlockedIncrement(long volatile*);
    long _InterlockedDecrement(long volatile*);
    L64 _InterlockedExchangeAdd64(L64 volatile*,L64);
    void VectorWrite(void* target,const void* source,U32 length);
    void ClearOrdinary(void* target,U32 length);
    int _fltused=0;
}
#pragma intrinsic(_InterlockedCompareExchange,_InterlockedExchange,_InterlockedIncrement,_InterlockedDecrement,_InterlockedExchangeAdd64)
extern "C" void __security_init_cookie();
extern "C" int __stdcall LayerEntry(void*,U32 reason,void*){
    if(reason==1)__security_init_cookie();
    return 1;
}
static void add(volatile L64& where,L64 value=1){_InterlockedExchangeAdd64(&where,value);}
static bool eq(const Guid& x,const Guid& y){
    if(x.a!=y.a||x.b!=y.b||x.c!=y.c)return false;
    for(int k=0;k!=8;k++)if(x.d[k]!=y.d[k])return false;
    return true;
}
template<int Slot,class R,class... T> static R call(void* obj,T... vals) {
    auto entry=(*static_cast<Proc**>(obj))[Slot];
    return reinterpret_cast<R(*)(void*,T...)>(entry)(obj,vals...);
}
static U32 qi(void* obj,const Guid& id,void** out){return call<0,U32>(obj,&id,out);}
static void release(void* p){if(p)call<2,U32>(p);}
struct Pair;
struct Endpoint{const Proc* table;void* real;Pair* pair;};
template<int Slot,class R,class... T> static R Pass(Endpoint* own,T... vals){
    return call<Slot,R,T...>(own->real,vals...);
}
static U32 QueryEndpoint(Endpoint*,void*,void*);
static U32 RetainEndpoint(Endpoint*);
static U32 ReleaseEndpoint(Endpoint*);
static void ParentDevice(Endpoint*,void*);
static void Immediate(Endpoint*,void*);
static U32 BeginMap(Endpoint*,void*,U32,U32,U32,void*);
static void EndMap(Endpoint*,void*,U32);
template<int Index,class... T> static void Dirty(Endpoint*,void*,T...);
static void Execute(Endpoint*,void*,U32);
template<int Index,int Stage,bool Ranged,class... T> static void bindBuffers(Endpoint*,U32,U32,void*,T...);
template<int Index,class R,class ... T> static R boundary(Endpoint*,T...);
template<int Index,class... T> static void beforeCopy(Endpoint*,void*,U32,U32,U32,U32,void*,T...);
static void copyResource(Endpoint*,void*,void*);
template<int Index,class... T> static void uploadProbe(Endpoint*,void*,U32,void*,void*,U32,U32,T...);



// A per-process readout only contains counts by buffer size. Only the minimum, expiry and optional per-map memory query are inputs.
// [0] minimum size in bytes (0 = observe, 1 = pure forwarding), [1] expires at GetTickCount64.
// [2..7] signature, PID, AVX, successful devices, current devices, device wrapping failures.
// [8..19] maps, buffer discards, bytes, WC, WC bytes, relay count/bytes, completed, busy,
//          unmaps, failed maps, regular constant-buffer maps other than discard.
// [20] observed feature level, [21] number of different device creations, [22] query page attributes when 1 (otherwise WC counters are not sampled).
// [23..28] setup tick, first relay tick, expired skips, first + last relayed 64 KiB tick, first threshold.
// [32..4128] exact counts by byteWidth/16. [4129..8225] relayed counts per byteWidth/16.
// [29] test policy, 0 ref, 1 bulk, 2 profile. Histograms at [8300..8683].
struct Trace{volatile L64 counter[47200];};
static Trace* trace;
// Diagnostic policy 6. Cycle readings stay inside this process. Publish only per-method sums.
// Time spent outside these calls includes application work, presentation, waits and VM scheduling.
extern "C" U64 __rdtsc();
#pragma intrinsic(__rdtsc)
static U64 tick(){return __rdtsc();}
static void cost(int which,U64 dt){
    auto a=trace->counter+9100+which*4;
    if(dt>5700000u){add(trace->counter[10240+which]);dt=0;}
    add(a[0]);add(a[1],dt);
    if(dt>=28500)add(a[2]);
    if(dt>=285000)add(a[3]);
}
struct Span {
    U64 start;int method;
    explicit Span(int id):start(tick()),method(id){}
    ~Span(){cost(method,tick()-start);}
};
static void dropViews(Endpoint*);
template<int Index> static void Views(Endpoint*,U32,U32,void*);
template<int Slot,class R,class ... T> static R Measured(Endpoint* own,T... vals){
    if constexpr(Slot==33 || Slot==34 || Slot==37 || Slot==68 || Slot==110 || Slot==131)dropViews(own);
    if(trace->counter[29]==6){
        Span span(Slot);
        return call<Slot,R,T...>(own->real,vals...);
    }
    return call<Slot,R,T...>(own->real,vals...);
}
static U32 ObservedMap(Endpoint*,void*,U32,U32,U32,void*);
static void ObservedUnmap(Endpoint*,void*,U32);

#include "ComLayout.inl"
static_assert(sizeof(ctxTable)/sizeof(Proc)==149 && sizeof(devTable)/sizeof(Proc)==69);
static void* mapping;
static bool avx;
static void* systemD3D;
static volatile L32 init;
static wchar_t processName[1024],moduleName[1024],sys[1024];
// Production is enabled only while the launcher owns a ticket for this exact
// image path. An orphaned file must never select the optimization by itself.
static bool allowed(U32 p,U32 m){
    const wchar_t exe[]=L"scrapscrap.exe",dll[]=L"d3d11.dll";
    constexpr U32 ex=sizeof(exe)/sizeof(wchar_t)-1,dx=sizeof(dll)/sizeof(wchar_t)-1;
    if(p<=ex||m<=dx||p-ex!=m-dx||processName[p-ex-1]!=L'\\'||moduleName[m-dx-1]!=L'\\')return false;
    if(lstrcmpiW(processName+p-ex,exe)||lstrcmpiW(moduleName+m-dx,dll))return false;
    if(CompareStringOrdinal(processName,p-ex,moduleName,m-dx,1)!=2)return false;
    void* gate=OpenFileMappingW(4,0,L"Local\\SCRAPSCRAP_W5700_27323992_ticket_v1");
    if(!gate)return false;
    auto path=static_cast<const wchar_t*>(MapViewOfFile(gate,4,0,0,2048));
    bool ok=path&&path[p]==0&&CompareStringOrdinal(path,p,processName,p,1)==2;
    if(path)UnmapViewOfFile(path);
    CloseHandle(gate);
    return ok;
}
static void setup(){
    U32 n=GetSystemDirectoryW(sys,1024);
    if(!n||n>990)return;
    const wchar_t* end=L"\\d3d11.dll";
    for(U32 i=0;;i++){sys[n+i]=end[i];if(!end[i])break;}
    systemD3D=LoadLibraryExW(sys,nullptr,0x800);
    if(!systemD3D)return;
    void* own=nullptr;
    if(!GetModuleHandleExW(6,reinterpret_cast<const wchar_t*>(&setup),&own)||own==systemD3D){systemD3D=nullptr;return;}
    U32 p=GetModuleFileNameW(nullptr,processName,1024),m=GetModuleFileNameW(own,moduleName,1024);
    if(!p||!m||p>=1024||m>=1024)return;
    if(!allowed(p,m))return;
    avx=IsProcessorFeaturePresent(39)!=0;
    mapping=CreateFileMappingW((void*)-1LL,nullptr,4,0,sizeof(Trace),
        L"Local\\SCRAPSCRAP_W5700_27323992_stats_v1");
    if(!mapping)return;
    if(GetLastError()==183){CloseHandle(mapping);mapping=nullptr;return;}
    trace=static_cast<Trace*>(MapViewOfFile(mapping,6,0,0,sizeof(Trace)));
    if(!trace){CloseHandle(mapping);mapping=nullptr;return;}
    trace->counter[3]=GetCurrentProcessId();
    trace->counter[4]=avx;
    // Use the tested 256-byte threshold at load. Only the launcher can renew the lease.
    const U64 start=GetTickCount64();
    trace->counter[23]=start;
    trace->counter[1]=start+180000;
    trace->counter[0]=256;
    trace->counter[2]=261232;
}
static Proc entry(const char* name){
    if(_InterlockedCompareExchange(&init,1,0)==0){setup();_InterlockedExchange(&init,2);}
    else if(init!=2){return nullptr;}
    return systemD3D?GetProcAddress(systemD3D,name):nullptr;
}
struct Record{
    volatile long used;
    void* resource;
    void* mapped;
    U32 bytes,policy;
    U64 entry,afterMap,sent,reserved;
    __declspec(align(16)) unsigned char scratch[65536];
};

// Per-device RAM only. No raw constant-buffer values or addresses are published.
// Diagnostics measure the cost and redundancy of a full write, without eliding bytes.
// The immediate context must be used by only one caller at a time as required by D3D.
struct History {
    void* previous;
    U32 used,bytes;
    __declspec(align(16)) unsigned char saved[65536];
};
static int family(U32 n) {
    switch(n){
        case 24576:return 0; case 24768:return 1; case 528:return 2;
        case 2368:return 3; case 3984:return 4; case 2272:return 5;
        case 2448:return 6; case 2192:return 7;
        default: return n<1024?8:n<=4096?9:n<=16384?10:11;
    }
}
static U64 stamp(){L64 now=0;QueryPerformanceCounter(&now);return (U64)now;}
static void profile(Record& r,History& prev,int k) {
    auto c=trace->counter+8300+32*k;
    const auto n=r.bytes;
    auto in=reinterpret_cast<const U64*>(r.scratch);
    auto old=reinterpret_cast<const U64*>(prev.saved);
    bool sameSize=prev.used&&prev.bytes==n;
    bool sameName=sameSize&&r.resource==prev.previous;
    U32 filled=0,last=0,changed=0,lo=n,hi=0,runs=0,blank=0,blocks=0;
    bool dirty=false;
    for(U32 pos=0;pos<n;pos+=16){
        U32 i=pos/8;
        U64 a=in[i],b=in[i+1];
        if(a|b){filled+=16;last=pos+16;}
        bool diff=!sameSize||((a^old[i])|(b^old[i+1]))!=0;
        if(diff){changed+=16;if(pos<lo)lo=pos;hi=pos+16;if(!dirty)runs++;}
        dirty=diff;
        if(!(pos&255))blank=1;
        if((a|b)&&blank){blocks++;blank=0;}
    }
    BulkCopy(prev.saved,r.scratch,n);
    prev.used=1;prev.bytes=n;prev.previous=r.resource;
    add(c[0]);add(c[1],n);add(c[2],filled);add(c[3],last);
    add(c[4],changed);add(c[5],hi?hi-lo:0);add(c[6],runs);add(c[7],blocks);
    add(c[8],sameName);add(c[9],!changed);add(c[10],sameName&&!changed);
    if(!filled)add(c[11]);
}

// A cache record holds a strong reference (prevents address reuse) and a private
// copy of the complete payload from the last successful upload. No GPU reads.
// The four sizes are observed highly repetitive dynamic CBs on this game build.
struct LastWrite{
    void* buffer;
    U32 length,row,slice,valid;
    U64 pad;
    __declspec(align(16)) unsigned char data[24768];
};
static int chosen(U32 bytes,U32 policy){
    if(policy<3||(policy>12&&(policy<19||policy>39)))return -1;
    if(bytes==24576)return 0;
    if(bytes==24768)return 1;
    if(policy>=4&&bytes==528)return 2;
    if(policy>=4&&bytes==2192)return 3;
    if(policy==36||policy==37||policy==39){
        switch(bytes){
          case 16:return 4;case 720:return 5;case 2560:return 6;case 2608:return 7;
          case 448:return 8;case 864:return 9;case 816:return 10;case 2048:return 11;
          case 464:return 12;case 752:return 13;case 2160:return 14;case 1936:return 15;
        }
    }
    return -1;
}

struct OpenMap {void* ptr;U32 bin,bytes;U64 tick;};
struct Sample {U64 sig;U32 stamp,bytes;};
struct Recorder {
    OpenMap active[16];
    Sample set[8192];
    U32 ordinal[16];
};

struct ViewState {
    struct Memo {void* ptr;U32 epoch,confirmed;};
    Memo state[2][128];
    U32 epoch,oldPolicy,allowRemaining,pad32;
    U64 pad;
};

// Private constant buffers are grouped into pages of 147, the natural batch in the menu.
// At most 4704 buffers. The same GPU resource is never changed until an event after its
// last use has completed. Pages still in use fall back to the original discard path.
static constexpr U32 BATCH=147, STAGES=6, LIMIT=14;
struct Leaf {
    void* buffer;
    U32 first,count; // optional shader-visible range, in float4s
    unsigned char* last;     // CPU mirror; never read back the WC mapping
};
struct Page {
    void* event;
    U32 pending;
    Leaf slots[BATCH];
};
struct Family {
    void* original;
    Leaf* active;
    Page* tail;
    U32 bytes,row,slice,blocked;
    U32 bindings[STAGES];
    U32 index,turn,pages,stride;
    U32 wholeDefault;
    Page pool[16];
};
struct DynamicPool {
    U32 supported,blocked;
    Family family[6];  // four dynamic families + two whole DEFAULT candidates
};
static bool usePool(U32 p){return p>=19&&p<=39;}
static int poolIndex(U32 n) {
    switch(n){case 2368:return 0;case 3984:return 1;case 2272:return 2;case 2448:return 3;default:return -1;}
}
static void freePool(DynamicPool& p){
    for(auto& f:p.family){
        for(U32 i=0;i<f.pages;++i){
            auto& page=f.pool[i];
            release(page.event);
            for(auto& item:page.slots){
                release(item.buffer);
                if(item.last)HeapFree(GetProcessHeap(),0,item.last);
            }
        }
        release(f.original);
    }
}

struct Pair{
    Endpoint ctx,dev;
    volatile long refs;
    U32 noDelay,pad[2];
    Record records[4];
    History histories[12];
    LastWrite last[16];
    void* cachedCB[16];
    Recorder* rec;
    U64 pad2;
    ViewState views;
    volatile L64* privateCounts;
    U32 quiet,padCounts;
    DynamicPool pool;
    void* uploaders[2];
};
// Policy 11+ keeps counters on disjoint banks assigned once to each device.
// The D3D11 immediate context has a single caller. Each aligned value can be
// polled live, but only a quiescent snapshot is transactional across fields.
static void recordCount(volatile L64* bank,U32 index,L64 amount=1){
    if(bank)bank[index]=bank[index]+amount;
    else add(trace->counter[index],amount);
}
static volatile L64* bankOf(Endpoint* ctx,U32 policy){
    return policy>=11&&policy!=20?ctx->pair->privateCounts:nullptr;
}
static void dropViews(Endpoint* ctx){
    ++ctx->pair->views.epoch;
    // A wrapping generation cannot accidentally validate any older record.
    if(!ctx->pair->views.epoch){
        for(auto& stage:ctx->pair->views.state)for(auto& it:stage)it.epoch=0;
        ctx->pair->views.epoch=1;
    }
}
// Only the immediate context is memoized. Non-null requests are checked through
// their matching GetShaderResources call before allowing repeated binds to elide.
// Changes of output state invalidate even confirmed entries, since a write hazard
// can cause D3D to clear an existing shader-resource binding.
template<int Index> static void Views(Endpoint* ctx,U32 slot,U32 n,void* raw) {
    auto c=trace->counter;auto& m=ctx->pair->views;
    U32 policy=(U32)c[29];
    // A compact hot path: only SRV rechecks may keep a validated lease for
    // up to 63 more setter calls. Mode and explicit stop are checked every call.
    bool enabled=(policy>=8&&policy!=11&&(policy<=12||usePool(policy))&&c[0]==256);
    if(enabled&&(policy==38||policy==39)&&m.oldPolicy==policy&&m.allowRemaining){
        --m.allowRemaining;
    }else if(enabled){
        enabled=GetTickCount64()<(U64)c[1];
        m.allowRemaining=enabled?63u:0u;
    }
    if(!enabled){
        if(m.oldPolicy){dropViews(ctx);m.oldPolicy=0;}
        Measured<Index,void>(ctx,slot,n,raw);return;
    }
    if(policy!=m.oldPolicy){dropViews(ctx);m.oldPolicy=policy;}
    if(!raw||!n||n>128||slot>128-n){dropViews(ctx);call<Index,void>(ctx->real,slot,n,raw);return;}
    constexpr int stage=Index==8?0:1;
    auto stats=c+10400+stage*16;
    auto list=static_cast<void**>(raw);
    auto memo=m.state[stage]+slot;
    if(policy==10||policy==12||usePool(policy)){
        if(n==1){
            auto& prev=memo[0];
            if(prev.epoch==m.epoch&&prev.ptr==list[0]){
                if(prev.confirmed)return;
                void* actual=nullptr;
                call<Index==8?73:84,void>(ctx->real,slot,1u,&actual);
                bool present=actual==list[0];release(actual);
                if(present){prev.confirmed=1;return;}
            }
            call<Index,void>(ctx->real,slot,n,raw);
            prev={list[0],m.epoch,list[0]?0u:1u};return;
        }
        // Lists are rare in the redundant bindings. They always go to D3D.
        call<Index,void>(ctx->real,slot,n,raw);
        for(U32 i=0;i<n;++i)if(memo[i].epoch!=m.epoch||memo[i].ptr!=list[i])
            memo[i]={list[i],m.epoch,list[i]?0u:1u};
        return;
    }
    add(stats[0]);add(stats[1],n);
    bool same=true,blank=true,verified=true;
    for(U32 i=0;i<n;++i){
        auto& it=memo[i];
        if(list[i])blank=false;
        if(it.epoch!=m.epoch||it.ptr!=list[i])same=false;
        if(!it.confirmed)verified=false;
    }
    if(blank)add(stats[2]);
    if(same){
        add(stats[3]);
        if(blank){add(stats[4]);return;}
        if(policy>=9){
            if(verified){add(stats[5]);return;}
            if(n==1){
                void* actual=nullptr;
                call<Index==8?73:84,void>(ctx->real,slot,1u,&actual);
                bool present=actual==list[0];release(actual);
                add(stats[6]);
                if(present){memo[0].confirmed=1;add(stats[5]);return;}
                add(stats[7]);
            }
        }
    }
    call<Index,void>(ctx->real,slot,n,raw);
    for(U32 i=0;i<n;++i){
        if(memo[i].epoch!=m.epoch||memo[i].ptr!=list[i])
            memo[i]={list[i],m.epoch,list[i]?0u:1u};
    }
}

static void countRelay(volatile L64*,U32,U64,L64,volatile L64*);
// Pool bookkeeping belongs to one immediate context. No global mutable resource names.
extern "C" unsigned char _BitScanForward(unsigned long*,unsigned long);
#pragma intrinsic(_BitScanForward)
static void hit(Pair* p,U32 k,L64 increment=1){recordCount(p->privateCounts,8716+k,increment);}
static Family* matchPool(Pair* p,void* src){
    if(src&&p->pool.supported==1){
        for(auto& f:p->pool.family)if(f.original==src&&!f.blocked)return &f;
    }
    return nullptr;
}
static constexpr int setCB[6]={7,16,22,62,66,71};
static constexpr int setCB1[6]={119,123,122,120,121,124};
using SetRange=void(*)(void*,U32,U32,void**,U32*,U32*);
static constexpr int getCB1[6]={125,129,128,126,127,130};
static void rebind(Endpoint* ctx,Family& f,Leaf* next){
    void* buffer=next?next->buffer:f.original;
    auto vt=*static_cast<Proc**>(ctx->real);
    using Set=void(*)(void*,U32,U32,void**);
    for(U32 i=0;i<STAGES;++i){
        U32 mask=f.bindings[i];
        while(mask){
            unsigned long pos;_BitScanForward(&pos,mask);
            if(next&&next->count)
                reinterpret_cast<SetRange>(vt[setCB1[i]])(ctx->real,pos,1,&buffer,&next->first,&next->count);
            else reinterpret_cast<Set>(vt[setCB[i]])(ctx->real,pos,1,&buffer);
            mask&=mask-1;
            if(!ctx->pair->quiet)hit(ctx->pair,3);
        }
    }
    f.active=next;
    // The last element in the previous page has been replaced on every
    // relevant stage. Only now is the event ordered after all its draws.
    if(f.tail){
        call<28,void>(ctx->real,f.tail->event);
        f.tail->pending=1;
        f.tail=nullptr;
    }
}
static void failUpload(Endpoint* ctx,U32 hr){
    auto c=trace->counter;ctx->pair->noDelay=1;
    add(c[8705]);add(c[18]);c[8710]=hr;
}
static bool storeOriginal(Endpoint* ctx,Family& f,const void* current){
    Mapped m={};
    U32 hr=call<14,U32>(ctx->real,f.original,0u,4u,0u,&m);
    if((L32)hr<0||!m.data){
        if((L32)hr>=0)call<15,void>(ctx->real,f.original,0u);
        failUpload(ctx,hr);return false;
    }
    BulkCopy(m.data,current,f.bytes);WriteFence();
    call<15,void>(ctx->real,f.original,0u);
    if(f.active)rebind(ctx,f,nullptr);
    return true;
}
static void materialize(Endpoint* ctx,Family& f){
    if(f.active){
        hit(ctx->pair,12);hit(ctx->pair,15,f.bytes);
        if(f.wholeDefault){
            call<47,void>(ctx->real,f.original,f.active->buffer);
            rebind(ctx,f,nullptr);
            recordCount(ctx->pair->privateCounts,8741);
        }else storeOriginal(ctx,f,f.active->last);
    }
}
static void synchronize(Endpoint* ctx,bool reset,bool stop){
    auto& pool=ctx->pair->pool;
    if(pool.supported==1){
        for(auto& f:pool.family){
            materialize(ctx,f);
            if(reset)for(auto& mask:f.bindings)mask=0;
        }
    }
    if(stop)pool.blocked=1;
}
static void external(Endpoint* ctx,void* resource){
    Family* f=matchPool(ctx->pair,resource);
    if(f)materialize(ctx,*f);
}
static bool eligible(U32 policy,L64 mode){
    if(!usePool(policy)||mode!=256||trace->counter[22])return false;
    U64 now=GetTickCount64(),expiry=(U64)trace->counter[1];
    return expiry>now&&expiry-now<=240000;
}
static void learnBindings(Endpoint* ctx,Family& f){
    if(!f.original||f.blocked||f.active)return;
    for(auto& mask:f.bindings)mask=0;
    // Inspect existing bindings after a state swap and on first use. An application subrange always stays native.
    auto vt=*static_cast<Proc**>(ctx->real);
    using Get1=void(*)(void*,U32,U32,void**,U32*,U32*);
    for(int stage=0;stage<6;++stage){
        void* buffers[LIMIT]={};U32 first[LIMIT]={},length[LIMIT]={};
        reinterpret_cast<Get1>(vt[getCB1[stage]])(ctx->real,0,LIMIT,buffers,first,length);
        for(U32 i=0;i<LIMIT;++i){
            if(buffers[i]==f.original){
                if(first[i]||length[i]<f.bytes/16){f.blocked=1;hit(ctx->pair,14);}
                f.bindings[stage]|=1u<<i;
            }
            release(buffers[i]);
        }
    }
}
static void refreshBindings(Endpoint* ctx){
    auto& p=ctx->pair->pool;
    if(p.supported==1&&!p.blocked){
        for(auto& f:p.family)learnBindings(ctx,f);
        recordCount(ctx->pair->privateCounts,8708);
    }
}
static void registerPool(Endpoint* ctx,Record& s){
    int ix=poolIndex(s.bytes);
    if(ix<0||!usePool(s.policy))return;
    auto& p=ctx->pair->pool;
    if(p.blocked||p.supported==2||ctx->pair->noDelay){
        if(!trace->counter[10507])trace->counter[10507]=p.blocked?1:p.supported==2?2:3;
        return;
    }
    auto& f=p.family[ix];
    if(f.original){
        if(f.original!=s.resource)hit(ctx->pair,13);
        else if(!trace->counter[10508+ix])trace->counter[10508+ix]=1+f.blocked;
        return;
    }
    if(!p.supported){
        add(trace->counter[10512]);
        U32 opt[14]={};
        p.supported=call<33,U32>(ctx->pair->dev.real,5u,opt,56u)==0&&opt[8]&&opt[7]?1:2;
        if(p.supported!=1){recordCount(ctx->pair->privateCounts,8711);return;}
    }
    f.original=s.resource;call<1,U32>(s.resource);
    f.pages=ix==0?16:ix==1?8:4;
    if(s.policy>=22)f.pages/=2; // smaller RAM and graphics working set, still event-guarded
    // Each event guards a whole allocation. Distinct slots start on 256-byte
    // boundaries and cannot overlap a previous draw. Keep this layout immutable.
    if((s.policy>=26&&s.policy<=28)||s.policy==31||s.policy>=36)f.stride=(s.bytes+255u)&~255u;
    f.bytes=s.bytes;f.row=(U32)s.reserved;f.slice=(U32)(s.reserved>>32);
    recordCount(ctx->pair->privateCounts,8709);
    learnBindings(ctx,f);
}

static bool pushPrivate(Endpoint* ctx,Family& f,Record& s){
    auto owner=ctx->pair;
    auto& page=f.pool[f.turn];
    if(page.pending){
        U32 ready=0;
        U32 result=call<29,U32>(ctx->real,page.event,&ready,4u,1u); // DONOTFLUSH
        if(result||!ready){
            if((L32)result<0){hit(owner,10);f.blocked=1;}
            else hit(owner,8);
            return false;
        }
        page.pending=0;hit(owner,7);
    }
    if(!page.event){
        U32 desc[2]={0,0};
        if(call<24,U32>(owner->dev.real,desc,&page.event)!=0||!page.event){
            hit(owner,10);f.blocked=1;return false;
        }
        hit(owner,11);
    }
    auto& leaf=page.slots[f.index];
    bool fresh=!leaf.buffer;
    if(fresh){
        Desc d{f.stride?f.stride*BATCH:f.bytes,2u,4u,0x10000u,0,0};
        leaf.last=static_cast<unsigned char*>(HeapAlloc(GetProcessHeap(),0,f.bytes));
        if(f.stride&&f.index){
            leaf.buffer=page.slots[0].buffer;
            if(leaf.buffer)call<1,U32>(leaf.buffer);
        }else if(leaf.last){
            if(call<3,U32>(owner->dev.real,&d,(void*)nullptr,&leaf.buffer)!=0){
                hit(owner,10);f.blocked=1;return false;
            }
            if(f.stride)recordCount(owner->privateCounts,8732);
        }
        leaf.first=(f.stride/16)*f.index;
        leaf.count=f.stride/16;
        if(!leaf.last||!leaf.buffer){
            hit(owner,10);f.blocked=1;return false;
        }
    }
    Mapped m={};U32 sent=0;
    bool full=fresh||s.policy==21;
    if(full||(s.policy>=23&&(s.policy<=32||s.policy>=36)&&s.policy!=26&&s.policy!=29&&s.policy!=31&&s.bytes!=2272)||!EqualBlocks(s.scratch,leaf.last,f.bytes)){
        U32 hr=call<14,U32>(ctx->real,leaf.buffer,0u,(full&&(!f.stride||(!f.index&&fresh)))?4u:5u,0u,&m);
        if((L32)hr<0||!m.data){
            if((L32)hr>=0)call<15,void>(ctx->real,leaf.buffer,0u);
            hit(owner,10);f.blocked=1;return false;
        }
        // A wide buffer uses DISCARD only for offset 0 at creation. All other
        // writes either target unused slots or follow a signalled end-of-page event.
        auto target=static_cast<unsigned char*>(m.data)+f.stride*f.index;
        if(full){
            BulkCopy(target,s.scratch,f.bytes);
            if(f.stride>f.bytes)FastClear(target+f.bytes,f.stride-f.bytes);
            BulkCopy(leaf.last,s.scratch,f.bytes);
            sent=f.bytes;hit(owner,4);
        }else{
            sent=DeltaWrite(target,s.scratch,leaf.last,f.bytes);
            hit(owner,5);
        }
        if(sent)WriteFence();
        call<15,void>(ctx->real,leaf.buffer,0u);
    }else hit(owner,6);
    rebind(ctx,f,&leaf);
    if(++f.index==BATCH){
        f.tail=&page;f.index=0;if(++f.turn==f.pages)f.turn=0;
    }
    hit(owner,0);hit(owner,1,f.bytes);hit(owner,2,sent);
    return true;
}
static bool beginPrivate(Endpoint* ctx,Family& f,Mapped* out,U32 policy){
    auto c=trace->counter;
    for(auto& slot:ctx->pair->records){
        if(_InterlockedCompareExchange(&slot.used,1,0)!=0)continue;
        slot.resource=f.original;slot.mapped=nullptr;slot.bytes=f.bytes;slot.policy=policy;
        slot.reserved=f.row|((U64)f.slice<<32);
        FastClear(slot.scratch,f.bytes);
        out->row=f.row;out->slice=f.slice;out->data=slot.scratch;
        if(policy==24||policy==28||policy==30||policy>=36)slot.used=2;else _InterlockedExchange(&slot.used,2);
        auto bank=bankOf(ctx,policy);
        recordCount(bank,8);recordCount(bank,9);recordCount(bank,10,f.bytes);
        if(!ctx->pair->quiet)recordCount(bank,32+f.bytes/16);
        countRelay(c,f.bytes,GetTickCount64(),256,bank);
        return true;
    }
    return false;
}
static void endPrivate(Endpoint* ctx,Record& s,int familyId){
    auto& f=ctx->pair->pool.family[familyId];
    if(!f.blocked&&!ctx->pair->pool.blocked&&!ctx->pair->noDelay&&pushPrivate(ctx,f,s))return;
    hit(ctx->pair,9);storeOriginal(ctx,f,s.scratch);
}
// Track all six stages. A non-default range on a candidate falls back permanently.
// Subranges on unrelated buffers are forwarded without changing first/count.
template<int Index,int Stage,bool Ranged,class... T>
static void bindBuffers(Endpoint* ctx,U32 slot,U32 n,void* raw,T... extra){
    auto owner=ctx->pair;
    auto& p=owner->pool;
    if(p.blocked||p.supported!=1){
        Measured<Index,void>(ctx,slot,n,raw,extra...);return;
    }
    if(!n||n>LIMIT||slot>LIMIT-n||!raw){
        if(n){synchronize(ctx,false,false);add(trace->counter[10500+Stage]);}
        call<Index,void>(ctx->real,slot,n,raw,extra...);
        if(n)refreshBindings(ctx);
        return;
    }
    void* temp[LIMIT];bool changed=false;
    Leaf* ranges[LIMIT];U32 windowed=0;
    auto values=static_cast<void**>(raw);
    U32 span=((1u<<n)-1)<<slot;
    for(auto& f:p.family)if(f.original&&!f.blocked){
        if constexpr(Ranged){
            for(U32 i=0;i<n;++i)if(values[i]==f.original){
                materialize(ctx,f);f.blocked=1;hit(owner,14);break;
            }
            if(f.blocked)continue;
        }
        f.bindings[Stage]&=~span;
        if constexpr(!Ranged)for(U32 i=0;i<n;++i)if(values[i]==f.original){
            f.bindings[Stage]|=1u<<(i+slot);
            if(f.active){
                if(!changed){
                    for(U32 j=0;j<n;++j)temp[j]=values[j];
                    changed=true;
                }
                temp[i]=f.active->buffer;
                if(f.active->count){ranges[i]=f.active;windowed|=1u<<i;}
            }
        }
    }
    if constexpr(!Ranged)if(windowed){
        // Keep ordinary (possibly null) bindings unchanged, including mixed
        // lists. Offset the internal private entries only.
        auto vt=*static_cast<Proc**>(ctx->real);
        U32 firstOrdinary=0;
        while(windowed){
            unsigned long i;_BitScanForward(&i,windowed);
            if(i>firstOrdinary)call<Index,void>(ctx->real,slot+firstOrdinary,i-firstOrdinary,temp+firstOrdinary);
            Leaf* leaf=ranges[i];
            reinterpret_cast<SetRange>(vt[setCB1[Stage]])(ctx->real,slot+i,1,temp+i,&leaf->first,&leaf->count);
            firstOrdinary=i+1;windowed&=windowed-1;
        }
        if(firstOrdinary<n)call<Index,void>(ctx->real,slot+firstOrdinary,n-firstOrdinary,temp+firstOrdinary);
        return;
    }
    call<Index,void>(ctx->real,slot,n,changed?temp:values,extra...);
}
template<int Index,class R,class ... T> static R boundary(Endpoint* ctx,T... vals){
    synchronize(ctx,Index==110,false);
    if constexpr(Index==131){
        add(trace->counter[10506]);
        Measured<Index,R,T...>(ctx,vals...);
        refreshBindings(ctx);
    }else return Measured<Index,R,T...>(ctx,vals...);
}
template<int Index,class... T> static void beforeCopy(Endpoint* ctx,void* dst,U32 a,U32 b,U32 c,U32 d,void* src,T... other){
    external(ctx,src);
    Dirty<Index>(ctx,dst,a,b,c,d,src,other...);
}
static void copyResource(Endpoint* ctx,void* dst,void* src){
    external(ctx,src);
    Dirty<47>(ctx,dst,src);
}

static LastWrite* lookup(Pair* pair,void* resource){
    if(resource)for(int i=0;i<16;++i)if(pair->cachedCB[i]==resource)return &pair->last[i];
    return nullptr;
}
static void forget(Pair* p,void* resource){
    auto it=lookup(p,resource);
    if(it&&it->valid){it->valid=0;add(trace->counter[8706]);}
}
template<int Index,class... T> static void Dirty(Endpoint* ctx,void* target,T... args){
    external(ctx,target);
    forget(ctx->pair,target);
    call<Index,void>(ctx->real,target,args...);
}
// On this path the logical resource is never exposed as a DYNAMIC allocation.
// The last values are materialized before reads, external writes and context
// state transactions. A replacement of the WHOLE discard allocation implicitly
// invalidates every prior CPU write but preserves all already scheduled draws.
static bool shadowUpdate(Endpoint* ctx,int lane,void* dest,const void* source,U32 bytes){
    auto owner=ctx->pair;
    auto& p=owner->pool;
    if(p.blocked||p.supported==2||owner->noDelay)return false;
    if(!p.supported){
        U32 cap[14]={};
        p.supported=call<33,U32>(owner->dev.real,5u,cap,56u)==0&&cap[8]&&cap[7]?1:2;
        if(p.supported!=1)return false;
    }
    auto& f=p.family[4+lane];
    if(f.blocked)return false;
    if(f.original&&f.original!=dest){
        materialize(ctx,f);release(f.original);f.original=nullptr;
        recordCount(owner->privateCounts,8743);
    }
    if(!f.original){
        f.original=dest;call<1,U32>(dest);
        f.bytes=bytes;f.wholeDefault=1;f.pages=1;
        learnBindings(ctx,f);
        if(f.blocked){recordCount(owner->privateCounts,8742);return false;}
    }
    if(f.original!=dest)return false;
    auto& leaf=f.pool[0].slots[0];
    if(!leaf.buffer){
        Desc temp{bytes,2u,4u,0x10000u,0,0};
        if(call<3,U32>(owner->dev.real,&temp,(void*)nullptr,&leaf.buffer)!=0||!leaf.buffer){
            f.blocked=1;recordCount(owner->privateCounts,8737);return false;
        }
    }
    Mapped cpu={};
    U32 hr=call<14,U32>(ctx->real,leaf.buffer,0u,4u,0u,&cpu);
    if((L32)hr<0||!cpu.data){
        if((L32)hr>=0)call<15,void>(ctx->real,leaf.buffer,0u);
        // The native path overwrites this whole logical resource below.
        if(f.active)rebind(ctx,f,nullptr);
        f.blocked=1;recordCount(owner->privateCounts,8737);return false;
    }
    BulkCopy(cpu.data,source,bytes);WriteFence();
    call<15,void>(ctx->real,leaf.buffer,0u);
    if(!f.active)rebind(ctx,f,&leaf);
    recordCount(owner->privateCounts,8740);
    return true;
}
// UpdateSubresource on whole DEFAULT constant buffers can synchronously perform
// a slow CPU-to-driver copy. Keep the original application object and enqueue an
// ordered GPU copy from a private WRITE_DISCARD resource. No data are elided.
// A failure before CopyResource leaves the original request safe to forward.
static bool uploadWhole(Endpoint* ctx,void* dest,const void* source,U32 policy){
    U32 kind=0;
    call<7,void>(dest,&kind);
    if(kind!=1u)return false;
    Desc d;call<10,void>(dest,&d);
    if(d.bind!=4u||d.usage!=0||d.cpu||d.misc||d.stride)return false;
    int lane=d.bytes==65536u?1:d.bytes==16384u?0:-1;
    auto owner=ctx->pair;
    if(lane<0){recordCount(owner->privateCounts,8738);return false;}
    if(policy==32&&!lane)return false;
    auto start=tick();
    if(policy==33||policy==34||policy==37||policy==39){
        if(policy==33||policy==37||policy==39){
            if(!shadowUpdate(ctx,lane,dest,source,d.bytes))return false;
        }else{
            // D3D11.1 COPY_DISCARD is applicable only to complete replacement.
            {
                U32 caps[14]={};
                if(call<33,U32>(owner->dev.real,5u,caps,56u)!=0||!caps[6])return false;
            }
            Dirty<116>(ctx,dest,0u,(void*)nullptr,source,0u,0u,2u);
        }
        auto elapsed=tick()-start;
        recordCount(owner->privateCounts,8733+lane);
        if(elapsed<5700000u)recordCount(owner->privateCounts,8735+lane,elapsed);
        else recordCount(owner->privateCounts,8739);
        return true;
    }
    auto& uploader=owner->uploaders[lane];
    if(!uploader){
        Desc temp{d.bytes,2u,4u,0x10000u,0,0};
        if(call<3,U32>(owner->dev.real,&temp,(void*)nullptr,&uploader)!=0||!uploader){
            recordCount(owner->privateCounts,8737);return false;
        }
    }
    Mapped cpu={};
    U32 hr=call<14,U32>(ctx->real,uploader,0u,4u,0u,&cpu);
    if((L32)hr<0||!cpu.data){
        if((L32)hr>=0)call<15,void>(ctx->real,uploader,0u);
        recordCount(owner->privateCounts,8737);return false;
    }
    BulkCopy(cpu.data,source,d.bytes);WriteFence();
    call<15,void>(ctx->real,uploader,0u);
    if(policy==35)Dirty<115>(ctx,dest,0u,0u,0u,0u,uploader,0u,(void*)nullptr,2u);
    else Dirty<47>(ctx,dest,uploader);
    auto elapsed=tick()-start;
    recordCount(owner->privateCounts,8733+lane);
    if(elapsed<5700000u)recordCount(owner->privateCounts,8735+lane,elapsed);
    else recordCount(owner->privateCounts,8739);
    return true;
}
// Policy 25 records aggregate sizes, frequency and estimated cycles only.
template<int Index,class... T> static void uploadProbe(Endpoint* ctx,void* dst,U32 sub,void* box,void* src,U32 pitch,U32 depth,T... flags){
    U32 policy=(U32)trace->counter[29];
    if constexpr(Index==48){
        if(((policy>=29&&policy<=35)||policy==37||policy==39)&&dst&&src&&!sub&&!box&&avx&&eligible(policy,trace->counter[0])
            &&uploadWhole(ctx,dst,src,policy))return;
    }
    if(policy!=25||!dst||!src||!eligible(25,trace->counter[0])){
        Dirty<Index>(ctx,dst,sub,box,src,pitch,depth,flags...);return;
    }
    U32 kind=0,bin=0,width=0;
    call<7,void>(dst,&kind);
    if(kind==1){
        Desc d;call<10,void>(dst,&d);
        bin=(d.bind&128)?1:(d.bind&8)?2:(d.bind&4)?3:(d.bind&1)?4:(d.bind&2)?5:6;
        width=d.bytes;
        if(box){
            const auto v=static_cast<const U32*>(box);
            if(v[0]<=v[3]&&v[3]<=width)width=v[3]-v[0];
        }
    }
    auto before=tick();
    Dirty<Index>(ctx,dst,sub,box,src,pitch,depth,flags...);
    auto cycles=tick()-before;
    auto c=trace->counter+10600+bin*8;
    add(c[0]);add(c[1],width);if(box)add(c[2]);
    if(cycles<=5700000u)add(c[3],cycles);else add(c[4]);
    if(width>=(1u<<16))add(c[5]);if(width>c[6])c[6]=width;
    if(Index==116)add(c[7]);
}
static void Execute(Endpoint* ctx,void* list,U32 restore){
    synchronize(ctx,!restore,false);
    dropViews(ctx);
    for(auto& it:ctx->pair->last)it.valid=0;
    add(trace->counter[8707]);call<58,void>(ctx->real,list,restore);
}
static void savePayload(Pair* pair,int ix,Record& slot){
    auto& it=pair->last[ix];
    if(it.buffer!=slot.resource){
        call<1,U32>(slot.resource);
        release(it.buffer);
        it.buffer=slot.resource;pair->cachedCB[ix]=slot.resource;
        add(trace->counter[8700]);
    }
    it.length=slot.bytes;
    it.row=(U32)slot.reserved;
    it.slice=(U32)(slot.reserved>>32);
    BulkCopy(it.data,slot.scratch,slot.bytes);
    it.valid=1;
}
static void countRelay(volatile L64* c,U32 bytes,U64 now,L64 mode,volatile L64* bank){
    if(!c[24]){c[24]=now;c[28]=mode;}
    if(bytes==65536){if(!c[26])c[26]=now;c[27]=now;}
    recordCount(bank,13);recordCount(bank,14,bytes);
    if(c[29]!=24&&c[29]!=28&&c[29]!=30&&c[29]<36)recordCount(bank,4129+bytes/16);
}
static bool useExisting(Endpoint* e,void* resource,Mapped* out,LastWrite& it,U32 policy,L64 mode){
    if(!it.valid||chosen(it.length,policy)<0||(it.length<(U64)mode&&!(it.length==16&&mode==256&&policy>=36)))return false;
    auto c=trace->counter;
    const auto now=GetTickCount64(),expiry=(U64)c[1];
    if(expiry<=now||expiry-now>240000)return false;
    for(auto& slot:e->pair->records){
        if(_InterlockedCompareExchange(&slot.used,1,0)!=0)continue;
        slot.resource=resource; slot.mapped=nullptr; slot.bytes=it.length; slot.policy=policy;
        slot.reserved=it.row|((U64)it.slice<<32);
        FastClear(slot.scratch,it.length);
        out->row=it.row;out->slice=it.slice;out->data=slot.scratch;
        if(policy==24||policy==28||policy==30||policy>=36)slot.used=2;else _InterlockedExchange(&slot.used,2);
        auto bank=bankOf(e,policy);
        recordCount(bank,8);recordCount(bank,9);recordCount(bank,10,it.length);if(!e->pair->quiet)recordCount(bank,32+it.length/16);
        recordCount(bank,8701);countRelay(c,it.length,now,mode,bank);
        return true;
    }
    return false;
}
// Only when we have a successfully mapped reference with known pitches.
// EndMap completes synchronously before another command can consume new bytes.
// A delayed Map can report failure only here; record it, stop reuse and flag
// the run as invalid. Never pretend that Unmap has an HRESULT return value.
static void finishExisting(Endpoint* e,Record& slot,int index){
    auto c=trace->counter;
    auto bank=bankOf(e,slot.policy);
    auto& it=e->pair->last[index];
    if(it.valid&&it.buffer==slot.resource&&it.length==slot.bytes&&EqualBlocks(slot.scratch,it.data,slot.bytes)){
        recordCount(bank,8702);recordCount(bank,8703,slot.bytes);if(index>=4){recordCount(bank,8744);recordCount(bank,8745,slot.bytes);}else if(!e->pair->quiet)recordCount(bank,8712+index);return;
    }
    Mapped real={};
    const U32 hr=call<14,U32>(e->real,slot.resource,0u,4u,0u,&real);
    if((L32)hr<0||!real.data){
        it.valid=0;e->pair->noDelay=1;add(c[8705]);add(c[18]);c[8710]=hr;
        if((L32)hr>=0)call<15,void>(e->real,slot.resource,0u);
        return;
    }
    BulkCopy(real.data,slot.scratch,slot.bytes);
    WriteFence();
    call<15,void>(e->real,slot.resource,0u);
    slot.reserved=real.row|((U64)real.slice<<32);
    savePayload(e->pair,index,slot);
    recordCount(bank,8704);
}

static U32 RetainEndpoint(Endpoint* e){return (U32)_InterlockedIncrement(&e->pair->refs);}
static U32 ReleaseEndpoint(Endpoint* e){
    auto owner=e->pair;
    long remaining=_InterlockedDecrement(&owner->refs);
    if(!remaining){
        freePool(owner->pool);
        for(auto up:owner->uploaders)release(up);
        for(auto& it:owner->last)release(it.buffer);
        if(owner->rec)HeapFree(GetProcessHeap(),0,owner->rec);
        release(owner->ctx.real);
        release(owner->dev.real);
        add(trace->counter[6],-1);
        HeapFree(GetProcessHeap(),0,owner);
    }
    return (U32)remaining;
}
static U32 QueryEndpoint(Endpoint* e,void* id,void* out){
    if(!id||!out)return 0x80004003u;
    auto& iid=*static_cast<Guid*>(id);
    bool device=e==&e->pair->dev,match=false;
    if(device){for(auto x:devIds)if(eq(iid,*x))match=true;}
    else{for(auto x:ctxIds)if(eq(iid,*x))match=true;}
    if(match){RetainEndpoint(e);*static_cast<void**>(out)=e;return 0;}
    return qi(e->real,iid,static_cast<void**>(out));
}
static void ParentDevice(Endpoint* e,void* out){
    if(out){auto d=&e->pair->dev;RetainEndpoint(d);*static_cast<void**>(out)=d;}
}
static void Immediate(Endpoint* e,void* out){
    if(out){auto c=&e->pair->ctx;RetainEndpoint(c);*static_cast<void**>(out)=c;}
}
static U32 BeginMap(Endpoint* e,void* resource,U32 sub,U32 op,U32 flags,void* out){
    auto c=trace->counter;
    U32 policy=(U32)c[29];
    L64 mode=c[0];
    auto owner=e->pair;
    // The light path keeps total byte/error counters but omits per-size histograms.
    owner->quiet=policy==24||policy==28||policy==30||policy>=36;
    if(owner->pool.supported==1&&!owner->pool.blocked){
        if(!eligible(policy,mode))synchronize(e,false,false);
        else if(auto f=matchPool(owner,resource)){
            if(!f->wholeDefault&&!sub&&op==4&&!flags&&out&&!owner->noDelay&&beginPrivate(e,*f,static_cast<Mapped*>(out),policy))return 0;
            materialize(e,*f);
        }
    }
    auto existing=lookup(e->pair,resource);
    if(existing&&!sub&&op==4&&!flags&&out&&!e->pair->noDelay&&!c[22]&&(mode==256||mode==1024||mode==16384)
        &&useExisting(e,resource,static_cast<Mapped*>(out),*existing,policy,mode))return 0;
    U64 before=policy==2?stamp():0;
    U32 hr=call<14,U32>(e->real,resource,sub,op,flags,out);
    U64 after=policy==2?stamp():0;
    if(existing&&(L32)hr>=0)existing->valid=0;
    if(mode==1 && GetTickCount64()<static_cast<U64>(c[1]))return hr;
    auto bank=bankOf(e,policy);
    recordCount(bank,8);
    if((L32)hr<0){add(c[18]);return hr;}
    if(!resource||!out||sub||flags)return hr;
    auto mapped=static_cast<Mapped*>(out);
    if(!mapped->data)return hr;
    U32 dim=0;
    call<7,void>(resource,&dim);
    if(dim!=1)return hr;
    Desc d;
    call<10,void>(resource,&d);
    if(d.bind!=4||d.usage!=2||d.cpu!=0x10000u||d.misc||!d.bytes||
       d.bytes>65536||(d.bytes&15))return hr;
    if(op!=4){add(c[19]);return hr;}
    U32 bucket=d.bytes/16;
    recordCount(bank,9);recordCount(bank,10,d.bytes);if(!owner->quiet)recordCount(bank,32+bucket);
    // For WRITE_DISCARD the mapped pointer is valid for writes regardless of its CPU cache mode.
    // Probe mode exists only to reproduce the first measurement in the same process.
    if(c[22]==1){
        MemoryInfo mem;
        if(VirtualQuery(mapped->data,&mem,sizeof(mem))!=sizeof(mem)||
           mem.protection!=0x404||mem.state!=0x1000)return hr;
        add(c[11]);add(c[12],d.bytes);
    }
    if(!avx||(mode!=256&&mode!=1024&&mode!=16384)||(d.bytes<(U64)mode&&!(policy>=5&&mode==256)))return hr;
    auto now=GetTickCount64(),expiry=(U64)c[1];
    if(expiry<=now||expiry-now>240000){add(c[25]);return hr;}
    // Only WRITE_DISCARD: prior data are explicitly undefined, so the complete replacement
    // starts zero-filled in RAM. Never read a write-combined D3D pointer.
    for(auto& slot:e->pair->records){
        if(_InterlockedCompareExchange(&slot.used,1,0)!=0)continue;
        slot.resource=resource; slot.mapped=mapped->data; slot.bytes=d.bytes;
        slot.policy=policy;slot.reserved=mapped->row|((U64)mapped->slice<<32);
        if(!policy)ClearOrdinary(slot.scratch,d.bytes);else FastClear(slot.scratch,d.bytes);
        if(policy==2){slot.entry=before;slot.afterMap=after;}
        mapped->data=slot.scratch;
        if(policy==24||policy==28||policy==30||policy>=36)slot.used=2;else _InterlockedExchange(&slot.used,2);
        countRelay(c,d.bytes,now,mode,bank);
        if(policy==2)slot.sent=stamp();
        return hr;
    }
    add(c[16]);
    return hr;
}
static void EndMap(Endpoint* e,void* resource,U32 sub){
    // Always finish a pending pair, even when the observation window changed in between.
    volatile L64* timing=nullptr;
    auto bank=bankOf(e,(U32)trace->counter[29]);
    U64 beforeEnd=0;
    if(!sub)for(auto& slot:e->pair->records){
        if(slot.used==2&&slot.resource==resource&&_InterlockedCompareExchange(&slot.used,3,2)==2){
            int index=chosen(slot.bytes,slot.policy);
            if(!slot.mapped){
                if(index>=0)finishExisting(e,slot,index);
                else if(auto id=poolIndex(slot.bytes);id>=0)endPrivate(e,slot,id);
                else failUpload(e,0x80070057u);
                slot.resource=nullptr;slot.bytes=0;
                if(slot.policy==24||slot.policy==28||slot.policy==30||slot.policy>=36)slot.used=0;else _InterlockedExchange(&slot.used,0);
                recordCount(bank,15);recordCount(bank,17);return;
            }
            U64 returned=0;
            if(slot.policy==2){
                returned=stamp();
                int k=family(slot.bytes);
                timing=trace->counter+8300+32*k;
                profile(slot,e->pair->histories[k],k);
            }
            U64 t0=timing?stamp():0;
            if(!slot.policy)VectorWrite(slot.mapped,slot.scratch,slot.bytes);
            else {
                if(slot.policy==7)StreamCopy(slot.mapped,slot.scratch,slot.bytes);
                else BulkCopy(slot.mapped,slot.scratch,slot.bytes);
                WriteFence();
            }
            if(timing){
                U64 t1=stamp();
                add(timing[12],slot.afterMap-slot.entry);
                add(timing[13],slot.sent-slot.afterMap);
                add(timing[14],returned-slot.sent);
                add(timing[15],t1-t0);
                add(timing[17],t0-returned);
            }
            if(index>=0)savePayload(e->pair,index,slot);
            else if(usePool(slot.policy))registerPool(e,slot);
            slot.mapped=nullptr;slot.resource=nullptr;slot.bytes=0;
            if(slot.policy==24||slot.policy==28||slot.policy==30||slot.policy>=36)slot.used=0;else _InterlockedExchange(&slot.used,0);
            recordCount(bank,15);break;
        }
    }
    if(timing)beforeEnd=stamp();
    call<15,void>(e->real,resource,sub);
    if(timing)add(timing[16],stamp()-beforeEnd);
    recordCount(bank,17);
}
// For the medium sizes we also ask whether there would be any benefit in
// retaining earlier, nonconsecutive uploads. This tag is for statistics only.
// A decision to skip a transfer always uses all bytes, never this tag.
static void recent(Recorder& ob,Record& s){
    U32 n=s.bytes;
    if(n>4096||!n)return;
    const auto in=reinterpret_cast<const U64*>(s.scratch);
    const int k=family(n);
    auto a=trace->counter+9900+8*k;
    U32 serial=++ob.ordinal[k];
    U64 h=n;
    for(U32 i=0;i<n/8;i+=2){
        h^=in[i];h=(h<<11)|(h>>53);h*=0x9E3779B185EBCA87ULL;h+=in[i+1];
    }
    U32 bucket=(U32)((h^(h>>32))&8191u);
    auto& p=ob.set[bucket];
    add(a[0]);add(a[1],n);
    if(p.bytes==n&&p.sig==h){
        U32 gap=serial-p.stamp;add(a[2]);add(a[3],n);
        if(gap<=2)add(a[4]);
        if(gap<=16)add(a[5]);
        if(gap<=128)add(a[6]);
        if(gap<=2048)add(a[7]);
    }
    p.sig=h;p.bytes=n;p.stamp=serial;
}
static U32 ObservedMap(Endpoint* ctx,void* resource,U32 sub,U32 op,U32 flags,void* out){
    if(trace->counter[29]!=6)return BeginMap(ctx,resource,sub,op,flags,out);
    auto start=tick();
    auto hr=BeginMap(ctx,resource,sub,op,flags,out);
    auto stop=tick();
    trace->counter[9010]=stop;
    trace->counter[9011]=GetCurrentThreadId();
    cost(14,stop-start);
    if((L32)hr>=0&&resource){
        auto ob=ctx->pair->rec;
        if(!ob)return hr;
        U32 category=19,dim=0,bytes=0;
        call<7,void>(resource,&dim);
        if(dim==1){
            Desc d;call<10,void>(resource,&d);bytes=d.bytes;
            if(d.bind==4)category=family(bytes);
            else if(d.bind&1)category=op==4?12:13;
            else if(d.bind&2)category=op==4?14:15;
            else category=op==4?16:17;
        }else category=18;
        for(auto& open:ob->active)if(!open.ptr){
            open.ptr=resource;open.bin=category;open.bytes=bytes;
            auto p=trace->counter+9800+category*5;
            add(p[0]);add(p[1],bytes);if(stop-start<=5700000u)add(p[2],stop-start);
            open.tick=tick();
            break;
        }
    }
    return hr;
}
static void ObservedUnmap(Endpoint* ctx,void* resource,U32 sub){
    if(trace->counter[29]!=6){EndMap(ctx,resource,sub);return;}
    auto before=tick();
    auto ob=ctx->pair->rec;
    volatile L64* p=nullptr;
    if(ob&&resource)for(auto& it:ob->active)if(it.ptr==resource){
        p=trace->counter+9800+it.bin*5;
        if(before-it.tick<=5700000u)add(p[3],before-it.tick);
        it.ptr=nullptr;break;
    }
    if(ob)for(auto& r:ctx->pair->records)if(r.used==2&&r.resource==resource){
        recent(*ob,r);break;
    }
    U64 t0=tick();
    EndMap(ctx,resource,sub);
    U64 t1=tick();
    cost(15,t1-t0);if(p&&t1-t0<=5700000u)add(p[4],t1-t0);
    cost(152,t0-before);
}

static const Guid iidDXGIDevice={0x54ec77fa,0x1377,0x44e6,{0x8c,0x32,0x88,0xfd,0x5f,0x44,0xc8,0x4c}};
struct AdapterDesc{wchar_t text[128];U32 vendor,device,subsys,revision;U64 dedicated,sharedSys,shared;U64 luid;};
static bool isW5700(void* dev){
    void* g=nullptr;void* a=nullptr;
    if(qi(dev,iidDXGIDevice,&g)!=0||!g)return false;
    bool ok=call<7,U32>(g,&a)==0&&a;
    if(ok){
        auto d=static_cast<AdapterDesc*>(HeapAlloc(GetProcessHeap(),8,sizeof(AdapterDesc)));
        ok=d&&call<8,U32>(a,d)==0&&d->vendor==0x1002&&d->device==0x7312;
        // Different Navi 10 products share this PCI id. Require the exact model token as well.
        if(ok){
            ok=false;
            for(U32 i=0;i+5<128&&d->text[i];i++){
                auto s=d->text+i;
                if((!i||s[-1]==L' ')&&(s[0]==L'W'||s[0]==L'w')&&s[1]==L'5'&&s[2]==L'7'
                    &&s[3]==L'0'&&s[4]==L'0'&&(!s[5]||s[5]==L' ')){ok=true;break;}
            }
        }
        if(d)HeapFree(GetProcessHeap(),0,d);
    }
    release(a);release(g);return ok;
}
static void wrap(void** device,void** context){
    if(!trace)return;
    auto c=trace->counter;add(c[21]);
    void* d=nullptr;void* k=nullptr;void* dc=nullptr;
    if(device&&*device)qi(*device,iidID3D11Device5,&d);
    if(context&&*context)qi(*context,iidID3D11DeviceContext4,&k);
    if(!d&&k){call<3,void>(k,&dc);if(dc){qi(dc,iidID3D11Device5,&d);release(dc);}}
    if(!k&&d){dc=nullptr;call<40,void>(d,&dc);if(dc){qi(dc,iidID3D11DeviceContext4,&k);release(dc);}}
    Pair* pair=nullptr;
    if(d&&k&&isW5700(d))pair=static_cast<Pair*>(HeapAlloc(GetProcessHeap(),8,sizeof(Pair)));
    if(!pair){release(k);release(d);add(c[7]);return;}
    pair->rec=static_cast<Recorder*>(HeapAlloc(GetProcessHeap(),8,sizeof(Recorder)));
    pair->ctx.table=ctxTable;pair->ctx.real=k;pair->ctx.pair=pair;
    pair->dev.table=devTable;pair->dev.real=d;pair->dev.pair=pair;
    pair->refs=0;
    c[20]=call<37,U32>(d);
    if(device&&*device){release(*device);*device=&pair->dev;pair->refs++;}
    if(context&&*context){release(*context);*context=&pair->ctx;pair->refs++;}
    const U64 ordinal=(U64)_InterlockedExchangeAdd64(c+5,1);
    pair->privateCounts=ordinal<4?c+11200+ordinal*9000:nullptr;
    add(c[6]);
}
// The system runtime is selected by its full Windows system-directory path.
// Only the D3D11 creation API actually used by this Unity build is instrumented.
#define API extern "C" __declspec(dllexport) U32
API D3D11CreateDevice(void* a,U32 type,void* sw,U32 flags,const U32* levels,U32 count,U32 sdk,
                      void** device,U32* level,void** context){
    auto f=reinterpret_cast<decltype(&D3D11CreateDevice)>(entry("D3D11CreateDevice"));
    if(!f)return 0x80004005u;
    U32 hr=f(a,type,sw,flags,levels,count,sdk,device,level,context);
    if(hr==0&&((device&&*device)||(context&&*context)))wrap(device,context);
    return hr;
}
API D3D11On12CreateDevice(void* a,U32 flags,const U32* levels,U32 count,void* const* qs,U32 n,U32 mask,
                          void** dev,void** ctx,U32* fl){
    auto f=reinterpret_cast<decltype(&D3D11On12CreateDevice)>(entry("D3D11On12CreateDevice"));
    return f?f(a,flags,levels,count,qs,n,mask,dev,ctx,fl):0x80004005u;
}
API D3D11CreateDeviceAndSwapChain(void* a,U32 type,void* sw,U32 flags,const U32* levels,U32 count,U32 sdk,
                                 const void* desc,void** chain,void** dev,U32* fl,void** ctx){
    auto f=reinterpret_cast<decltype(&D3D11CreateDeviceAndSwapChain)>(entry("D3D11CreateDeviceAndSwapChain"));
    return f?f(a,type,sw,flags,levels,count,sdk,desc,chain,dev,fl,ctx):0x80004005u;
}
