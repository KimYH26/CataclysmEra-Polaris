using System.IO;
using UnityEngine;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        internal sealed partial class Party
        {
            // Training scores and props belong to each visitor. Only share presence and poses.
            struct Visitor
            {
                internal bool present;
                internal Vector3 position;
                internal float yaw;
                internal ExplorerRole role;
                internal FieldGear gear;
                internal TeamMotion motion;
                internal float pitch;

                internal void Write(BinaryWriter w)
                {
                    w.Write(present);
                    if (!present) return;
                    w.Point(position); w.Write(yaw); w.Write((byte)role);
                    w.Write((byte)gear); motion.Write(w); w.Write(pitch);
                }

                internal static Visitor Read(BinaryReader r)
                {
                    if (!r.ReadBoolean()) return default;
                    var p=r.Point();
                    float angle=r.ReadSingle();
                    int role=r.ReadByte();
                    var gear=(FieldGear)r.ReadByte();
                    var motion=TeamMotion.Read(r);
                    float pitch=r.ReadSingle();
                    if (!(Mathf.Abs(p.x)<=19 && Mathf.Abs(p.z)<=24 && Mathf.Abs(p.y)<=10 &&
                          Mathf.Abs(angle)<=360 && Mathf.Abs(pitch)<=90) || role>1 || !FieldKit.Valid(gear)) throw new InvalidDataException();
                    return new Visitor{present=true,position=p,yaw=angle,role=(ExplorerRole)role,gear=gear,motion=motion,pitch=pitch};
                }
            }

            readonly Visitor[] visitors=new Visitor[4];
            float nextHall;

            internal void LeftHall()
            {
                ClearAvatars();
                visitors[Slot]=default;
                if (Guest && !Running && server!=null)
                    server.Send(PacketBytes(Packet.Hall,w=>w.Write(false)));
            }

            void ReadHall(PartyWire.Link link,BinaryReader r)
            {
                if (Guest)
                {
                    for(int i=0;i<4;i++) visitors[i]=Visitor.Read(r);
                    if(f.Hall!=null) ShowVisitors();
                }
                else visitors[link.slot]=Visitor.Read(r);
            }

            void ShowVisitors()
            {
                for(int i=0;i<4;i++)
                {
                    if(i==Slot) continue;
                    var v=visitors[i];
                    if(!v.present || (v.position-f.Hall.Position).sqrMagnitude<.55f) { HideAvatar(i); continue; }
                    ShowAvatar(i,true,PracticeHall.Origin+v.position,v.yaw,v.role,false,
                        Quaternion.Euler(v.pitch,v.yaw,0)*Vector3.forward,false,v.gear,v.motion,null);
                }
            }

            void TickHall(float now)
            {
                if(now<nextHall) return;
                nextHall=now+.1f;
                var hall=f.Hall;
                visitors[Slot]=hall==null ? default : new Visitor {
                    present=true,position=hall.Position,yaw=hall.Yaw,role=hall.Role,gear=hall.Gear.Gear,motion=hall.Pose,
                    pitch=Mathf.DeltaAngle(0,hall.Motor.View.transform.localEulerAngles.x)
                };
                if(Guest)
                {
                    if(hall!=null && Slot>0) server.Send(PacketBytes(Packet.Hall,w=>visitors[Slot].Write(w)),true);
                    return;
                }
                if(hall!=null) ShowVisitors();
                byte[] packet=null;
                for(int i=1;i<4;i++)
                {
                    if(peers[i]==null || !visitors[i].present) continue;
                    packet??=PacketBytes(Packet.Hall,w=>{foreach(var v in visitors) v.Write(w);});
                    peers[i].Send(packet,true);
                }
            }
        }
    }
}
