using System;
using UnityEngine;

namespace Polaris
{
    // All radio voices are centred and independent of avatar distance or life state.
    [RequireComponent(typeof(AudioSource))]
    internal sealed class RadioPlayback : MonoBehaviour
    {
        readonly RadioBuffer[] voices = { new(), new(), new(), new() };
        readonly double[] activeUntil = new double[4];
        AudioClip silence;
        volatile int rate=48000;

        void Awake()
        {
            rate=Math.Max(8000,AudioSettings.outputSampleRate);
            var source=GetComponent<AudioSource>();
            source.playOnAwake=false;
            source.loop=true;
            source.spatialBlend=0;
            source.priority=32;
            source.ignoreListenerPause=true;
            silence=AudioClip.Create("Team radio carrier",1024,1,rate,false);
            source.clip=silence;
            source.Play();
        }

        void OnEnable() => AudioSettings.OnAudioConfigurationChanged+=AudioChanged;
        void OnDisable() => AudioSettings.OnAudioConfigurationChanged-=AudioChanged;
        void AudioChanged(bool changed)
        {
            rate=Math.Max(8000,AudioSettings.outputSampleRate);
            GetComponent<AudioSource>().Play();
        }

        internal void Receive(int slot,byte[] packet)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if (voices[slot].Push(packet,now)) activeUntil[slot]=now+.24;
        }

        internal bool Speaking(int slot) => activeUntil[slot]>Time.realtimeSinceStartupAsDouble;
        internal void Forget(int slot) { voices[slot].Clear(); activeUntil[slot]=0; }

        void OnAudioFilterRead(float[] data,int channels)
        {
            Array.Clear(data,0,data.Length);
            foreach (var voice in voices) voice.Mix(data,channels,rate);
            float gain=GameOptions.RadioGain;
            for (int i=0;i<data.Length;i++) data[i]=Math.Clamp(data[i],-1,1)*gain;
        }

        void OnDestroy() { if (silence) Destroy(silence); }
    }
}
