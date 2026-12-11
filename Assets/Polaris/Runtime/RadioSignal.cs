using System;

namespace Polaris
{
    // One datagram is 20 ms of mono audio. The room assigns the speaker byte.
    // Two little-endian sequence bytes precede the logarithmic 8-bit samples.
    internal sealed class RadioSignal
    {
        internal const int Rate=8000, Samples=160, Header=3, Bytes=Header+Samples;
        static readonly byte[] encode=new byte[4097];
        static readonly float[] decode=new float[256];
        static readonly float[] flutter=new float[200];
        float bass, low, smooth, gain, envelope;
        int phase, running, flying;
        uint noise=17;
        ushort sequence;

        static RadioSignal()
        {
            for (int i=0;i<encode.Length;i++)
                encode[i]=(byte)Math.Round(127*Math.Log(1+255*i/4096.0)/Math.Log(256));
            for (int i=0;i<decode.Length;i++)
                decode[i]=(float)((Math.Pow(256,(i&127)/127.0)-1)/255)*(i<128 ? 1 : -1);
            for (int i=0;i<flutter.Length;i++)
                flutter[i]=.91f+.09f*(float)Math.Sin(2*Math.PI*i/flutter.Length);
        }

        internal static float Decode(byte sample) => decode[sample];
        internal bool BreakingUp { get; private set; }

        internal void Reset()
        {
            bass=low=smooth=gain=envelope=0;
            running=flying=0;
            BreakingUp=false;
        }

        internal void Encode(float[] mono,bool sprint,bool airborne,byte[] packet)
        {
            packet[1]=(byte)sequence;
            packet[2]=(byte)(sequence>>8);
            sequence++;
            for (int i=0;i<Samples;i++)
            {
                // Short dropouts follow the speaker. Fade the edges over 4 ms.
                running=sprint ? (running+1)%6800 : 0;
                flying=airborne ? (flying+1)%2880 : 0;
                BreakingUp=(running>=3520 && running<4320) || (flying>=640 && flying<1520);
                gain=Math.Clamp(gain+(BreakingUp ? -.03125f : .03125f),0,1);

                // Remove bass, soften the top end, then add mild saturation,
                // amplitude flutter and a small amount of speech-dependent hiss.
                float x=mono[i];
                bass+=.21f*(x-bass);
                low+=.82f*(x-bass-low);
                smooth+=.82f*(low-smooth);
                float driven=smooth*4.2f;
                float voice=driven/(1+Math.Abs(driven));
                envelope=Math.Max(Math.Abs(voice),envelope*.998f);
                noise=unchecked(noise*1664525u+1013904223u);
                float hiss=((noise>>16)/32768f-1)*.038f*envelope;
                float y=gain*(voice*flutter[phase]+hiss);
                if (++phase==flutter.Length) phase=0;
                int index=Math.Min(4096,(int)(Math.Abs(y)*4096+.5f));
                packet[Header+i]=(byte)(encode[index] | (y<0 ? 128 : 0));
            }
        }
    }

    // One short jitter buffer per speaker. Network writes and mixer reads never
    // call Unity APIs while holding the lock. Keep recent speech after a stall.
    internal sealed class RadioBuffer
    {
        const int Frame=RadioSignal.Samples;
        readonly float[] samples=new float[Frame*12];
        int head,count;
        ushort last;
        double received=-1, fraction;
        bool playing;
        float tail;

        internal void Clear()
        {
            lock (samples)
            {
                head=count=0;
                received=-1;
                fraction=tail=0;
                playing=false;
            }
        }

        internal bool Push(byte[] data,double now)
        {
            if (data.Length!=RadioSignal.Bytes) return false;
            ushort number=(ushort)(data[1] | data[2]<<8);
            lock (samples)
            {
                int delta=unchecked((short)(number-last));
                bool fresh=received<0 || now-received>.45;
                if (!fresh && delta<=0) return false;
                if (fresh || delta>4)
                {
                    head=count=0;
                    fraction=0;
                    playing=false;
                    delta=1;
                }
                if (count+delta*Frame>samples.Length)
                {
                    head=(head+count-Frame*3)%samples.Length;
                    count=Frame*3;
                }
                for (int i=1;i<delta;i++)
                    for (int j=0;j<Frame;j++) Append(0);
                for (int i=RadioSignal.Header;i<data.Length;i++) Append(RadioSignal.Decode(data[i]));
                received=now;
                last=number;
                return true;
            }
        }

        void Append(float value)
        {
            samples[(head+count)%samples.Length]=value;
            count++;
        }

        internal void Mix(float[] output,int channels,int rate)
        {
            lock (samples)
            {
                if (!playing && count>=Frame*3) playing=true;
                if (!playing && tail==0) return;
                double step=(double)RadioSignal.Rate/rate;
                for (int i=0;i<output.Length;i+=channels)
                {
                    if (playing && count>0)
                    {
                        float a=samples[head], b=count>1 ? samples[(head+1)%samples.Length] : 0;
                        tail=a+(b-a)*(float)fraction;
                        fraction+=step;
                        while (fraction>=1 && count>0)
                        {
                            fraction--;
                            head=(head+1)%samples.Length;
                            count--;
                        }
                        if (count==0) { playing=false; fraction=0; }
                    }
                    else
                    {
                        tail*=.97f;
                        if (Math.Abs(tail)<.00001f) { tail=0; break; }
                    }
                    for (int c=0;c<channels;c++) output[i+c]+=tail*.85f;
                }
            }
        }
    }
}
