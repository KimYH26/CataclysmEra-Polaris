using System.IO;
using UnityEngine;

namespace Polaris
{
    public sealed partial class FieldCreature
    {
        internal void BeginReplica()
        {
            agent.enabled = false;
            enabled = false;
        }

        internal void WritePose(BinaryWriter w)
        {
            w.Point(transform.position);
            w.Write(transform.eulerAngles.y);
            w.Write((byte)State);
            w.Write(Health);
            w.Write(FrozenSeconds);
            w.Write(hitFeedback);
            w.Point(body.localPosition);
            w.Point(body.localEulerAngles);
            w.Write(legs.Length > 0 ? legs[0].localEulerAngles.x : 0f);
            if (blind) w.Point(target);
        }

        internal void ReadPose(BinaryReader r)
        {
            transform.SetPositionAndRotation(r.Point(), Quaternion.Euler(0,r.ReadSingle(),0));
            var previous = State;
            State = (CreatureState)r.ReadByte();
            Health = r.ReadInt32();
            FrozenSeconds = r.ReadSingle();
            hitFeedback = r.ReadSingle();
            body.localPosition = r.Point();
            body.localEulerAngles = r.Point();
            float angle = r.ReadSingle();
            for (int i=0;i<legs.Length;i++) legs[i].localRotation = Quaternion.Euler(i%2==0 ? angle : -angle,0,0);
            if (blind) target = r.Point();
            if (previous == State) return;
            foreach (var box in hitboxes) box.enabled = State != CreatureState.Down;
            if (State == CreatureState.Frozen)
            {
                frost ??= new SpellRing(trial,transform);
                frost.Show(transform.position+Vector3.up*0.45f,0.72f,SpellEffect.Frost);
            }
            else frost?.Hide();
            if (!blind) return;
            if (State == CreatureState.Windup)
            {
                warning ??= new SpellRing(trial,transform,"Listener strike");
                warning.Show(target+Vector3.up*0.12f,slamRadius,new Color(1f,0.16f,0.06f),true);
                voice.PlayOneShot(warningCall,GameOptions.EffectsGain);
            }
            else
            {
                warning?.Hide();
                if (previous == CreatureState.Windup && State == CreatureState.Return) voice.PlayOneShot(slam,GameOptions.EffectsGain);
                if (State == CreatureState.Down || State == CreatureState.Frozen) voice.Stop();
            }
        }
    }
}
