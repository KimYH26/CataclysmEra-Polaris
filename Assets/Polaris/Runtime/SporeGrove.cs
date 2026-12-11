using System.Collections.Generic;
using UnityEngine;

namespace Polaris
{
    // The host sends the layout once at deployment. Subsequent updates need
    // only the spent bit mask, including when several shelves burst together.
    internal sealed class SporeGrove
    {
        internal sealed class Shelf
        {
            internal Transform root;
            internal Vector3 Point => root.position;
            internal bool Near(Vector3 feet,float radius)
            {
                var d=feet+Vector3.up*.55f-Point;
                return d.sqrMagnitude<=radius*radius && Vector3.Dot(d,root.forward)>-.32f;
            }
        }

        internal readonly List<Shelf> shelves=new();
        internal ulong Spent { get; private set; }
        readonly Transform parent;
        readonly Material material;
        readonly Mesh caps,cloud;
        readonly AudioClip pop;
        readonly List<(Transform root,float start)> bursts=new();

        internal SporeGrove(FieldTrial field)
        {
            parent=new GameObject("Spore shelves").transform;
            parent.SetParent(field.transform,false);
            material=new Material(Resources.Load<Shader>("PolarisFieldModel"));
            caps=SporeArt.Caps();
            cloud=SporeArt.Cloud();
            pop=SporeArt.Pop();
            var forest=field.sampleCanister.transform.parent.Find("Basin forest");
            if (!forest) return;
            var ground=forest.parent.Find("Survey terrain").GetComponent<Collider>();
            var trees=new List<CapsuleCollider>();
            foreach (var tree in forest.GetComponentsInChildren<CapsuleCollider>())
                if (tree.height>15) trees.Add(tree);
            var random=new System.Random(7319);
            for (int i=trees.Count-1;i>0;i--)
            {
                int j=random.Next(i+1);
                (trees[i],trees[j])=(trees[j],trees[i]);
            }
            // Reserve a couple of sites near the first clearing, then spread out.
            for (int pass=0;pass<2;pass++)
            foreach (var tree in trees)
            {
                if (shelves.Count>=(pass==0 ? 2 : 48)) break;
                var trunk=tree.transform;
                var facing=Quaternion.Euler(0,random.Next(360),0);
                var direction=facing*Vector3.forward;
                var p=trunk.position+Vector3.up*.68f+direction*(.79f*trunk.lossyScale.x);
                float start=Vector3.Distance(p,field.insertion.position);
                if (start<12 || (pass==0 && start>24) || Mathf.Abs(p.x)>74 || Mathf.Abs(p.z-3)>90) continue;
                if (shelves.Exists(s=>(s.Point-p).sqrMagnitude<225)) continue;
                if (System.Array.Exists(field.transports,t=>Vector3.Distance(p,t.entry.position)<12)) continue;
                if (System.Array.Exists(field.surveySites,t=>Vector3.Distance(p,t.position)<5)) continue;
                if (System.Array.Exists(field.rules.additionalSamples,s=>Vector3.Distance(p,s.position)<5)) continue;
                // Avoid shelves buried in uphill banks or perched over a drop.
                if (!ground.Raycast(new Ray(p+direction*2.6f+Vector3.up*5,Vector3.down),out var floor,10)
                    || Mathf.Abs(floor.point.y-trunk.position.y)>.36f) continue;
                var root=Model("Puff shelf",caps);
                root.SetPositionAndRotation(p,facing);
                shelves.Add(new Shelf {root=root});
            }
        }

        internal void WriteLayout(System.IO.BinaryWriter w)
        {
            w.Write((byte)shelves.Count);
            foreach (var s in shelves) { w.Point(s.Point); w.Write(s.root.eulerAngles.y); }
        }

        internal void ReadLayout(System.IO.BinaryReader r)
        {
            if (r.ReadByte()!=shelves.Count) throw new System.IO.InvalidDataException();
            foreach (var s in shelves)
                s.root.SetPositionAndRotation(r.Point(),Quaternion.Euler(0,r.Number(),0));
        }

        Transform Model(string name,Mesh mesh)
        {
            var obj=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(parent,false);
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return obj.transform;
        }

        internal void Reset()
        {
            Spent=0;
            foreach (var s in shelves) s.root.localScale=Vector3.one;
            foreach (var b in bursts) Object.Destroy(b.root.gameObject);
            bursts.Clear();
        }

        internal void Check(FieldTrial[] team)
        {
            for (int i=0;i<shelves.Count;i++)
            {
                ulong bit=1UL<<i;
                if ((Spent & bit)!=0) continue;
                var s=shelves[i];
                foreach (var a in team)
                {
                    if (!a || !a.OnFoot || !s.Near(a.explorer.transform.position,1.85f)) continue;
                    Mirror(Spent|bit);
                    foreach (var other in team)
                        if (other && other.OnFoot && s.Near(other.explorer.transform.position,2.65f))
                            other.Launch(s.Point,s.root.forward);
                    break;
                }
            }
        }

        internal void Mirror(ulong mask)
        {
            ulong changed=mask & ~Spent;
            if (changed==0) return;
            Spent|=changed;
            for (int i=0;i<shelves.Count;i++)
            {
                if ((changed & (1UL<<i))==0) continue;
                var s=shelves[i];
                s.root.localScale=new(.76f,.14f,.46f);
                var puff=Model("Spore burst",cloud);
                puff.position=s.Point;
                puff.localScale=Vector3.one*.1f;
                var sound=puff.gameObject.AddComponent<AudioSource>();
                sound.spatialBlend=1; sound.minDistance=3; sound.maxDistance=32;
                sound.rolloffMode=AudioRolloffMode.Linear;
                sound.PlayOneShot(pop,.72f*GameOptions.EffectsGain);
                bursts.Add((puff,Time.time));
            }
        }

        internal void Animate()
        {
            for (int i=bursts.Count-1;i>=0;i--)
            {
                var b=bursts[i];
                float t=(Time.time-b.start)/.85f;
                if (t>=1) { Object.Destroy(b.root.gameObject); bursts.RemoveAt(i); continue; }
                b.root.localScale=Vector3.one*(.15f+2.2f*(1-(1-t)*(1-t)));
                b.root.position+=Vector3.up*(Time.deltaTime*1.05f);
                b.root.Rotate(0,26*Time.deltaTime,0);
            }
        }

        internal void Dispose()
        {
            if (parent) Object.Destroy(parent.gameObject);
            Object.Destroy(material); Object.Destroy(caps); Object.Destroy(cloud); Object.Destroy(pop);
        }
    }
}
