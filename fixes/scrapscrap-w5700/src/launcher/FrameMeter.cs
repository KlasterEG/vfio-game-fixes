// Process-specific Windows frame statistics. Uses the sole display source on the test machine (0).
// Memory-mapped statistics are aggregate output of the local test library only.
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Runtime.InteropServices;
using System.Collections.Generic;

public static class FrameMeter {
    [StructLayout(LayoutKind.Sequential)] struct OpenInfo {
        public IntPtr dc;public uint handle,low,high,source;
    }
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromHdc(ref OpenInfo info);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryStatistics(IntPtr buffer);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint rights,bool inherit,int id);
    [DllImport("kernel32.dll")] static extern int CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern IntPtr CreateWaitableTimerExW(IntPtr sa,IntPtr name,uint flags,uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h,ref long ticks,int period,IntPtr apc,IntPtr arg,bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint ms);
    static void Pause(IntPtr h){
        long due=-14500;
        if(h!=IntPtr.Zero && SetWaitableTimer(h,ref due,0,IntPtr.Zero,IntPtr.Zero,false)){
            if(WaitForSingleObject(h,50)!=0)throw new Exception("Timer was not signalled");
        } else Thread.Sleep(1);
    }
    static void Profile(string dest,long[] before,long[] after){
        int[] sizes={24576,24768,528,2368,3984,2272,2448,2192,0,1,2,3};
        using(var sw=new StreamWriter(new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false))){
            sw.WriteLine("size,count,bytes,nonzero16,last_nonzero_end,changed16,span,runs,nonzero_blocks256,same_ptr,same_content,same_both,empty,map,prepare,fill,transfer,unmap,profile,qpc_freq");
            for(int i=0;i<12;i++){
                sw.Write(sizes[i]);
                for(int j=0;j<18;j++){var k=i*32+j;sw.Write(","+(after[k]-before[k]));}
                sw.WriteLine(","+Stopwatch.Frequency);
            }
        }
    }
    static double Percentile(List<double> v,double p) {
        if(v.Count==0)return 0;
        var a=v.OrderBy(k=>k).ToArray();return a[(int)Math.Ceiling(a.Length*p)-1];
    }
    static void Check(int status,string operation){
        if(status!=0)throw new InvalidOperationException(operation+" status "+status.ToString("X8"));
    }
    static uint Read32(IntPtr address,int offset){return unchecked((uint)Marshal.ReadInt32(address,offset));}
    static long[] Sizes(MemoryMappedViewAccessor m){
        var a=new long[8194];m.ReadArray(32*8,a,0,a.Length);
        var b=new long[a.Length];
        for(int i=0;i<4;i++){m.ReadArray((32+11200+9000*i)*8,b,0,b.Length);for(int j=0;j<a.Length;j++)a[j]+=b[j];}
        return a;
    }
    static void WriteSizes(string dest,long[] before,long[] after){
        using(var sw=new StreamWriter(new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false))){
            sw.WriteLine("bytes,discards,redirects,total_capacity_bytes,redirect_capacity_bytes");
            for(int i=1;i<=4096;i++){
                long n=after[i]-before[i],u=after[i+4097]-before[i+4097];
                if(n!=0||u!=0)sw.WriteLine($"{16*i},{n},{u},{16*i*n},{16*i*u}");
            }
        }
    }
    static void TimeDump(string file,long[] old,long[] now,double elapsed,double frames){
        long D(int slot)=>now[slot-9000]-old[slot-9000];
        double cycles=D(9010);
        if(cycles<=0||frames<=0)throw new Exception("Cycle data missing");
        double k=elapsed*1000/cycles/frames;
        string[] names="QueryInterface,AddRef,Release,GetDevice,GetPrivateData,SetPrivateData,SetPrivateDataInterface,VSSetConstantBuffers,PSSetShaderResources,PSSetShader,PSSetSamplers,VSSetShader,DrawIndexed,Draw,Map,Unmap,PSSetConstantBuffers,IASetInputLayout,IASetVertexBuffers,IASetIndexBuffer,DrawIndexedInstanced,DrawInstanced,GSSetConstantBuffers,GSSetShader,IASetPrimitiveTopology,VSSetShaderResources,VSSetSamplers,Begin,End,GetData,SetPredication,GSSetShaderResources,GSSetSamplers,OMSetRenderTargets,OMSetRenderTargetsAndUnorderedAccessViews,OMSetBlendState,OMSetDepthStencilState,SOSetTargets,DrawAuto,DrawIndexedInstancedIndirect,DrawInstancedIndirect,Dispatch,DispatchIndirect,RSSetState,RSSetViewports,RSSetScissorRects,CopySubresourceRegion,CopyResource,UpdateSubresource,CopyStructureCount,ClearRenderTargetView,ClearUnorderedAccessViewUint,ClearUnorderedAccessViewFloat,ClearDepthStencilView,GenerateMips,SetResourceMinLOD,GetResourceMinLOD,ResolveSubresource,ExecuteCommandList,HSSetShaderResources,HSSetShader,HSSetSamplers,HSSetConstantBuffers,DSSetShaderResources,DSSetShader,DSSetSamplers,DSSetConstantBuffers,CSSetShaderResources,CSSetUnorderedAccessViews,CSSetShader,CSSetSamplers,CSSetConstantBuffers,VSGetConstantBuffers,PSGetShaderResources,PSGetShader,PSGetSamplers,VSGetShader,PSGetConstantBuffers,IAGetInputLayout,IAGetVertexBuffers,IAGetIndexBuffer,GSGetConstantBuffers,GSGetShader,IAGetPrimitiveTopology,VSGetShaderResources,VSGetSamplers,GetPredication,GSGetShaderResources,GSGetSamplers,OMGetRenderTargets,OMGetRenderTargetsAndUnorderedAccessViews,OMGetBlendState,OMGetDepthStencilState,SOGetTargets,RSGetState,RSGetViewports,RSGetScissorRects,HSGetShaderResources,HSGetShader,HSGetSamplers,HSGetConstantBuffers,DSGetShaderResources,DSGetShader,DSGetSamplers,DSGetConstantBuffers,CSGetShaderResources,CSGetUnorderedAccessViews,CSGetShader,CSGetSamplers,CSGetConstantBuffers,ClearState,Flush,GetType,GetContextFlags,FinishCommandList,CopySubresourceRegion1,UpdateSubresource1,DiscardResource,DiscardView,VSSetConstantBuffers1,HSSetConstantBuffers1,DSSetConstantBuffers1,GSSetConstantBuffers1,PSSetConstantBuffers1,CSSetConstantBuffers1,VSGetConstantBuffers1,HSGetConstantBuffers1,DSGetConstantBuffers1,GSGetConstantBuffers1,PSGetConstantBuffers1,CSGetConstantBuffers1,SwapDeviceContextState,ClearView,DiscardView1,UpdateTileMappings,CopyTileMappings,CopyTiles,UpdateTiles,ResizeTilePool,TiledResourceBarrier,IsAnnotationEnabled,SetMarkerInt,BeginEventInt,EndEvent,Flush1,SetHardwareProtectionState,GetHardwareProtectionState,Signal,Wait,unused149,unused150,unused151,UnmapDiagnostic".Split(',');
        using(var sw=new StreamWriter(new FileStream(file+".timing.csv",FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false))){
            sw.WriteLine("slot,method,calls,cycles,over28500,over285000,per_frame,ms_per_frame,mean_us,render_thread,tsc_per_second,excluded_cycles_samples");
            for(int i=0;i<names.Length;i++){
                int pos=9100+4*i;
                if(D(pos)==0)continue;
                sw.WriteLine($"{i},{names[i]},{D(pos)},{D(pos+1)},{D(pos+2)},{D(pos+3)},{D(pos)/frames:F3},{D(pos+1)*k:F5},{D(pos+1)*k*frames*1000/D(pos):F4},{now[11]},{cycles/elapsed:F0},{D(10240+i)}");
            }
        }
        string[] keys="24576,24768,528,2368,3984,2272,2448,2192,small,medium,large,other,vertex_discard,vertex_other,index_discard,index_other,misc_discard,misc_other,texture,unknown".Split(',');
        using(var sw=new StreamWriter(new FileStream(file+".maps.csv",FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false))){
            sw.WriteLine("family,maps,bytes,per_frame,kib_per_frame,map_ms,write_ms,unmap_ms,recurring,tag_hits,tag_bytes,within2,within16,within128,within2048");
            for(int i=0;i<keys.Length;i++){
                int p=9800+i*5,q=9900+i*8;
                if(D(p)==0)continue;
                sw.Write($"{keys[i]},{D(p)},{D(p+1)},{D(p)/frames:F2},{D(p+1)/1024.0/frames:F2},{D(p+2)*k:F4},{D(p+3)*k:F4},{D(p+4)*k:F4}");
                if(i<12)sw.Write($",{D(q)},{D(q+2)},{D(q+3)},{D(q+4)},{D(q+5)},{D(q+6)},{D(q+7)}");else sw.Write(",,,,,,,");
                sw.WriteLine();
            }
        }
    }
    public static void Capture(int pid,MemoryMappedViewAccessor mm,int seconds,int warmup,string file,string hist){
        var previous=CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        var info=new OpenInfo();
        IntPtr timer=IntPtr.Zero,query=IntPtr.Zero,process=IntPtr.Zero;
        try{
            if(IntPtr.Size!=8)throw new Exception("Requires x64");
            process=OpenProcess(0x0400,false,pid);
            if(process==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            info.dc=GetDC(IntPtr.Zero);
            try{Check(D3DKMTOpenAdapterFromHdc(ref info),"OpenAdapter");}
            finally{ReleaseDC(IntPtr.Zero,info.dc);}
            if(info.source!=0)throw new Exception("Expected primary display source 0, got "+info.source);
            query=Marshal.AllocHGlobal(8192);Marshal.Copy(new byte[8192],0,query,8192);
            Marshal.WriteInt32(query,0,8); // D3DKMT_QUERYSTATISTICS_PROCESS_VIDPNSOURCE
            Marshal.WriteInt32(query,4,unchecked((int)info.low));Marshal.WriteInt32(query,8,unchecked((int)info.high));
            Marshal.WriteIntPtr(query,16,process);
            Check(D3DKMTQueryStatistics(query),"QueryStatistics");
            var freq=(double)Stopwatch.Frequency;
            var samples=new List<double>();
            long V(int index){
                long n=mm.ReadInt64(index*8);
                if(index>=8&&index<9000)for(int j=0;j<4;j++)n+=mm.ReadInt64((11200+j*9000+index)*8);
                return n;
            }
            long[] BankTotals(int first,int count){
                var data=new long[count];
                for(int i=0;i<count;i++)data[i]=V(first+i);
                return data;
            }
            long mode=V(0);
            Console.WriteLine($"Ready pid={pid} source={info.source} mode={mode} initialFrame={Read32(query,24)} warmup={warmup}s");
            if(warmup>0)Thread.Sleep(warmup*1000);
            var baseline=Sizes(mm);
            long[] p0=new long[384];mm.ReadArray(8300*8,p0,0,p0.Length); long guard=V(29);
            long[] c0=BankTotals(8700,46),u0=BankTotals(10600,56);
            timer=CreateWaitableTimerExW(IntPtr.Zero,IntPtr.Zero,2,0x100002);
            var t0=new long[1500];if(guard==6||guard==8||guard==9)mm.ReadArray(9000*8,t0,0,t0.Length);
            var start=DateTimeOffset.Now;
            long baseCount=V(9),baseBytes=V(10),baseRedir=V(13),baseC=V(15);
            uint initial=0,latest=0,firstCancel=0,lastCancel=0;
            int polls=0,notFocused=0,jumps=0;long prev=0,lastWrite=0,startTick=0,endTick=0;
            double maxGap=0,firstEvent=-1,lastEvent=-1,focusedTime=0;
            bool lastFocus=false;
            using(var sw=new StreamWriter(new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false))){
                sw.WriteLine("elapsed_ms,frame,cancelled,queued,focused,mode,discards,capacity_bytes,writecombined,redirects,redirected_bytes,completed,busy,failedmaps,query_gap_ms");
                while(true){
                    Check(D3DKMTQueryStatistics(query),"QueryStatistics");
                    var stamp=Stopwatch.GetTimestamp();
                    uint next=Read32(query,24),cancelled=Read32(query,28),queued=Read32(query,32),fg;
                    GetWindowThreadProcessId(GetForegroundWindow(),out fg);
                    bool focused=fg==(uint)pid;
                    if(polls==0){startTick=stamp;prev=stamp;initial=latest=next;firstCancel=cancelled;}
                    long gapTicks=stamp-prev;
                    double gap=1000.0*gapTicks/freq;
                    if(lastFocus)focusedTime+=gap;
                    if(!focused)notFocused++;
                    maxGap=Math.Max(maxGap,gap);
                    double ms=1000.0*(stamp-startTick)/freq;
                    bool finish=ms>=seconds*1000;
                    if(next!=latest){
                        if(next<latest)throw new Exception("Frame counter reset");
                        double t=ms-gap/2;
                        if(lastEvent<0)firstEvent=t;
                        if(next-latest>1)jumps++;
                        else if(lastEvent>=0)samples.Add(t-lastEvent);
                        lastEvent=t;
                    }
                    if(polls==0||finish||next!=latest||lastFocus!=focused||1000*(stamp-lastWrite)>=100*freq){
                        if(V(0)!=mode||V(3)!=pid||(mode>0&&V(1)<=Native.Tick()))throw new Exception("Changed trial mode or process");
                        sw.WriteLine($"{ms:F4},{next},{cancelled},{queued},{(focused?1:0)},{mode},{V(9)},{V(10)},{V(11)},{V(13)},{V(14)},{V(15)},{V(16)},{V(18)},{gap:F4}");
                        lastWrite=stamp;
                    }
                    latest=next;lastCancel=cancelled;prev=stamp;lastFocus=focused;polls++;endTick=stamp;
                    if(finish)break;
                    Pause(timer);
                }
            }
            var end=DateTimeOffset.Now;
            var t1=new long[1500];if(guard==6||guard==8||guard==9)mm.ReadArray(9000*8,t1,0,t1.Length);
            long count=V(9)-baseCount,bytes=V(10)-baseBytes,redirects=V(13)-baseRedir,done=V(15)-baseC;
            WriteSizes(hist,baseline,Sizes(mm));
            if(guard!=V(29))throw new Exception("Changed trial policy");
            if(guard==2){
                long[] p1=new long[384];mm.ReadArray(8300*8,p1,0,p1.Length);
                Profile(file+".profile.csv",p0,p1);
            }
            long[] c1=BankTotals(8700,46),u1=BankTotals(10600,56);
            long Delta(int i)=>c1[i]-c0[i];
            if(guard>=3){
                var keys=new[]{"retained","delayed","cacheHits","savedBytes","changed","lateErrors","invalidated","executed","extra0","extra1","lastError","extra2","reuse24576","reuse24768","reuse528","reuse2192","poolMaps","poolCapacity","poolBytes","rebinds","whole","delta","identical","retired","notReady","fallback","poolErrors","pages","restore","otherRef","ranged","restoredBytes","largePages","upd16","upd64","cycles16","cycles64","updFallback","updUnknown","updOutlier","shadow","shadowRead","shadowBlocked","shadowChanged","extraHits","extraBytes"};
                using(var sw=new StreamWriter(new FileStream(file+".reuse.csv",FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false))){
                    sw.WriteLine(string.Join(",",keys));
                    sw.WriteLine(string.Join(",",Enumerable.Range(0,keys.Length).Select(i=>Delta(i).ToString())));
                }
                if(Delta(5)!=0 || c1[5]!=0)throw new Exception("Deferred Map failed; test invalid");
            }
            double duration=(endTick-startTick)/freq,frames=(double)latest-initial;
            if(frames==0)throw new Exception("No submitted frames on display source 0.");
            if(guard==25){
                string[] classes={"texture","uav","srv","constant","vertex","index","other"};
                using(var sw=new StreamWriter(new FileStream(file+".uploads.csv",FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false))){
                    sw.WriteLine("group,updates,bytes,boxes,tscCycles,migrationsOrOutliers,large,maxBytes,version1,perFrame,MiB_per_frame,approx_ms_per_frame");
                    for(int i=0;i<classes.Length;i++){
                        long U(int j)=>u1[8*i+j]-u0[8*i+j];
                        if(U(0)==0)continue;
                        sw.WriteLine($"{classes[i]},{U(0)},{U(1)},{U(2)},{U(3)},{U(4)},{U(5)},{u1[8*i+6]},{U(7)},{U(0)/frames:F3},{U(1)/frames/1048576:F3},{U(3)/2849903.0/frames:F4}");
                    }
                }
            }
            if(guard==6)TimeDump(file,t0,t1,duration,frames);
            if(guard==8||guard==9){
                using(var sw=new StreamWriter(new FileStream(file+".views.csv",FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false))){
                    sw.WriteLine("stage,calls,slots,nullCalls,same,reusedNull,reusedView,confirmedChecks,conflicts");
                    for(int i=0;i<2;i++){
                        sw.Write(i==0?"PS":"VS");
                        for(int j=0;j<8;j++){int n=1400+16*i+j;sw.Write(","+(t1[n]-t0[n]));}
                        sw.WriteLine();
                    }
                }
            }
            var measured=lastEvent>firstEvent&&jumps==0?(frames-1)*1000.0/(lastEvent-firstEvent):0;
            string report=$"start={start:o} end={end:o} sec={duration:F5} frameStart={initial} frameEnd={latest} frames={frames} fps={frames/duration:F4} intervalFPS={measured:F4} p50ms={Percentile(samples,.5):F3} p95ms={Percentile(samples,.95):F3} p99ms={Percentile(samples,.99):F3} policy={guard} maxPollGapMs={maxGap:F2} jumps={jumps} cancelled={lastCancel-firstCancel} polls={polls} backgroundPolls={notFocused} focusPct={100*focusedTime/(duration*1000):F3} mode={mode} mappedCB={count} capacityMiB={bytes/1048576.0:F2} relayed={redirects} completed={done} reused={Delta(2)} avoidedMiB={Delta(3)/1048576.0:F2} sentMiBperFrame={(bytes-Delta(3)-Delta(17)+Delta(18)+Delta(31))/1048576.0/frames:F3} lateErrors={Delta(5)} poolErrors={Delta(26)} poolOps={Delta(16)} deltaOps={Delta(21)} restored={Delta(28)}";
            Console.WriteLine(report);
            using(var w=new StreamWriter(new FileStream(file+".txt",FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false)))w.WriteLine(report);
        }finally{
            if(timer!=IntPtr.Zero)CloseHandle(timer);
            if(process!=IntPtr.Zero)CloseHandle(process);
            if(query!=IntPtr.Zero)Marshal.FreeHGlobal(query);
            if(info.handle!=0)D3DKMTCloseAdapter(ref info.handle);
            CultureInfo.CurrentCulture=previous;
        }
    }
}
