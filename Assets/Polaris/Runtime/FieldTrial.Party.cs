using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        internal Party party;
        readonly FieldTrial[] team = new FieldTrial[4];
        bool proxy;
        ExplorerRole proxyRole;
        FieldTrial hostWorld;
        internal Transform WorldRoot => proxy ? hostWorld.transform : transform;
        internal bool Replica => !proxy && party != null && party.Guest;
        internal bool Shared => proxy || (party != null && party.Running);
        internal bool Simulating => !Replica && (Shared || (!Paused && !Aboard && Run.Phase == ExpeditionPhase.InField));
        internal FieldTrial[] Team => proxy ? hostWorld.team : team;
        internal bool OnFoot => Run.Phase == ExpeditionPhase.InField && !Aboard && !Falling;
        TonicStack GroundStock(TonicStack stock) => !proxy ? stock :
            stock == Run.Inventory.HealthTonics ? hostWorld.Run.Inventory.HealthTonics : hostWorld.Run.Inventory.ManaTonics;

        internal enum TriggerOrder { Release, Tap, Hold }

        internal enum Order : byte
        {
            Move, Step, Interact, Leave, Depart, DrinkHealth, DrinkMana, DropHealth, DropMana,
            TakeHealth, TakeMana, DropSupply, TakeSupply, DropSample, Equipment, Spell
        }

        internal bool Forward(Order order, int a = 0, int b = 0)
        {
            if (!Replica) return false;
            party.SendOrder(order, a, b);
            return true;
        }

        internal void RequestDeployment()
        {
            if (party.Connecting) return;
            if (!party.Online) DeployLocal();
            else party.StartOrReady();
        }

        internal sealed partial class Party : IDisposable
        {
            const int Version = 10;
            internal enum Packet : byte { Hello, Lobby, Ready, Start, Input, World, Settled, Hall }
            readonly FieldTrial f;
            readonly PartyWire.Link[] peers = new PartyWire.Link[4];
            readonly bool[] ready = new bool[4], settled = new bool[4];
            readonly Plan[] plans = new Plan[4];
            readonly Avatar[] avatars = new Avatar[4];
            readonly Vector3[] offsets = { Vector3.zero, Vector3.left * 1.1f, Vector3.right * 1.1f, Vector3.back * 1.2f };
            PartyWire wire;
            PartyWire.Link server;
            float nextSend, deadline;
            bool previousBackground, lost;
            int round;
            static string lastNotice;
            internal string Notice { get; private set; }
            internal void ClearNotice() { if (!Online && !Connecting) Notice = ""; }
            internal bool Online => wire != null;
            internal bool Guest { get; private set; }
            internal bool Running { get; private set; }
            internal int Slot { get; private set; }
            internal int Count { get; private set; }
            internal bool Ready => Guest && Slot > 0 && ready[Slot];
            // The host starts with the last accepted plan even if a cancel crosses
            // the start packet. Never overwrite the guest's saved camp preferences.
            internal ExplorerRole? ConfirmedRole => Guest && Running ? plans[Slot].role : null;
            internal int? ConfirmedSlots => Guest && Running ? plans[Slot].slots : null;
            internal bool? ConfirmedCase => Guest && Running ? plans[Slot].dampingCase : null;
            internal CampLoadout? ConfirmedPack => Guest && Running
                ? new CampLoadout(plans[Slot].health,plans[Slot].mana,plans[Slot].supply,plans[Slot].gear) : null;
            internal ExpeditionTime TimeOfDay { get; private set; }
            internal string Roster { get; private set; } = "";
            internal bool CanStart => Online && !Connecting && !Guest && !Running && f.LoadoutFits &&
                Enumerable.Range(1,3).All(i => peers[i] == null || ready[i]);

            internal Party(FieldTrial field) { f = field; Notice = lastNotice ?? ""; lastNotice = null; }

            struct Plan
            {
                public ExplorerRole role;
                public FieldGear gear;
                public bool dampingCase;
                public int slots, health, mana, supply;
                public void Write(BinaryWriter w)
                {
                    w.Write((byte)role); w.Write(slots); w.Write(health); w.Write(mana); w.Write(supply);
                    w.Write((byte)gear); w.Write(dampingCase);
                }
                public static Plan Read(BinaryReader r) => new Plan { role = (ExplorerRole)r.ReadByte(),
                    slots = r.ReadInt32(), health = r.ReadInt32(), mana = r.ReadInt32(), supply = r.ReadInt32(),
                    gear = (FieldGear)r.ReadByte(), dampingCase = r.ReadBoolean() };
            }

            Plan LocalPlan()
            {
                var p = f.PlannedLoadout;
                return new Plan { role = f.SelectedRole, slots = f.NextPackCapacity,
                    dampingCase = f.Camp.HasDampingCase,
                    health = p.HealthTonics, mana = p.ManaTonics, supply = p.Reserve, gear = p.Gear };
            }

            bool Valid(Plan p)
            {
                if ((int)p.role > 1 || p.slots < f.rules.packSlots || p.slots > f.rules.packSlots + f.rules.packUpgradeCosts.Length ||
                    p.health < 0 || p.mana < 0 || p.supply < 0 || (p.role != ExplorerRole.Mage && p.mana != 0)) return false;
                if (!FieldKit.Valid(p.gear)) return false;
                double mass = f.Weapon.IssueMass(p.gear) + p.supply * f.Weapon.RoundMassKg +
                    ((double)p.health + p.mana) * f.rules.tonicMassKg;
                return mass <= f.PreviewLimitKg(p.role,p.slots) + FieldInventory.WeightToleranceKg;
            }

            internal static byte[] PacketBytes(Packet type, Action<BinaryWriter> write)
            {
                using var stream = new MemoryStream(256);
                using var w = new BinaryWriter(stream);
                w.Write((byte)type);
                write(w);
                return stream.ToArray();
            }

            internal void Open(bool host, string address, bool loopbackOnly = false)
            {
                if (Online || Connecting || f.Run.Phase == ExpeditionPhase.InField) return;
                try { Attach(host, new PartyWire(host, address.Trim(), loopbackOnly)); }
                catch (Exception e) { Notice = e.Message; return; }
            }

            void Attach(bool host, PartyWire connection)
            {
                wire = connection;
                previousBackground = Application.runInBackground;
                Application.runInBackground = true;
                TimeOfDay = f.SelectedTime;
                Guest = !host;
                wire.Accept = () => !Running;
                wire.Joined = Joined;
                wire.Left = Left;
                wire.Received = Receive;
                wire.Voice = ReceiveVoice;
                deadline = Time.realtimeSinceStartup + (wire.Relayed ? 25 : 12);
                Count = host ? 1 : 0;
                Notice = "Connecting...";
                if (host && !wire.Relayed)
                {
                    string ips;
                    try { ips = string.Join(" / ", Dns.GetHostAddresses(Dns.GetHostName())
                        .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))); }
                    catch (SocketException) { ips = ""; }
                    Notice = $"Host    {ips}    UDP {PartyWire.Port}";
                    Lobby();
                }
            }

            void Joined(PartyWire.Link link)
            {
                if (Guest) { server = link; return; }
                int i = Array.FindIndex(peers, 1, p => p == null);
                peers[i] = link;
                link.slot = i;
                ready[i] = false;
                link.Send(PacketBytes(Packet.Hello, w => { w.Write(Version); w.Write(i); }));
                Lobby();
            }

            void Left(PartyWire.Link link)
            {
                if (Guest) { lost = true; return; }
                int i = link.slot;
                peers[i] = null;
                visitors[i] = default;
                HideAvatar(i);
                if (playback) playback.Forget(i);
                ready[i] = false;
                RemoveActor(i, true);
                Lobby();
            }

            void Lobby()
            {
                Count = 1 + peers.Count(p => p != null);
                Roster = $"P1  Host · {f.PlannedLoadout.Gear}";
                for (int i=1;i<4;i++) if (peers[i] != null)
                    Roster += $"    P{i+1}  " + (Running ? plans[i].gear.ToString() :
                        ready[i] ? $"Ready · {plans[i].gear}" : "In lobby");
                var data = PacketBytes(Packet.Lobby,w => {
                    w.Write(Count); w.Write(Running); w.Write((byte)f.SelectedTime); w.Write(Roster);
                    foreach (bool value in ready) w.Write(value);
                });
                foreach (var link in peers) link?.Send(data);
            }

            internal void StartOrReady()
            {
                if (Running || !Online) return;
                if (Guest)
                {
                    if (Slot == 0 || (!Ready && !f.LoadoutFits)) return;
                    bool next = !Ready;
                    if (next) f.Camp.Refresh();
                    server.Send(PacketBytes(Packet.Ready,w => { w.Write(next); LocalPlan().Write(w); }));
                    ready[Slot] = next;
                    return;
                }
                if (!CanStart) return;
                Array.Clear(visitors,0,visitors.Length);
                Running = true;
                round++;
                f.steps = f.shots = 0;
                Array.Clear(heardSteps,0,4);
                Array.Clear(settled,0,4);
                f.DeployLocal();
                for (int i=1;i<4;i++) if (peers[i] != null)
                {
                    CreateActor(i, plans[i]);
                    peers[i].Send(PacketBytes(Packet.Start,w => {
                        w.Write(round); w.Write((byte)f.SelectedTime); plans[i].Write(w);
                        f.grove.WriteLayout(w);
                    }));
                }
                Lobby();
            }

            void Receive(PartyWire.Link link, BinaryReader r)
            {
                var kind = (Packet)r.ReadByte();
                if (kind == Packet.Hall)
                {
                    if (!Running) ReadHall(link,r);
                    return;
                }
                if (!Guest)
                {
                    int i = link.slot;
                    if (kind == Packet.Ready && !Running)
                    {
                        bool requested = r.ReadBoolean();
                        plans[i] = Plan.Read(r);
                        ready[i] = requested && Valid(plans[i]);
                        Lobby();
                    }
                    else if (kind == Packet.Input && Running && r.ReadInt32() == round) ReadOrder(i,r);
                    else if (kind == Packet.Settled && Running && r.ReadInt32() == round &&
                        f.team[i].Run.Phase != ExpeditionPhase.InField) settled[i] = true;
                    return;
                }
                switch (kind)
                {
                    case Packet.Hello:
                        if (r.ReadInt32() != Version) throw new InvalidDataException();
                        Slot = r.ReadInt32();
                        if (Slot < 1 || Slot > 3) throw new InvalidDataException();
                        f.Hall?.AssignSlot(Slot);
                        Connecting = false;
                        Notice = $"Joined as P{Slot+1}";
                        break;
                    case Packet.Lobby:
                        Count = r.ReadInt32();
                        Running = r.ReadBoolean();
                        SetTime(r);
                        Roster = r.ReadString();
                        for (int i=0;i<4;i++) ready[i] = r.ReadBoolean();
                        if (!Running && f.Hall == null) ClearAvatars();
                        break;
                    case Packet.Start:
                        round = r.ReadInt32();
                        SetTime(r);
                        plans[Slot] = Plan.Read(r);
                        if (!Valid(plans[Slot])) throw new InvalidDataException();
                        f.grove.ReadLayout(r);
                        Running = true;
                        f.DeployLocal();
                        Array.Clear(heardSteps,0,4);
                        Array.Clear(heardShots,0,4);
                        Array.Clear(seenCasts,0,4);
                        f.explorer.transform.position += offsets[Slot];
                        seatRevision = 0;
                        resultSent = false;
                        foreach (var creature in f.creatures) creature.BeginReplica();
                        break;
                    case Packet.World:
                        if (Running && r.ReadInt32() == round) ReadWorld(r);
                        break;
                    default: throw new InvalidDataException();
                }
            }

            void SetTime(BinaryReader r)
            {
                var next = (ExpeditionTime)r.ReadByte();
                if (next == TimeOfDay) return;
                TimeOfDay = next;
                if (f.Hall == null) f.lighting.Apply(next);
            }

            internal void Tick()
            {
                if (Connecting && Time.realtimeSinceStartup > deadline)
                {
                    Close("Connection timed out. Check your internet connection and try again.");
                    return;
                }
                if (!Online) return;
                wire.Tick();
                if (wire.Relayed && !CheckRelay()) return;
                AnimateTeam();
                float now = Time.realtimeSinceStartup;
                if (lost || (Guest && Slot == 0 && now > deadline))
                {
                    Close(wire.Relayed ? "Room closed, full or already exploring. Ask the host for a current code." :
                        "Connection closed. Check the host address, room capacity and deployment status.");
                    return;
                }
                if (Running && !Guest) AdvanceHost();
                TickRadio();
                if (!Running && !Connecting) TickHall(now);
                if (now < nextSend) return;
                nextSend = now + (Running ? 0.075f : 0.5f);
                if (Guest)
                {
                    if (Running && f.Run.Phase == ExpeditionPhase.InField) SendOrder(Order.Move,0,0);
                }
                else if (!Running) Lobby();
                else
                {
                    for (int i=1;i<4;i++) if (peers[i] != null)
                        peers[i].Send(PacketBytes(Packet.World,w => { w.Write(round); WriteWorld(w,i); }),true);
                }
            }

            internal void Close(string message = "Room closed.")
            {
                lastNotice = message;
                Dispose();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            }

            public void Dispose()
            {
                ++attempt;
                Connecting = false;
                JoinCode = pendingCode = null;
                DisposeRadio();
                self?.Remove();
                self=null;
                if (wire == null) return;
                wire.Dispose();
                wire = null;
                Running = false;
                Application.runInBackground = previousBackground;
                ClearAvatars();
                for (int i=1;i<4;i++) RemoveActor(i,false);
            }
        }
    }
}
