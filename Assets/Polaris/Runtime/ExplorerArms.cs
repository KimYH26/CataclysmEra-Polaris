using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Polaris
{
    // Both perspectives use the same glove artwork. Bake the outfit only when
    // its pose or team colour changes, then animate the whole group by transform.
    internal sealed class ExplorerArms
    {
        readonly MeshFilter filter;
        readonly Material fabric;
        Mesh mesh;
        FieldGear? current;
        Color stripe;

        internal ExplorerArms(Transform parent)
        {
            var obj = new GameObject("Explorer arms",typeof(MeshFilter),typeof(MeshRenderer));
            obj.layer = parent.gameObject.layer;
            obj.transform.SetParent(parent,false);
            filter = obj.GetComponent<MeshFilter>();
            fabric = new Material(Resources.Load<Shader>("PolarisFieldModel"));
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = fabric;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Dress(FieldGear gear, Color team, Transform carried = null)
        {
            if (current == gear && stripe == team) return;
            current = gear;
            stripe = team;
            var art = new Tailor();
            var pose = carried ? Matrix4x4.TRS(carried.localPosition,carried.localRotation,Vector3.one)
                               : Matrix4x4.identity;
            art.Arm(-1,gear,team,pose,carried != null);
            art.Arm(1,gear,team,pose,carried != null);
            if (mesh) Object.Destroy(mesh);
            filter.sharedMesh = mesh = art.Finish();
        }

        internal void Dispose()
        {
            if (mesh) Object.Destroy(mesh);
            Object.Destroy(fabric);
        }

        sealed class Tailor
        {
            readonly List<Vector3> vertices = new();
            readonly List<Color32> colors = new();
            readonly List<int> triangles = new();
            readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            static readonly Color Coat = new(.34f,.45f,.39f), Seam = new(.19f,.28f,.26f),
                Leather = new(.15f,.21f,.25f), Pad = new(.34f,.42f,.47f), Edge = new(.47f,.54f,.56f);

            internal Mesh Finish()
            {
                var mesh = new Mesh { name = "Expedition sleeves and gloves" };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles,0);
                return mesh;
            }

            void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color tint)
            {
                var normal = Vector3.Cross(b-a,c-a).normalized;
                tint *= .82f + .31f*normal.y - .12f*normal.x - .09f*normal.z;
                tint.a = 1;
                Color32 color = linear ? tint.linear : tint;
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                for (int i=0;i<4;i++) colors.Add(color);
                triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
                triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
            }

            // Octagonal fabric sections with flat shading and closed ends.
            void Section(Vector3 a,Vector3 b,float start,float end,Color color,float depth=1)
            {
                Vector3 axis = (b-a).normalized;
                Vector3 u = Vector3.Cross(Mathf.Abs(axis.y)>.96f ? Vector3.forward : Vector3.up,axis).normalized;
                Vector3 v = Vector3.Cross(axis,u)*depth;
                Vector3 Ring(int i)
                {
                    float angle = (i+.5f)*Mathf.PI/4;
                    return u*Mathf.Cos(angle)+v*Mathf.Sin(angle);
                }
                for (int i=0;i<8;i++)
                {
                    Vector3 p = Ring(i), q = Ring(i+1);
                    Face(a+p*start,a+q*start,b+q*end,b+p*end,color);
                    if ((i&1)==0)
                    {
                        var r = Ring(i+2);
                        Face(a,a+r*start,a+q*start,a+p*start,color);
                        Face(b,b+p*end,b+q*end,b+r*end,color);
                    }
                }
            }

            internal void Arm(int side,FieldGear gear,Color team,Matrix4x4 pose,bool remote)
            {
                bool left = side<0;
                float z = gear switch {
                    FieldGear.Wisp => left ? .32f : .215f,
                    FieldGear.Nova => left ? .42f : .16f,
                    _ => left ? .345f : .105f
                };
                Vector3 center = new(left ? -.037f : .023f,left ? -.059f : -.091f,z);
                Vector3 Hand(float x,float y,float dz) =>
                    pose.MultiplyPoint3x4(center + new Vector3(x*side,y,dz));
                Vector3 wrist = Hand(.036f,-.064f,-.081f);
                Vector3 elbow = remote ? new Vector3(side*.325f,-.225f,.055f) :
                    new Vector3(left ? -.59f : .36f,-.39f,-.14f);
                var cloth = remote ? new Color(.25f,.39f,.42f) : Coat;
                if (remote)
                {
                    var shoulder = new Vector3(side*.264f,.052f,-.10f);
                    Section(shoulder+new Vector3(-side*.035f,.056f,0),shoulder,.058f,.102f,cloth);
                    Section(shoulder,elbow,.102f,.084f,cloth);
                    Section(Vector3.Lerp(shoulder,elbow,.22f),Vector3.Lerp(shoulder,elbow,.41f),.101f,.098f,team);
                }
                Vector3 Sleeve(float t) => Vector3.LerpUnclamped(elbow,wrist,t);
                Section(Sleeve(-.08f),Sleeve(.78f),.108f,.076f,cloth);
                Section(Sleeve(.58f),Sleeve(.66f),.087f,.081f,cloth*1.09f);
                Section(Sleeve(.72f),Sleeve(.87f),.08f,.074f,Seam);
                Section(Sleeve(.78f),Sleeve(.82f),.081f,.079f,team);
                Section(Sleeve(.86f),Sleeve(1.03f),.074f,.049f,Leather);
                Section(Sleeve(.88f),Sleeve(.94f),.076f,.071f,Pad);
                Section(wrist,Hand(.006f,-.012f,.019f),.059f,.061f,Leather);
                Section(Hand(.037f,-.038f,-.072f),Hand(.037f,-.013f,-.057f),.035f,.036f,Seam,.63f);
                Section(Hand(.016f,-.01f,-.042f),Hand(.006f,-.006f,.041f),.059f,.052f,Leather);
                Section(Hand(.053f,.002f,-.035f),Hand(.052f,.005f,.027f),.021f,.024f,Pad,1.55f);
                for (int i=0;i<4;i++)
                {
                    float dz = -.03f+i*.022f;
                    float h = .031f + (i==1 || i==2 ? .012f : 0);
                    Section(Hand(.042f,-.022f,dz),Hand(.043f,h,dz),.015f,.014f,Pad,.76f);
                    Section(Hand(.043f,h-.004f,dz),Hand(.004f,h+.014f,dz),.014f,.011f,Leather,.86f);
                    Section(Hand(.044f,h-.012f,dz),Hand(.044f,h-.002f,dz),.015f,.014f,Edge,.72f);
                }
                Section(Hand(.028f,-.004f,-.054f),Hand(.027f,.042f,-.045f),.024f,.019f,Pad*.78f);
                Section(Hand(.027f,.042f,-.045f),Hand(.005f,.067f,-.012f),.019f,.014f,Pad);
                Section(Hand(.030f,.025f,-.048f),Hand(.028f,.031f,-.047f),.021f,.021f,Leather);
                Section(Hand(.012f,.060f,-.023f),Hand(.004f,.068f,-.010f),.016f,.013f,Leather);
            }
        }
    }
}
