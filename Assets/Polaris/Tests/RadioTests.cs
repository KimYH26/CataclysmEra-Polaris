using System;
using NUnit.Framework;

namespace Polaris.Tests
{
    public class RadioTests
    {
        sealed class Input : RadioMicrophone.IDevice
        {
            public bool Available { get; set; }=true;
            public int Position { get; set; }
            public int stops;
            public UnityEngine.AudioClip Begin()
            {
                var clip=UnityEngine.AudioClip.Create("Synthetic input",16000,1,16000,false);
                var samples=new float[16000];
                for (int i=0;i<samples.Length;i++) samples[i]=i<8000 ? .25f : -.25f;
                clip.SetData(samples,0);
                return clip;
            }
            public void End() => stops++;
        }

        [Test]
        public void MicrophoneReadsWholeFramesAcrossWrapAndStopsOnDeviceLoss()
        {
            var device=new Input();
            var mic=new RadioMicrophone(device);
            int sent=0;
            float first=0,last=0;
            void Capture(float[] block) { sent++; first=block[0]; last=block[^1]; }
            try
            {
                mic.Start();
                device.Position=319;
                mic.Pump(Capture);
                Assert.AreEqual(0,sent);
                device.Position=320;
                mic.Pump(Capture);
                Assert.AreEqual(1,sent);
                Assert.IsTrue(mic.Ready);
                device.Position=15840;
                mic.Pump(Capture);
                Assert.AreEqual(7,sent);
                device.Position=160;
                mic.Pump(Capture);
                Assert.AreEqual(8,sent);
                Assert.AreEqual(-.25f,first,.001f);
                Assert.AreEqual(.25f,last,.001f);
                device.Position=-1;
                mic.Pump(Capture);
                Assert.IsFalse(mic.Open);
                Assert.IsFalse(mic.Ready);
                Assert.IsNotEmpty(mic.Error);
                Assert.AreEqual(1,device.stops);
                device.Available=false;
                mic.Start();
                Assert.IsFalse(mic.Open);
                Assert.IsNotEmpty(mic.Error);
            }
            finally { mic.Stop(); }
        }

        static float[] Tone()
        {
            var mono=new float[RadioSignal.Samples];
            for (int i=0;i<mono.Length;i++) mono[i]=.16f*(float)Math.Sin(2*Math.PI*i/16);
            return mono;
        }

        [Test]
        public void InterferenceRepeatsOnlyWhileTheSpeakerRunsOrJumps()
        {
            var voice=new RadioSignal();
            var packet=new byte[RadioSignal.Bytes];
            var mono=Tone();
            int silent=0;
            for (int i=0;i<135;i++)
            {
                voice.Encode(mono,i>=10 && i<100,i>=100,packet);
                bool quiet=true;
                for (int j=RadioSignal.Header;j<packet.Length;j++)
                    quiet &= RadioSignal.Decode(packet[j])==0;
                if (quiet) silent++;
                if (i<10) Assert.IsFalse(quiet);
                if (i==34 || i==76 || i==106 || i==124) Assert.IsTrue(quiet);
            }
            Assert.That(silent,Is.InRange(12,24));
            voice.Encode(mono,false,false,packet);
            Assert.IsFalse(voice.BreakingUp);
            Assert.IsTrue(Array.Exists(packet[RadioSignal.Header..],x=>Math.Abs(RadioSignal.Decode(x))>.05f));
        }

        [Test]
        public void StereoCaptureIsAveragedAndSilenceStaysSilent()
        {
            var source=new float[882*2];
            for (int i=0;i<source.Length;i+=2) { source[i]=.5f; source[i+1]=-.5f; }
            var mono=new float[RadioSignal.Samples];
            RadioMicrophone.Downmix(source,2,mono);
            var data=new byte[RadioSignal.Bytes];
            new RadioSignal().Encode(mono,false,false,data);
            Assert.IsTrue(Array.TrueForAll(data,x=>x==0));
        }

        [Test]
        public void PlaybackHandlesWrapLossDuplicatesAndMute()
        {
            var voice=new RadioSignal();
            var packet=new byte[RadioSignal.Bytes];
            voice.Encode(Tone(),false,false,packet);
            var buffer=new RadioBuffer();
            Assert.IsFalse(buffer.Push(new byte[2],0));
            packet[1]=254; packet[2]=255;
            Assert.IsTrue(buffer.Push(packet,0));
            Assert.IsFalse(buffer.Push(packet,.01));
            packet[1]=packet[2]=0;
            Assert.IsTrue(buffer.Push(packet,.04));
            packet[1]=255; packet[2]=255;
            Assert.IsFalse(buffer.Push(packet,.05));
            var stereo=new float[3*960*2];
            buffer.Mix(stereo,2,48000);
            Assert.Greater(Math.Abs(stereo[48]),.01f);
            Assert.AreEqual(stereo[48],stereo[49]);
            Assert.AreEqual(0,stereo[2500]);
            Assert.Greater(Math.Abs(stereo[3888]),.01f);
            Assert.IsTrue(buffer.Push(packet,1));
            buffer.Clear();
            Array.Clear(stereo,0,stereo.Length);
            buffer.Mix(stereo,2,48000);
            Assert.IsTrue(Array.TrueForAll(stereo,x=>x==0));
        }
    }
}
