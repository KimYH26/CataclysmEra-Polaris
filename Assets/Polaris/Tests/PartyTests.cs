using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Party = Polaris.FieldTrial.Party;

namespace Polaris.Tests
{
    public sealed class InternetRoomTests : IsolatedCampTests
    {
        [Test]
        public void CodesAcceptPastedTextAndRejectNetworkAddresses()
        {
            Assert.AreEqual("AB12CD", Party.NormalizeCode("  ab-12 cd\r\n"));
            Assert.IsNull(Party.NormalizeCode("127.0.0.1"));
            Assert.IsNull(Party.NormalizeCode("  "));
            Assert.IsNull(Party.NormalizeCode(null));
            Assert.IsNull(Party.NormalizeCode(new string('A', 17)));
        }

        [UnityTest]
        public IEnumerator InternetIsDefaultAndInvalidCodesLeaveSoloAndLanUsable()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            var field = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
            var ui = field.display.GetComponent<UIDocument>().rootVisualElement;
            var input = ui.Q<TextField>("host-address");
            void Click(string name)
            {
                using var e = NavigationSubmitEvent.GetPooled();
                e.target = ui.Q<Button>(name);
                ui.Q<Button>(name).SendEvent(e);
            }
            Assert.IsTrue(ui.Q<Button>("internet-mode").ClassListContains("selected"));
            input.value = "bad!";
            Click("join-room");
            yield return null;
            Assert.IsFalse(field.party.Connecting || field.party.Online);
            StringAssert.Contains("code", field.party.Notice);
            Assert.IsNull(field.party.JoinCode);
            Click("lan-mode");
            Assert.IsEmpty(field.party.Notice);
            Assert.AreEqual("127.0.0.1", input.value);
            input.value = "192.168.1.2";
            Click("internet-mode");
            Assert.AreEqual("bad!", input.value);
            Click("lan-mode");
            Assert.AreEqual("192.168.1.2", input.value);
            field.Deploy();
            Assert.AreEqual(ExpeditionPhase.InField, field.Run.Phase);
        }
    }

    public sealed class PartyTests : IsolatedCampTests
    {
        FieldTrial host;
        PartyWire client;
        PartyWire.Link link;
        int round, slot;

        [UnitySetUp]
        public IEnumerator Connect()
        {
            round = slot = 0;
            link = null;
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            host = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
            host.party.Open(true, "", loopbackOnly:true);
            Assert.IsTrue(host.party.Online,host.party.Notice);
            client = new PartyWire(false,"127.0.0.1");
            client.Joined = peer => link = peer;
            client.Received = (_,r) =>
            {
                var type = (Party.Packet)r.ReadByte();
                if (type == Party.Packet.Hello) { r.ReadInt32(); slot = r.ReadInt32(); }
                if (type == Party.Packet.Start) round = r.ReadInt32();
            };
            yield return Wait(() => slot == 1);
        }

        [TearDown]
        public void Disconnect()
        {
            client?.Dispose();
            client = null;
            if (host) host.party.Dispose();
        }

        IEnumerator Wait(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var end = Time.realtimeSinceStartup + 10;
            while (!condition() && Time.realtimeSinceStartup < end)
            {
                client?.Tick();
                yield return null;
            }
            Assert.IsTrue(condition(), $"Room timed out at line {line} (slot {slot}, round {round}, players {host.party.Count}).");
        }

        void Ready(int health)
        {
            link.Send(Party.PacketBytes(Party.Packet.Ready,w =>
            {
                w.Write(true); w.Write((byte)ExplorerRole.Fighter);
                w.Write(host.rules.packSlots); w.Write(health); w.Write(0); w.Write(0);
            }));
        }

        void Act(Vector3 position,FieldTrial.Order order,int index)
        {
            link.Send(Party.PacketBytes(Party.Packet.Input,w =>
            {
                w.Write(round); w.Write(0); w.Write((byte)order); w.Write(index); w.Write(0);
                w.Point(position); w.Write(0f); w.Write(0f);
                w.Write(false); w.Write(false); w.Write(true);
            }));
        }

        [UnityTest]
        public IEnumerator HostResolvesDuplicateClaimAndReleasesDisconnectedPack()
        {
            Assert.IsFalse(host.party.CanStart);
            Ready(1);
            yield return Wait(() => host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(() => round > 0);
            var guest = host.Team[slot];
            var position = new Vector3(0,0.1f,-2.8f);
            host.explorer.transform.position = position;
            Physics.SyncTransforms();
            Act(position,FieldTrial.Order.Interact,0);
            host.Interact();
            yield return Wait(() => Vector3.Distance(guest.explorer.transform.position,position)<0.2f);
            Assert.IsTrue(host.Run.CarriesSample);
            Assert.IsFalse(guest.Run.CarriesSample);
            host.ApplyExplorerDamage(15,"Test");
            host.SetInventoryOpen(true,false);
            Assert.IsTrue(host.Drop(host.Run.Inventory.Items[0]));
            Act(host.Pickups[0].Position,FieldTrial.Order.Interact,0);
            yield return Wait(() => guest.Run.CarriesSample);
            Assert.AreEqual(85,guest.Run.Inventory.Items[0].Integrity);
            client.Dispose(); client = null;
            yield return Wait(() => host.party.Count == 1);
            Assert.IsTrue(host.Pickups[0].Available);
            Assert.AreEqual(85,host.Pickups[0].Sample.Integrity);
        }

        [UnityTest]
        public IEnumerator HostRejectsOverweightPlanAndOutOfReachClaimAndKeepsSeatsDistinct()
        {
            Ready(10000);
            for (int i=0;i<15;i++) { client.Tick(); yield return null; }
            Assert.IsFalse(host.party.CanStart);
            Ready(0);
            yield return Wait(() => host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(() => round > 0);
            var guest = host.Team[slot];
            Act(host.insertion.position,FieldTrial.Order.Interact,0);
            var truck = host.transports[0];
            host.explorer.PlaceAt(truck.entry);
            host.Interact();
            Act(truck.entry.position,FieldTrial.Order.Interact,-1);
            yield return Wait(() => truck.Occupancy == 2);
            Assert.IsTrue(host.Pickups[0].Available);
            Assert.IsFalse(guest.Run.CarriesSample);
            Assert.AreNotEqual(truck.SeatOf(host.explorer),truck.SeatOf(guest.explorer));
            client.Dispose(); client = null;
            yield return Wait(() => truck.Occupancy == 1);
            Assert.IsTrue(host.Aboard);
        }
    }
}
