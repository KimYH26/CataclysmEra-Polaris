using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Polaris.Tests
{
    public sealed class SporeTests : IsolatedCampTests
    {
        FieldTrial field;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            field=Object.FindAnyObjectByType<FieldTrial>();
            field.Deploy();
            yield return null;
        }

        static Vector3 Front(SporeGrove.Shelf shelf) =>
            shelf.Point+shelf.root.forward*1.28f-Vector3.up*.48f;

        void Place(Vector3 position)
        {
            var body=field.explorer.GetComponent<CharacterController>();
            body.enabled=false;
            body.transform.position=position;
            body.enabled=true;
            Physics.SyncTransforms();
        }

        [Test]
        public void ShelvesAvoidCampAndCannotTriggerFromBehindTheTree()
        {
            Assert.AreEqual(48,field.grove.shelves.Count);
            foreach (var shelf in field.grove.shelves)
            {
                Assert.GreaterOrEqual(Vector3.Distance(shelf.Point,field.insertion.position),12);
                Assert.IsTrue(shelf.Near(Front(shelf),1.85f));
                Assert.IsFalse(shelf.Near(Front(shelf)-shelf.root.forward*2.7f,1.85f));
            }
            Assert.AreEqual(0UL,field.grove.Spent);
        }

        [UnityTest]
        public IEnumerator LaunchPausesLandsRestoresCameraAndOnlyFiresOnce()
        {
            int index=field.grove.shelves.FindIndex(s=>!Physics.SphereCast(s.Point+s.root.forward,
                .5f,s.root.forward,out _,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore));
            Assert.GreaterOrEqual(index,0);
            var shelf=field.grove.shelves[index];
            var start=Front(shelf);
            var eye=field.explorer.View.transform.localPosition;
            field.explorer.PlaceAt(field.sampleCanister.transform);
            field.Interact();
            var sample=field.Run.Inventory.Items[0];
            var fragile=new FieldSample("fragile","Fragile",0,50);
            fragile.Damage(95);
            var dropped=new FieldSample("dropped","Dropped",0,50);
            Assert.IsTrue(field.Run.Collect(dropped));
            Assert.IsTrue(field.Run.Drop(dropped));
            Assert.IsTrue(field.Run.Collect(fragile));
            float health=field.Run.Health;
            Assert.IsTrue(field.Camp.TryCredit(field.rules.dampingCaseCost));
            Assert.IsFalse(field.TryBuyDampingCase());
            Place(start);
            field.SetInventoryOpen(true,false);
            field.grove.Check(field.Team);
            Assert.IsTrue(field.Falling);
            Assert.AreEqual(health,field.Run.Health);
            Assert.AreEqual(80,sample.Integrity);
            Assert.AreEqual(0,fragile.Integrity);
            Assert.AreEqual(100,dropped.Integrity);
            Assert.IsFalse(field.InventoryOpen);
            Assert.IsFalse(field.Weapon.Equipped);
            Assert.AreEqual(1UL<<index,field.grove.Spent);
            field.SetPaused(true);
            var frozen=field.explorer.transform.position;
            yield return new WaitForSeconds(.12f);
            Assert.AreEqual(frozen,field.explorer.transform.position);
            field.SetPaused(false);
            bool rising=false;
            float end=Time.time+10,highest=start.y;
            while (field.Falling && Time.time<end)
            {
                rising|=field.Rising;
                highest=Mathf.Max(highest,field.explorer.transform.position.y);
                yield return null;
            }
            Assert.IsFalse(field.Falling);
            Assert.IsTrue(rising);
            Assert.Greater(highest,start.y+1);
            Assert.Greater(Vector3.Distance(start,field.explorer.transform.position),5);
            Assert.IsTrue(field.explorer.GetComponent<CharacterController>().enabled);
            Assert.IsTrue(field.Weapon.Equipped);
            Assert.AreEqual(eye,field.explorer.View.transform.localPosition);
            Place(start);
            field.grove.Check(field.Team);
            Assert.IsFalse(field.Falling);
            Assert.AreEqual(health,field.Run.Health);
            Assert.AreEqual(80,sample.Integrity);
            long before=field.Camp.Total.Value;
            VehicleTests.ReturnToCamp(field);
            Assert.AreEqual(before+sample.Value,field.Camp.Total);
            field.Deploy();
            Assert.AreEqual(0UL,field.grove.Spent);
            Assert.AreEqual(Vector3.one,shelf.root.localScale);
        }

        [UnityTest]
        public IEnumerator LossDuringFlightCleansUpTheBody()
        {
            Place(Front(field.grove.shelves[0]));
            field.grove.Check(field.Team);
            yield return null;
            Assert.IsTrue(field.Falling);
            field.ApplyExplorerDamage(999,"Test");
            yield return null;
            Assert.IsFalse(field.Falling);
            Assert.IsFalse(field.transform.Find("Airborne explorer physics"));
            field.Deploy();
            Assert.IsTrue(field.Weapon.Equipped);
            Assert.IsTrue(field.explorer.GetComponent<CharacterController>().enabled);
        }
    }
}
