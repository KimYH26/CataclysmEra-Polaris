using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        internal sealed partial class Party
        {
            readonly RadioMicrophone mic=new();
            readonly RadioSignal signal=new();
            readonly byte[] outgoing=new byte[RadioSignal.Bytes];
            RadioPlayback playback;
            Action<float[]> transmit;
            bool muted;
            double errorUntil;
            string lastState,caption;
            int lastSpeakers=-1;

            internal bool RadioAvailable => Online && !Connecting && (!Guest || Slot>0);
            internal bool Transmitting => mic.Open && mic.Ready;
            internal bool Receiving(int slot) => playback && playback.Speaking(slot);

            internal void ToggleRadio()
            {
                muted=!muted;
                if (!muted) return;
                StopTalking();
                if (playback) for (int i=0;i<4;i++) playback.Forget(i);
            }

            internal void StopTalking()
            {
                mic.Stop();
                signal.Reset();
            }

            void TickRadio()
            {
                var keys=Keyboard.current;
                bool allowed=RadioAvailable && Application.isFocused && keys!=null &&
                    !f.display.EditingAddress && !f.display.EditingLoadout && !f.display.Options.BlocksInput;
                bool pointerMenu=f.SetupOpen || f.Paused || f.Aboard || f.InventoryOpen || f.Spells.Open ||
                    (f.WalkingLobby && (f.Hall.Suspended || f.Hall.Spells.Open));
                var mouse=Mouse.current;
                if (allowed && GameOptions.Press(GameAction.Mute,keys,mouse,pointerMenu)) ToggleRadio();
                if (!allowed || muted || !GameOptions.Held(GameAction.Transmit,keys,mouse,pointerMenu))
                {
                    if (mic.Open) StopTalking();
                    return;
                }
                if (GameOptions.Press(GameAction.Transmit,keys,mouse,pointerMenu))
                {
                    signal.Reset();
                    mic.Start();
                }
                if (mic.Open) mic.Pump(transmit ??= TransmitVoice);
                if (mic.Error!=null) errorUntil=Time.realtimeSinceStartupAsDouble+3;
            }

            internal void TransmitVoice(float[] mono)
            {
                if (!RadioAvailable || muted) return;
                bool moving=Running && (f.OnFoot || f.Falling);
                signal.Encode(mono,moving && f.explorer.Sprinting,moving && !f.explorer.Grounded,outgoing);
                outgoing[0]=(byte)Slot;
                if (Guest) wire.SendVoice(server,outgoing);
                else BroadcastVoice(outgoing,0);
            }

            void BroadcastVoice(byte[] packet,int from)
            {
                for (int i=1;i<peers.Length;i++)
                    if (i!=from && peers[i]!=null) wire.SendVoice(peers[i],packet);
            }

            void ReceiveVoice(PartyWire.Link link,byte[] packet)
            {
                if (!RadioAvailable) return;
                if (!Guest)
                {
                    // Only the host assigns identities. Local mute never silences other teammates.
                    packet[0]=(byte)link.slot;
                    BroadcastVoice(packet,link.slot);
                }
                int speaker=packet[0];
                if (muted || speaker>=4 || speaker==Slot) return;
                if (!playback)
                {
                    var obj=new GameObject("Team radio");
                    obj.transform.SetParent(f.transform,false);
                    playback=obj.AddComponent<RadioPlayback>();
                }
                playback.Receive(speaker,packet);
            }

            internal string RadioCaption()
            {
                string state=muted ? "OFF    [M] Enable" :
                    Transmitting ? (signal.BreakingUp ? "TX   /   SIGNAL DROP" : "TX   /   LIVE") :
                    mic.Open ? "Opening mic..." :
                    mic.Error!=null && Time.realtimeSinceStartupAsDouble<errorUntil ? mic.Error+"    [V] Retry" :
                    "[V] Hold to talk    [M] Off";
                state=GameOptions.Hint(state);
                int speakers=0;
                for (int i=0;i<4;i++) if (Receiving(i)) speakers|=1<<i;
                if (state==lastState && speakers==lastSpeakers) return caption;
                lastState=state;
                lastSpeakers=speakers;
                caption="RADIO    "+state;
                if (speakers!=0) caption+="    RX";
                for (int i=0;i<4;i++) if ((speakers & (1<<i))!=0) caption+="  P"+(i+1);
                return caption;
            }

            void DisposeRadio()
            {
                StopTalking();
                if (playback)
                {
                    playback.gameObject.SetActive(false);
                    Destroy(playback.gameObject);
                    playback=null;
                }
            }
        }
    }
}
