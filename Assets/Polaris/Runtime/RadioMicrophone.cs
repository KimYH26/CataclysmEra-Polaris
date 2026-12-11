using System;
using UnityEngine;

namespace Polaris
{
    // Open the default input only for a deliberate push-to-talk press.
    internal sealed class RadioMicrophone
    {
        internal interface IDevice
        {
            bool Available { get; }
            AudioClip Begin();
            int Position { get; }
            void End();
        }

        sealed class DefaultDevice : IDevice
        {
            public bool Available => Microphone.devices.Length>0;
            public AudioClip Begin()
            {
                Microphone.GetDeviceCaps(null,out int min,out int max);
                int rate=Math.Max(min,max>0 ? Math.Min(16000,max) : 16000);
                return Microphone.Start(null,true,1,rate);
            }
            public int Position => Microphone.GetPosition(null);
            public void End() => Microphone.End(null);
        }

        readonly IDevice device;
        readonly float[] mono=new float[RadioSignal.Samples];
        AudioClip input;
        float[] block;
        int cursor,frames,lastPosition;
        double lastChange;
        internal bool Open => input;
        internal bool Ready { get; private set; }
        internal string Error { get; private set; }

        internal RadioMicrophone(IDevice device=null) => this.device=device ?? new DefaultDevice();

        internal void Start()
        {
            Stop();
            Error=null;
            try
            {
                if (!device.Available) { Error="No microphone"; return; }
                input=device.Begin();
                if (!input) { Error="Check microphone access"; return; }
                frames=input.frequency/50;
                if (frames<1 || input.channels<1) { Fail(); return; }
                block=new float[frames*input.channels];
                cursor=lastPosition=0;
                lastChange=Time.realtimeSinceStartupAsDouble;
            }
            catch (Exception) { Fail(); }
        }

        internal void Stop()
        {
            Ready=false;
            if (!input) return;
            try { device.End(); }
            catch (Exception) { Error="Check microphone access"; }
            UnityEngine.Object.Destroy(input);
            input=null;
            block=null;
        }

        void Fail()
        {
            Stop();
            Error="Check microphone access";
        }

        internal void Pump(Action<float[]> send)
        {
            if (!input) return;
            int pos;
            try { pos=device.Position; }
            catch (Exception) { Fail(); return; }
            double now=Time.realtimeSinceStartupAsDouble;
            if (pos<0 || (pos==lastPosition && now-lastChange>1.5)) { Fail(); return; }
            if (pos!=lastPosition) { lastPosition=pos; lastChange=now; }
            int available=(pos-cursor+input.samples)%input.samples;
            // Drop old capture after a long frame instead of sending a backlog.
            if (available>frames*6)
            {
                available=frames*6;
                cursor=(pos-available+input.samples)%input.samples;
            }
            while (available>=frames)
            {
                try { if (!input.GetData(block,cursor)) { Fail(); return; } }
                catch (UnityException) { Fail(); return; }
                Downmix(block,input.channels,mono);
                Ready=true;
                send(mono);
                cursor=(cursor+frames)%input.samples;
                available-=frames;
            }
        }

        internal static void Downmix(float[] source,int channels,float[] mono)
        {
            int frames=source.Length/channels;
            for (int i=0;i<mono.Length;i++)
            {
                int first=i*frames/mono.Length;
                int end=Math.Max(first+1,(i+1)*frames/mono.Length);
                float total=0;
                for (int j=first*channels;j<end*channels;j++) total+=source[j];
                mono[i]=total/((end-first)*channels);
            }
        }
    }
}
