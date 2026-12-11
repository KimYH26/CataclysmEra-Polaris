using System;
using System.IO;
using UnityEngine;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        int steps, shots;
        internal sealed partial class Party
        {
            readonly int[] heardSteps = new int[4], heardShots = new int[4], seenCasts = new int[4];
            readonly SpellRing[] pulses = new SpellRing[4];
            readonly float[] hidePulse = new float[4];

            static void WriteStock(BinaryWriter w,TonicStack s)
            {
                w.Write(s.Count); w.Write(s.NextRecovery); w.Write(s.ResetIn); w.Write(s.LastGain);
            }

            static void ReadStock(BinaryReader r,TonicStack s) =>
                s.Mirror(r.ReadInt32(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());

            void WriteWorld(BinaryWriter w,int slot)
            {
                var owner = f.team[slot];
                var pack = owner.Run.Inventory;
                w.Write(f.grove.Spent);
                for (int i=0;i<4;i++)
                {
                    var a = f.team[i];
                    w.Write(a != null);
                    if (!a) continue;
                    w.Write(a.Run.Phase == ExpeditionPhase.InField); w.Write(a.Aboard); w.Point(a.explorer.transform.position);
                    w.Write(a.explorer.transform.eulerAngles.y); w.Point(a.explorer.View.transform.forward);
                    w.Write((byte)a.SelectedRole); w.Write(a.proxy ? a.remoteLamp : a.FlashlightOn);
                    w.Write((byte)a.Weapon.Gear); a.CurrentMotion.Write(w);
                    w.Write(a.Falling);
                    a.fall?.Write(w);
                    w.Write(a.steps); w.Write(a.shots); w.Write(a.Spells.CastNumber);
                    w.Write(MageSpells.Code(a.Spells.LastCast)); w.Point(a.Spells.PulseOrigin);
                }
                foreach (var c in f.creatures) c.WritePose(w);
                foreach (var p in f.pickups)
                {
                    w.Write(p.State); w.Point(p.Position); w.Write(p.Sample.Integrity);
                    w.Write(pack.Items.Contains(p.Sample));
                }
                foreach (var site in f.surveySites) w.Write(f.Surveyed(site));
                foreach (var t in f.transports) { w.Write(t.Occupancy); w.Write(t.Moving); w.Write(t.Elapsed); }
                w.Write(owner.boardingRevision);
                w.Write(Array.IndexOf(f.transports,owner.Ride));
                w.Write(owner.Aboard ? owner.Ride.SeatOf(owner.explorer) : -1);
                w.Write((byte)owner.Run.Phase); w.Write(owner.Run.Health); w.Write(owner.Run.BleedingSeconds);
                w.Write(owner.explorer.Mana); w.Write(MageSpells.Code(owner.Spells.LastCast));
                w.Write(owner.Spells.Cooldown); w.Write(owner.Spells.Message ?? "");
                w.Write(owner.Weapon.Loaded); w.Write(owner.Weapon.Reserve); w.Write(owner.Weapon.ReloadRemaining);
                WriteStock(w,pack.HealthTonics); WriteStock(w,pack.ManaTonics);
                w.Write(f.ammoCases.Count);
                foreach (var box in f.ammoCases) { w.Point(box.Ground); w.Write(box.Count); }
                w.Write(f.droppedTonics.Count);
                foreach (var pile in f.droppedTonics)
                {
                    w.Write(pile.Stock == f.Run.Inventory.HealthTonics); w.Point(pile.Ground); w.Write(pile.Count);
                }
            }

            void ReadWorld(BinaryReader r)
            {
                f.grove.Mirror(r.ReadUInt64());
                for (int i=0;i<4;i++)
                {
                    if (!r.ReadBoolean()) { HideAvatar(i); continue; }
                    bool active = r.ReadBoolean(), seated = r.ReadBoolean();
                    var pos = r.Point(); float yaw = r.ReadSingle(); var look = r.Point();
                    var role = (ExplorerRole)r.ReadByte(); bool lamp = r.ReadBoolean();
                    var gear = (FieldGear)r.ReadByte(); var motion = TeamMotion.Read(r);
                    if (!FieldKit.Valid(gear)) throw new InvalidDataException();
                    var fall=r.ReadBoolean() ? receivedFalls[i] : null;
                    fall?.Read(r);
                    if (i==Slot) f.MirrorFall(fall,pos);
                    int steps = r.ReadInt32(), shots = r.ReadInt32(), cast = r.ReadInt32(), spell = r.ReadInt32();
                    var center = r.Point();
                    if (i != Slot)
                    {
                        ShowAvatar(i,active,pos,yaw,role,lamp && !seated,look,seated,gear,motion,fall);
                        if (active && steps != heardSteps[i]) avatars[i].Play(f.rules.sprintStep);
                        if (active && shots != heardShots[i]) avatars[i].Play(f.Weapon.ReportSound);
                    }
                    if (cast != seenCasts[i] && spell >= 0) ShowPulse(i,spell,center);
                    heardSteps[i]=steps; heardShots[i]=shots; seenCasts[i]=cast;
                }
                foreach (var c in f.creatures) c.ReadPose(r);
                var pack = f.Run.Inventory;
                foreach (var p in f.pickups)
                {
                    p.Mirror(r.ReadByte(),r.Point());
                    float integrity = r.ReadSingle();
                    pack.Mirror(p.Sample,r.ReadBoolean(),integrity);
                }
                foreach (var site in f.surveySites) if (r.ReadBoolean()) f.surveyed.Add(site);
                foreach (var t in f.transports) t.Mirror(r.ReadInt32(),r.ReadBoolean(),r.ReadSingle());
                seatRevision = r.ReadInt32();
                int truck = r.ReadInt32(), seat = r.ReadInt32();
                var ride = truck < 0 ? null : f.transports[truck];
                if (ride != f.Ride)
                {
                    if (ride) f.explorer.Sit(ride.seats[seat]);
                    else f.explorer.PlaceAt(f.Ride.entry);
                    f.Ride = ride;
                    f.InventoryOpen = false;
                    if (f.Spells.Open) f.Spells.Cancel();
                    f.RefreshControls();
                }
                var phase = (ExpeditionPhase)r.ReadByte();
                f.Run.MirrorHealth(r.ReadSingle(),r.ReadSingle(),phase == ExpeditionPhase.Lost);
                f.explorer.SyncMana(r.ReadSingle());
                f.Spells.Mirror(r.ReadInt32(),r.ReadSingle(),r.ReadString());
                f.Weapon.SyncStock(r.ReadInt32(),r.ReadInt32(),r.ReadSingle());
                ReadStock(r,pack.HealthTonics); ReadStock(r,pack.ManaTonics);
                ReadPiles(r);
                if (phase == ExpeditionPhase.InField || resultSent) return;
                // Only the owning PC credits this pack. Keep retrying a failed local save.
                if (phase == ExpeditionPhase.Extracted && !f.Run.Extract()) return;
                resultSent = true;
                f.InventoryOpen = f.Paused = false;
                f.Spells.Reset();
                f.RefreshControls();
                server.Send(PacketBytes(Packet.Settled,w => w.Write(round)));
            }

            void ReadPiles(BinaryReader r)
            {
                var mat = f.sampleCanister.GetComponent<Renderer>().sharedMaterial;
                int count = r.ReadInt32();
                if (count < 0 || count > 1500) throw new InvalidDataException();
                for (int i=0;i<count;i++)
                {
                    var p = r.Point(); int units = r.ReadInt32();
                    while (i < f.ammoCases.Count && f.ammoCases[i].Ground != p)
                    {
                        f.ammoCases[i].Remove(); f.ammoCases.RemoveAt(i);
                    }
                    if (i == f.ammoCases.Count) f.ammoCases.Add(new AmmoPickup(p,f.transform,mat));
                    f.ammoCases[i].Count = units;
                }
                while (f.ammoCases.Count > count) { f.ammoCases[count].Remove(); f.ammoCases.RemoveAt(count); }
                count = r.ReadInt32();
                if (count < 0 || count > 1500) throw new InvalidDataException();
                for (int i=0;i<count;i++)
                {
                    bool health = r.ReadBoolean(); var p = r.Point(); int units = r.ReadInt32();
                    var stock = health ? f.Run.Inventory.HealthTonics : f.Run.Inventory.ManaTonics;
                    while (i < f.droppedTonics.Count && (f.droppedTonics[i].Ground != p || f.droppedTonics[i].Stock != stock))
                    {
                        f.droppedTonics[i].Remove(); f.droppedTonics.RemoveAt(i);
                    }
                    if (i == f.droppedTonics.Count) f.droppedTonics.Add(new TonicPickup(stock,health,p,f.transform,mat));
                    f.droppedTonics[i].Count = units;
                }
                while (f.droppedTonics.Count > count) { f.droppedTonics[count].Remove(); f.droppedTonics.RemoveAt(count); }
            }
        }
    }
}
