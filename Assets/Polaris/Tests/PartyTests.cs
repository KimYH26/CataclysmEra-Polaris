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
            field.SetSetupOpen(true);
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
            host.SetSetupOpen(true);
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

        void Ready(int health, FieldGear gear = FieldGear.Carbine, bool dampingCase=false)
        {
            link.Send(Party.PacketBytes(Party.Packet.Ready,w =>
            {
                w.Write(true); w.Write((byte)ExplorerRole.Fighter);
                w.Write(host.rules.packSlots); w.Write(health); w.Write(0); w.Write(0);
                w.Write((byte)gear); w.Write(dampingCase);
            }));
        }

        void Act(Vector3 position,FieldTrial.Order order,int index,bool stowed=false,FieldTrial.PoseFlags pose=0)
        {
            link.Send(Party.PacketBytes(Party.Packet.Input,w =>
            {
                w.Write(round); w.Write(0); w.Write((byte)order); w.Write(index); w.Write(0);
                w.Point(position); w.Write(0f); w.Write(0f);
                w.Write(false); w.Write(false);
                w.Write((byte)(pose | (stowed ? FieldTrial.PoseFlags.Stowed : 0)));
            }));
        }

        [UnityTest]
        public IEnumerator LobbyRadioAssignsSpeakerAndDoesNotEchoOrOpenTheMicrophone()
        {
            var packet=new byte[RadioSignal.Bytes];
            packet[0]=3;
            int replies=0;
            client.Voice=(_,data)=> { Assert.AreEqual(0,data[0]); replies++; };
            client.SendVoice(link,packet);
            yield return Wait(() => host.party.Receiving(slot));
            Assert.IsFalse(host.party.Receiving(3));
            Assert.IsFalse(host.party.Transmitting);
            StringAssert.Contains("P2",host.party.RadioCaption());
            Assert.AreEqual(0,replies);
            host.party.ToggleRadio();
            Assert.IsFalse(host.party.Receiving(slot));
            host.party.TransmitVoice(new float[RadioSignal.Samples]);
            for (int i=0;i<6;i++) { client.Tick(); yield return null; }
            Assert.AreEqual(0,replies);
            host.party.ToggleRadio();
            host.party.TransmitVoice(new float[RadioSignal.Samples]);
            yield return Wait(() => replies==1);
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
        public IEnumerator HostChecksGuestGearAndUsesTheAcceptedPlan()
        {
            Ready(0,(FieldGear)99);
            for (int i=0;i<15;i++) { client.Tick(); yield return null; }
            Assert.IsFalse(host.party.CanStart);
            // The same pack fits with Wisp but exceeds the limit with Nova.
            Ready(32,FieldGear.Nova);
            for (int i=0;i<15;i++) { client.Tick(); yield return null; }
            Assert.IsFalse(host.party.CanStart);
            Ready(32,FieldGear.Wisp);
            yield return Wait(() => host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(() => round > 0);
            Assert.AreEqual(FieldGear.Wisp,host.Team[slot].Weapon.Gear);
            Assert.AreEqual(FieldGear.Carbine,host.Weapon.Gear);
            Assert.AreEqual(4.1f,host.Team[slot].Run.Inventory.MassKg,.0001f);
        }

        [UnityTest]
        public IEnumerator GuestCarbineFiresOnHostUntilRelease()
        {
            Ready(0);
            yield return Wait(() => host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(() => round > 0);
            var guest = host.Team[slot];
            var weapon = guest.Weapon;
            var at = guest.explorer.transform.position;
            Assert.AreEqual(20,weapon.Loaded);
            Act(at,FieldTrial.Order.Equipment,(int)FieldTrial.TriggerOrder.Hold);
            yield return Wait(() => weapon.Loaded <= 17);
            Act(at,FieldTrial.Order.Equipment,(int)FieldTrial.TriggerOrder.Release);
            yield return Wait(() => !weapon.TriggerHeld);
            int remaining = weapon.Loaded;
            yield return new WaitForSeconds(.4f);
            Assert.AreEqual(remaining,weapon.Loaded);
            Assert.AreEqual(20,host.Weapon.Loaded);
        }

        [UnityTest]
        public IEnumerator GuestOutfitMatchesConfirmedChoiceAndReturnsAfterStowing()
        {
            Ready(0,FieldGear.Nova);
            yield return Wait(() => host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(() => round > 0 && host.transform.Find("Polaris P2/Torso/Carried outfit"));
            var outfit = host.transform.Find("Polaris P2/Torso/Carried outfit");
            var prop = outfit.Find("Team gear");
            Assert.IsTrue(outfit.Find("Explorer arms").gameObject.activeInHierarchy);
            Assert.IsFalse(prop.GetComponent<MeshRenderer>().enabled);
            var mesh = prop.Find("Field model").GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual("Nova",mesh.name);
            Assert.IsNull(outfit.GetComponentInChildren<FieldCarbine>());
            Assert.IsNull(host.Team[slot].Weapon.transform.Find("Shell/Explorer arms"));
            var position = host.Team[slot].explorer.transform.position;
            Act(position,FieldTrial.Order.Move,0,stowed:true);
            yield return Wait(() => !outfit.gameObject.activeSelf);
            Assert.IsTrue(outfit.parent.Find("Shoulder").gameObject.activeSelf);
            Act(position,FieldTrial.Order.Move,0);
            yield return Wait(() => outfit.gameObject.activeSelf);
            Assert.IsFalse(outfit.parent.Find("Shoulder").gameObject.activeSelf);
            Assert.AreSame(mesh,prop.Find("Field model").GetComponent<MeshFilter>().sharedMesh);
        }

        [UnityTest]
        public IEnumerator VisitorsAppearLeaveAndCanThenDeploy()
        {
            host.SetSetupOpen(false);
            link.Send(Party.PacketBytes(Party.Packet.Hall,w=>{
                w.Write(true); w.Write(7f); w.Write(0f); w.Write(3f);
                w.Write(45f); w.Write((byte)ExplorerRole.Mage);
                w.Write((byte)FieldGear.Wisp); new FieldTrial.TeamMotion(0,0,0).Write(w); w.Write(0f);
            }));
            yield return Wait(()=>host.party.Mate(slot,out _));
            Assert.IsTrue(host.party.Mate(slot,out var position));
            Assert.AreEqual(PracticeHall.Origin+new Vector3(7,0,3),position);
            link.Send(Party.PacketBytes(Party.Packet.Hall,w=>w.Write(false)));
            yield return Wait(()=>!host.party.Mate(slot,out _));
            host.SetSetupOpen(true);
            Ready(0);
            yield return Wait(()=>host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(()=>round>0);
            Assert.AreEqual(ExpeditionPhase.InField,host.Run.Phase);
        }

        [UnityTest]
        public IEnumerator OneBurstThrowsBothNearbyPlayersAndRejectsOldMovement()
        {
            Ready(0,dampingCase:true);
            yield return Wait(() => host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(() => round>0);
            var guest=host.Team[slot];
            var shelf=host.grove.shelves[0];
            var exposed=host.Pickups[0].Sample;
            var protectedSample=host.Pickups[1].Sample;
            Assert.IsTrue(host.Run.Collect(exposed));
            Assert.IsTrue(guest.Run.Collect(protectedSample));
            host.Pickups[0].Stow();
            host.Pickups[1].Stow();
            protectedSample.Damage(7);
            var front=shelf.Point-Vector3.up*.55f;
            var nearby=front+shelf.root.forward*2.12f+shelf.root.right*.38f;
            Act(nearby,FieldTrial.Order.Move,0);
            yield return Wait(() => Vector3.Distance(guest.explorer.transform.position,nearby)<.05f);
            Assert.IsFalse(guest.Falling);
            var body=host.explorer.GetComponent<CharacterController>();
            body.enabled=false;
            body.transform.position=front+shelf.root.forward*1.25f-shelf.root.right*.28f;
            body.enabled=true;
            Physics.SyncTransforms();
            host.grove.Check(host.Team);
            Assert.IsTrue(host.Falling && guest.Falling);
            Assert.AreEqual(80,exposed.Integrity);
            Assert.AreEqual(93,protectedSample.Integrity);
            Assert.AreEqual(guest.Run.MaxHealth,guest.Run.Health);
            guest.Run.ApplyDamage(5);
            Assert.Less(protectedSample.Integrity,93);
            Assert.AreEqual(1UL,host.grove.Spent);
            yield return Wait(() => !guest.Falling && !host.Falling);
            var landed=guest.explorer.transform.position;
            Act(host.insertion.position,FieldTrial.Order.Move,0);
            for (int i=0;i<10;i++) { client.Tick(); yield return null; }
            Assert.AreEqual(landed,guest.explorer.transform.position);
            Assert.IsFalse(guest.explorer.GetComponent<CharacterController>().enabled);
            Assert.IsTrue(body.enabled);
        }

        [UnityTest]
        public IEnumerator RemoteJumpLandsAndSuccessfulGesturesPlayOnlyOnce()
        {
            Ready(1);
            yield return Wait(() => host.party.CanStart);
            host.RequestDeployment();
            yield return Wait(() => round>0 && host.transform.Find("Polaris P2/Torso"));
            var actor=host.Team[slot];
            var root=host.transform.Find("Polaris P2");
            var knee=root.Find("Hip/Knee");
            var outfit=root.Find("Torso/Carried outfit");
            var bottle=root.Find("Torso").GetComponentsInChildren<Transform>(true);
            var tonic=Array.Find(bottle,t => t.name=="Tonic");
            var pos=actor.explorer.transform.position;
            Act(pos+Vector3.up,FieldTrial.Order.Move,0,pose:FieldTrial.PoseFlags.Airborne);
            yield return Wait(() => Quaternion.Angle(knee.localRotation,Quaternion.identity)>40);
            Act(pos,FieldTrial.Order.Move,0);
            yield return Wait(() => Quaternion.Angle(knee.localRotation,Quaternion.identity)<3);
            Assert.IsFalse(tonic.gameObject.activeInHierarchy);
            Assert.IsFalse(actor.UseHealthTonic());
            Assert.AreEqual(0,actor.CurrentMotion.gesture);
            actor.ApplyExplorerDamage(20,"Test");
            Act(pos,FieldTrial.Order.DrinkHealth,0);
            yield return Wait(() => tonic.gameObject.activeInHierarchy);
            Assert.IsFalse(outfit.gameObject.activeSelf);
            yield return Wait(() => outfit.gameObject.activeSelf);
            Assert.IsFalse(tonic.gameObject.activeInHierarchy);
            // Continuing to receive the same snapshot must not restart the gesture.
            for (int i=0;i<8;i++) { yield return null; Assert.IsTrue(outfit.gameObject.activeSelf); }
        }

        [Test]
        public void MotionSnapshotKeepsPoseProgressAndDistinctRepeatedGestures()
        {
            host.Signal(FieldTrial.Gesture.Cast);
            var first=host.CurrentMotion.gesture;
            host.Signal(FieldTrial.Gesture.Cast);
            var second=host.CurrentMotion.gesture;
            Assert.AreNotEqual(first,second);
            var flags=FieldTrial.PoseFlags.Focus | FieldTrial.PoseFlags.Sprint;
            using var stream=new System.IO.MemoryStream();
            using var writer=new System.IO.BinaryWriter(stream);
            new FieldTrial.TeamMotion(flags,127,second).Write(writer);
            Assert.AreEqual(3,stream.Length);
            stream.Position=0;
            using var reader=new System.IO.BinaryReader(stream);
            var copy=FieldTrial.TeamMotion.Read(reader);
            Assert.AreEqual(flags,copy.flags);
            Assert.AreEqual(127,copy.progress);
            Assert.AreEqual(second,copy.gesture);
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
            yield return Wait(() => !host.transform.Find("Polaris P2/Torso/Carried outfit").gameObject.activeSelf);
            Assert.IsTrue(host.Pickups[0].Available);
            Assert.IsFalse(guest.Run.CarriesSample);
            Assert.AreNotEqual(truck.SeatOf(host.explorer),truck.SeatOf(guest.explorer));
            client.Dispose(); client = null;
            yield return Wait(() => truck.Occupancy == 1);
            Assert.IsTrue(host.Aboard);
        }
    }
}
