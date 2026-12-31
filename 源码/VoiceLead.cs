using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Squad {
    // Optional short voice pre-roll. A detected speech segment, a matching foreground
    // window and explicit opt-in are all required. Never used by the manual triggers.
    internal partial class Shell {
        sealed class LeadFrame {
            public long At;
            public byte[] Jpeg;
            public IntPtr Window;
            public bool Detail;
        }
        readonly List<LeadFrame> recentVoiceFrames=new List<LeadFrame>();
        volatile int leadGeneration;
        void EndLead(){
            leadGeneration++;
            lock(recentVoiceFrames){
                foreach(var f in recentVoiceFrames)Array.Clear(f.Jpeg,0,f.Jpeg.Length);
                recentVoiceFrames.Clear();
            }
        }
        void StartLead(IntPtr handle,int requested){
            EndLead();
            if(!reporting||requested<=0||listener==null||!listener.Listening||listener.Calibrating||handle==IntPtr.Zero)return;
#if APP_TESTS
            if(!generalMode||!WindowChoice.OwnFixtures.Contains(handle))return;
#endif
            int request=leadGeneration,run=reportGeneration,source=sourceVersion;
            var bound=target;var client=link;
            bool detail=style.Detail&&(localTrial||client!=null&&client.Detail);
            long start=liveTime.ElapsedMilliseconds;
            Func<bool> current=()=>request==leadGeneration&&sourceVersion==source&&!ending&&reporting&&run==reportGeneration&&
                liveTime.ElapsedMilliseconds-start<3600&&ForegroundGame.Active()==handle&&(bound==null||bound.InFront());
            Task.Run(async ()=>{
                try{
                    while(current()){
                        long at=liveTime.ElapsedMilliseconds;
                        if(Interlocked.CompareExchange(ref captureBusy,0,0)==0){
                            var data=bound==null?FrameGrab.Take(handle,current,detail):FrameGrab.TakeSelected(bound.Item,current,detail);
                            if(data!=null){
                                lock(recentVoiceFrames){
                                    if(!current()){Array.Clear(data,0,data.Length);break;}
                                    recentVoiceFrames.Add(new LeadFrame{At=at,Jpeg=data,Window=handle,Detail=detail});
                                    while(recentVoiceFrames.Count>5||at-recentVoiceFrames[0].At>550){
                                        var old=recentVoiceFrames[0];recentVoiceFrames.RemoveAt(0);
                                        Array.Clear(old.Jpeg,0,old.Jpeg.Length);
                                    }
                                }
                            }
                        }
                        await Task.Delay((int)Math.Max(12,115-(liveTime.ElapsedMilliseconds-at))).ConfigureAwait(false);
                    }
                }catch{/* A normal capture on the hit remains available. */}
                finally{
                    if(request==leadGeneration)Post(()=>{if(request==leadGeneration)EndLead();});
                }
            });
        }
        LeadFrame TakeLead(long now,IntPtr handle,bool detail){
            if(voiceLead==0)return null;
            lock(recentVoiceFrames){
                var chosen=recentVoiceFrames.Where(f=>f.Window==handle&&(!f.Detail||detail)&&now>=f.At&&now-f.At<=520)
                    .OrderBy(f=>Math.Abs(now-f.At-voiceLead)).FirstOrDefault();
                if(chosen!=null)recentVoiceFrames.Remove(chosen);
                return chosen;
            }
        }
    }
}
