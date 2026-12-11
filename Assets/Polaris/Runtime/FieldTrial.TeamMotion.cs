using System.IO;
using UnityEngine;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        [System.Flags]
        internal enum PoseFlags : byte { Airborne=1, Sprint=2, Focus=4, Stowed=8 }
        internal enum Gesture : byte { None, Pulse, Gather, Drink, Cast }

        // Keep the last accepted gesture in every snapshot. The upper five bits
        // distinguish consecutive identical actions even when a packet is lost.
        byte gesture;
        internal void Signal(Gesture action) => gesture = (byte)(((gesture+8)&248) | (int)action);

        PoseFlags LocalPose =>
            (explorer.Grounded ? 0 : PoseFlags.Airborne) |
            (explorer.Sprinting ? PoseFlags.Sprint : 0) |
            (Weapon.Aiming ? PoseFlags.Focus : 0) |
            (Weapon.Equipped ? 0 : PoseFlags.Stowed);

        internal TeamMotion CurrentMotion => new(
            (proxy ? remotePose : LocalPose) | (Weapon.Equipped && !Aboard ? 0 : PoseFlags.Stowed),
            Weapon.Reloading ? (byte)(1+Mathf.RoundToInt(Mathf.Clamp01(Weapon.ReloadProgress)*254)) : (byte)0,
            gesture);

        internal readonly struct TeamMotion
        {
            internal readonly PoseFlags flags;
            internal readonly byte progress, gesture;
            internal TeamMotion(PoseFlags flags,byte progress,byte gesture)
            {
                this.flags=flags;
                this.progress=progress;
                this.gesture=gesture;
            }
            internal bool Has(PoseFlags flag) => (flags & flag)!=0;
            internal void Write(BinaryWriter w) { w.Write((byte)flags); w.Write(progress); w.Write(gesture); }
            internal static TeamMotion Read(BinaryReader r) => new((PoseFlags)r.ReadByte(),r.ReadByte(),r.ReadByte());
        }

        internal sealed partial class Party
        {
            sealed partial class Avatar
            {
                readonly Transform torso, head, leftKnee, rightKnee, leftElbow, rightElbow, bottle;
                TeamMotion motion;
                Gesture action;
                Vector3 velocity, gaze;
                float age, breath, air, landing, sprint, focus, dip;
                bool wasAirborne;

                void ReceiveMotion(TeamMotion next,bool reset)
                {
                    bool airborne = !seated && next.Has(PoseFlags.Airborne);
                    if (reset)
                    {
                        velocity=Vector3.zero;
                        stride=landing=sprint=focus=dip=0;
                        air=airborne ? 1 : 0;
                        action=Gesture.None;
                    }
                    else if (wasAirborne && !airborne) landing=1;
                    if (!seated && next.gesture!=motion.gesture)
                    {
                        action=(Gesture)(next.gesture & 7);
                        age=0;
                    }
                    wasAirborne=airborne;
                    motion=next;
                    UpdateOutfit();
                }

                void UpdateOutfit()
                {
                    bool handsBusy=action==Gesture.Cast || action==Gesture.Drink || action==Gesture.Gather;
                    bool show=fallen==null && !seated && !motion.Has(PoseFlags.Stowed) && !handsBusy;
                    carry.gameObject.SetActive(show);
                    leftArm.gameObject.SetActive(!show);
                    rightArm.gameObject.SetActive(!show);
                    bottle.gameObject.SetActive(fallen==null && !seated && action==Gesture.Drink);
                }

                // Animate from horizontal travel only. Smooth the uneven displacement
                // between snapshots so feet keep moving between network updates.
                internal void Animate()
                {
                    float dt=Time.deltaTime;
                    if (!Visible || dt<=0) return;
                    float t=1-Mathf.Exp(-20*dt), blend=1-Mathf.Exp(-11*dt);
                    Vector3 next=Vector3.Lerp(root.position,goal,t);
                    if (fallen!=null)
                    {
                        var waist=torso.position;
                        root.SetPositionAndRotation(next,turn);
                        torso.position=waist;
                        PoseFall(t);
                        return;
                    }
                    Vector3 travel=next-root.position;
                    travel.y=0;
                    root.SetPositionAndRotation(next,Quaternion.Slerp(root.rotation,turn,t));
                    velocity=Vector3.Lerp(velocity,seated ? Vector3.zero : travel/dt,blend);
                    Vector3 local=root.InverseTransformDirection(velocity);
                    float speed=local.magnitude;
                    float move=seated ? 0 : Mathf.Clamp01(speed/2.5f);
                    float forward=local.z/Mathf.Max(.01f,speed), side=local.x/Mathf.Max(.01f,speed);
                    air=Mathf.Lerp(air,wasAirborne ? 1 : 0,t);
                    landing=Mathf.MoveTowards(landing,0,dt*3.6f);
                    sprint=Mathf.Lerp(sprint,motion.Has(PoseFlags.Sprint) ? move : 0,blend);
                    focus=Mathf.Lerp(focus,motion.Has(PoseFlags.Focus) && motion.progress==0 ? 1 : 0,blend);
                    float cycle=motion.progress==0 ? 0 : Mathf.Sin(Mathf.PI*(motion.progress-1)/254f);
                    dip=Mathf.Lerp(dip,cycle,t);
                    stride=Mathf.Repeat(stride+Mathf.Min(speed,8)*dt*Mathf.Lerp(3.1f,2.5f,sprint)*(1-air),2*Mathf.PI);
                    breath=Mathf.Repeat(breath+dt*2.1f,2*Mathf.PI);

                    age+=dt;
                    float duration=action switch {
                        Gesture.Pulse=>.22f, Gesture.Drink=>1.05f, Gesture.Cast=>.72f, _=>.78f
                    };
                    if (action!=Gesture.None && age>=duration)
                    {
                        action=Gesture.None;
                        UpdateOutfit();
                    }
                    float phase=Mathf.Clamp01(age/duration);
                    float reach=action==Gesture.None ? 0 : Mathf.SmoothStep(0,1,Mathf.Min(phase*3,(1-phase)*3));
                    float gather=action==Gesture.Gather ? reach : 0;
                    float drink=action==Gesture.Drink ? reach : 0;
                    float cast=action==Gesture.Cast ? reach : 0;
                    float pulse=action==Gesture.Pulse ? (1-phase)*(1-phase) : 0;
                    float step=move*(1-air), wave=Mathf.Sin(stride)*step;
                    float bounce=Mathf.Cos(2*stride)*step;
                    float crouch=Mathf.Max(Mathf.Sin(landing*Mathf.PI),gather);
                    float rise=.006f*Mathf.Sin(breath)+bounce*.014f
                        -wave*wave*(.064f+.083f*sprint)-.17f*crouch-.10f*gather;
                    float lean=seated ? 0 : 10*sprint*forward+49*gather+9*crouch-5*pulse;
                    torso.localPosition=new(0,.85f+rise,0);
                    torso.localRotation=Quaternion.Euler(lean,-wave*6+cast*13,-side*move*5+wave*2);
                    head.localRotation=Quaternion.Slerp(head.localRotation,
                        Quaternion.Euler(pitch-lean*.55f+gather*20-drink*24,0,wave*-2),t);
                    if (light.enabled && gaze.sqrMagnitude>.1f) light.transform.rotation=Quaternion.LookRotation(gaze);

                    float bend=70*crouch+22*gather;
                    LegPose(left,leftKnee,1,forward,side,step,bend,rise);
                    LegPose(right,rightKnee,-1,forward,side,step,bend,rise);
                    if (carry.gameObject.activeSelf)
                    {
                        // One stylised upper-body pose keeps both gloves attached to the artwork.
                        carry.localPosition=new(0,.45f+.055f*focus-.045f*dip,.10f-.035f*pulse);
                        carry.localRotation=Quaternion.Euler(pitch*.52f-9*focus+19*dip-10*pulse+7*sprint,
                            focus*17,16*dip+wave*3);
                    }
                    else
                    {
                        float swing=wave*(25+14*sprint)*forward;
                        leftArm.localRotation=Quaternion.Euler(seated ? -38 : -7-swing-55*cast-19*air,0,-16*cast-9*air);
                        rightArm.localRotation=Quaternion.Euler(seated ? -38 : -7+swing*(1-reach)-83*cast-45*gather-47*drink-12*air,
                            -40*drink,18*cast+8*air-20*drink);
                        leftElbow.localRotation=Quaternion.Euler(-13-20*sprint-23*cast,0,0);
                        rightElbow.localRotation=Quaternion.Euler(-13-20*sprint*(1-drink)-90*drink-12*cast+8*gather,0,0);
                    }
                }

                void LegPose(Transform hip,Transform knee,float sign,float forward,float side,float step,float kneeBend,float rise)
                {
                    float wave=sign*Mathf.Sin(stride)*step;
                    float lift=Mathf.Max(0,sign*Mathf.Cos(stride))*step;
                    float bend=lift*(34+30*sprint)+kneeBend;
                    float angle=wave*forward*(26+13*sprint)-bend*.5f;
                    hip.localPosition=new(-sign*.14f,.83f+rise,0);
                    hip.localRotation=Quaternion.Euler(seated ? -83 : Mathf.Lerp(angle,sign>0 ? -52 : -16,air),
                        0,seated ? 0 : wave*side*23-sign*air*6);
                    knee.localRotation=Quaternion.Euler(seated ? 86 : Mathf.Lerp(bend,sign>0 ? 69 : 47,air),0,0);
                }
            }
        }
    }
}
