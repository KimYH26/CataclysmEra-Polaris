using System.IO;
using UnityEngine;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        bool remoteLamp, resting;
        PoseFlags remotePose;
        int boardingRevision;
        GameObject effectsRoot;

        internal sealed partial class Party
        {
            int seatRevision;
            bool resultSent;

            // A guest has a private expedition and loadout on the host. Only the main
            // trial runs Update, owns the scene, accesses local input or writes camp saves.
            void CreateActor(int slot, Plan p)
            {
                var context = new GameObject("P" + (slot+1) + " simulation");
                context.SetActive(false);
                var a = context.AddComponent<FieldTrial>();
                f.team[slot] = a;
                a.proxy = true;
                a.hostWorld = f;
                a.proxyRole = p.role;
                a.CaseEquipped = p.dampingCase;
                a.rules = f.rules;
                a.transports = f.transports;
                a.surveySites = f.surveySites;
                a.hazards = f.hazards;
                a.sampleCanister = f.sampleCanister;
                a.creatures = f.creatures;
                a.Listener = f.Listener;
                a.pickups = f.pickups;
                a.ammoCases = f.ammoCases;
                a.droppedTonics = f.droppedTonics;
                a.surveyed = f.surveyed;
                a.explorer = new GameObject("Remote explorer").AddComponent<FieldExplorer>();
                a.explorer.transform.position = f.insertion.position + offsets[slot];
                a.explorer.ConfigureRemote(f.explorer.View.transform.localPosition);
                a.effectsRoot = new GameObject("Remote effects");
                a.Weapon = Instantiate(f.rules.issuedCarbine,a.explorer.View.transform,false);
                a.Weapon.Initialize(a.explorer.View,a.effectsRoot.transform);
                foreach (var renderer in a.Weapon.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                a.Weapon.ShotSound += a.OnShotSound;
                a.Weapon.Issue(p.supply, p.gear, showModel:false);
                a.Weapon.SetEquipped(true);
                a.Run = new Expedition(f.rules.startingHealth,f.rules.packSlots,f.rules.integrityLossPerDamage,null,f.rules.kgPerPackSlot);
                a.Run.Deploy(p.slots);
                var pack = a.Run.Inventory;
                pack.BaseLimitKg = f.rules.BaseLimitKg(p.role);
                pack.EquipmentMass = () => a.Weapon.MassKg;
                pack.HealthTonics.Issue(p.health,f.rules.tonicMassKg,f.rules.tonicHealth,f.rules.tonicResetSeconds);
                if (p.role == ExplorerRole.Mage)
                    pack.ManaTonics.Issue(p.mana,f.rules.tonicMassKg,f.rules.tonicMana,f.rules.tonicResetSeconds);
                a.explorer.Pack = pack;
                a.explorer.ResetVitals(p.role == ExplorerRole.Mage ? f.rules.mageMaxMana : 0,f.rules.manaPerRestSecond);
                a.Spells = new MageSpells(a,f.creatures);
                a.resting = true;
            }

            void RemoveActor(int i, bool dropped)
            {
                var a = f.team[i];
                if (a)
                {
                    if (dropped && a.Run.Phase == ExpeditionPhase.InField)
                    {
                        Vector3 at = a.Aboard ? a.Ride.entry.position : a.explorer.transform.position;
                        foreach (var item in a.Run.Inventory.Items)
                            a.pickups.Find(p => p.Sample == item)?.Place(at);
                    }
                    if (a.Ride) a.Ride.Release(a.explorer);
                    a.tumble?.Dispose();
                    if (a.explorer) Destroy(a.explorer.gameObject);
                    Destroy(a.effectsRoot);
                    Destroy(a.gameObject);
                    f.team[i] = null;
                }
                HideAvatar(i);
            }

            void AdvanceHost()
            {
                float dt = Time.deltaTime;
                foreach (var truck in f.transports) if (truck.Moving) truck.Advance(dt);
                f.grove.Check(f.team);
                bool done = true;
                for (int i=0;i<4;i++)
                {
                    var a = f.team[i];
                    if (!a) continue;
                    a.AdvanceFall(dt);
                    if (i == 0 && a.Paused)
                    {
                        a.Spells.Advance(dt);
                        a.Run.AdvanceBleeding(dt);
                        a.Run.Inventory.HealthTonics.Advance(dt);
                        a.Run.Inventory.ManaTonics.Advance(dt);
                    }
                    if (a.Run.Phase == ExpeditionPhase.InField)
                    {
                        if (a.Aboard && a.Ride.Arrived) a.FinishDeparture();
                        else if (a.OnFoot) a.ResolveHazard(Time.time);
                        if (i != 0)
                        {
                            a.Spells.Advance(dt);
                            a.Run.AdvanceBleeding(dt);
                            a.Run.Inventory.HealthTonics.Advance(dt);
                            a.Run.Inventory.ManaTonics.Advance(dt);
                            if (!a.Falling && (a.resting || a.Aboard)) a.explorer.Rest(dt);
                            if (a.Weapon.Equipped) a.Weapon.Advance(dt,false,a.Weapon.TriggerHeld,false);
                        }
                    }
                    if (a.Run.Phase == ExpeditionPhase.InField || (i != 0 && !settled[i])) done = false;
                    if (i != 0)
                    {
                        ShowAvatar(i,a.Run.Phase == ExpeditionPhase.InField,a.explorer.transform.position,a.explorer.transform.eulerAngles.y,
                            a.SelectedRole,a.remoteLamp && a.OnFoot,a.explorer.View.transform.forward,a.Aboard,
                            a.Weapon.Gear,a.CurrentMotion,a.fall);
                        if (a.OnFoot && heardSteps[i] != a.steps) avatars[i].Play(f.rules.sprintStep);
                        heardSteps[i] = a.steps;
                    }
                }
                if (!done) return;
                Running = false;
                for (int i=1;i<4;i++) { RemoveActor(i,false); ready[i] = false; }
                foreach (var creature in f.creatures) creature.Suspend();
                Lobby();
            }

            internal void SendOrder(Order order, int a, int b)
            {
                if (!Running || server == null || f.Falling || f.Run.Phase != ExpeditionPhase.InField) return;
                server.Send(PacketBytes(Packet.Input,w => {
                    w.Write(round); w.Write(seatRevision); w.Write((byte)order); w.Write(a); w.Write(b);
                    w.Point(f.explorer.transform.position);
                    w.Write(f.explorer.transform.eulerAngles.y);
                    w.Write(f.explorer.View.transform.localEulerAngles.x);
                    w.Write(f.InventoryOpen); w.Write(f.FlashlightOn);
                    w.Write((byte)f.LocalPose);
                }),order == Order.Move);
            }

            void ReadOrder(int i, BinaryReader r)
            {
                var a = f.team[i];
                if (!a || a.Falling || a.Run.Phase != ExpeditionPhase.InField || r.ReadInt32() != a.boardingRevision) return;
                var order = (Order)r.ReadByte();
                int n = r.ReadInt32(), option = r.ReadInt32();
                var pos = r.Point();
                float yaw = r.Number(), pitch = r.Number();
                bool bag = r.ReadBoolean(), lamp = r.ReadBoolean();
                var pose = (PoseFlags)r.ReadByte();
                bool grounded = (pose & PoseFlags.Airborne) == 0;
                if (!(Mathf.Abs(pos.x)<=90 && Mathf.Abs(pos.z-3)<=106 && pos.y>=-8 && pos.y<=32 &&
                    yaw>=0 && yaw<=360 && pitch>=0 && pitch<=360)) return;
                if (a.Aboard)
                {
                    if (order == Order.Leave)
                    {
                        a.LeaveTransport();
                        if (!a.Aboard)
                        {
                            a.explorer.GetComponent<CharacterController>().enabled = false;
                            a.boardingRevision++;
                        }
                    }
                    if (order == Order.Depart) a.ConfirmDeparture();
                    return;
                }
                // Movement is immediate on the owning PC. Shared interactions are
                // checked against this participant's position, capacity and actual stock.
                a.resting = grounded && (pos-a.explorer.transform.position).sqrMagnitude < 0.0001f;
                a.explorer.transform.SetPositionAndRotation(pos,Quaternion.Euler(0,yaw,0));
                a.explorer.View.transform.localRotation = Quaternion.Euler(pitch,0,0);
                a.remoteLamp = lamp && f.SelectedTime == ExpeditionTime.Night;
                a.remotePose = pose;
                if (bag || (pose & PoseFlags.Stowed) != 0) a.Weapon.ReadTrigger(false,false);
                if (a.InventoryOpen != bag) a.SetInventoryOpen(bag,false);
                var pack = a.Run.Inventory;
                switch (order)
                {
                    case Order.Step:
                        if (!bag && grounded && pack.LoadFraction < FieldInventory.HeavyFraction)
                        {
                            a.steps++;
                            a.Listener.Hear(pos,false);
                        }
                        break;
                    case Order.Interact:
                        var target = a.InteractionTarget().sample;
                        if (n != (target == null ? -1 : a.pickups.IndexOf(target))) break;
                        a.Interact();
                        if (a.Aboard) a.boardingRevision++;
                        break;
                    case Order.DrinkHealth: a.UseHealthTonic(); break;
                    case Order.DrinkMana: a.UseManaTonic(); break;
                    case Order.DropHealth: a.DropTonics(pack.HealthTonics,n); break;
                    case Order.DropMana: a.DropTonics(pack.ManaTonics,n); break;
                    case Order.TakeHealth: a.PickUpTonics(pack.HealthTonics,n); break;
                    case Order.TakeMana: a.PickUpTonics(pack.ManaTonics,n); break;
                    case Order.DropSupply: a.DropReserve(n); break;
                    case Order.TakeSupply: a.PickUpReserve(n); break;
                    case Order.DropSample:
                        if (n>=0 && n<a.pickups.Count) a.Drop(a.pickups[n].Sample);
                        break;
                    case Order.Equipment:
                        if (!bag && (pose & PoseFlags.Stowed) == 0)
                        {
                            var trigger = (TriggerOrder)n;
                            bool held = trigger == TriggerOrder.Hold && a.Weapon.Gear == FieldGear.Carbine;
                            bool fire = a.Weapon.ReadTrigger(trigger == TriggerOrder.Tap || held, held);
                            a.Weapon.Advance(0,false,fire,option==1);
                        }
                        break;
                    case Order.Spell: a.Spells.CastRemote(n); break;
                }
            }
        }
    }
}
