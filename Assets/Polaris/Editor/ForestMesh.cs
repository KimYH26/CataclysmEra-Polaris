using System;
using System.Collections.Generic;
using UnityEngine;

namespace Polaris.Editor
{
    // One shared palette allows the canopy, bark and undergrowth to use the same instanced material.
    internal sealed class ForestMesh
    {
        internal static readonly string[] Palette = {
            "382E29","514037","70553F","967859", // bark
            "153D36","205347","306847","467D50","649354", // mature needles
            "244D3B","386842","588443","83A94F","A7BA59", // young growth
            "425F33","6C8A39","9BAE4F","CAB65F","9C652E","C88139"
        };
        readonly System.Random random;
        readonly List<Vector3> vertices = new();
        readonly List<Vector2> uv = new();
        readonly List<int> triangles = new();
        static readonly Vector3 Up = Vector3.up;
        public ForestMesh(int seed) => random = new System.Random(seed);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        static Vector3 Radial(float a) => new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));

        void Face(Vector3 a, Vector3 b, Vector3 c, int shade)
        {
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            var color = new Vector2((shade + 0.5f) / Palette.Length, 0.5f);
            for (int i = 0; i < 3; i++) { triangles.Add(start + i); uv.Add(color); }
        }

        void Wood(Vector3 a, Vector3 b, float lower, float upper, int sides = 6)
        {
            var axis = (b - a).normalized;
            var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.95f ? Vector3.forward : Up).normalized;
            var v = Vector3.Cross(axis, u);
            Vector3 Rim(int i)
            {
                float angle = i * Mathf.PI * 2 / sides;
                return Mathf.Cos(angle) * u + Mathf.Sin(angle) * v;
            }
            for (int i = 0; i < sides; i++)
            {
                var p = Rim(i);
                var q = Rim(i + 1);
                int shade = random.Next(0, 3);
                Face(a + lower*p, a + lower*q, b + upper*q, shade);
                Face(a + lower*p, b + upper*q, b + upper*p, shade);
            }
        }

        // Closed, irregular sprays have a shaded underside when seen from the forest floor.
        void Spray(Vector3 center, float angle, float length, float width, float height, int shade, int sides = 7)
        {
            var along = Radial(angle);
            var across = Radial(angle + Mathf.PI * 0.5f);
            var peak = center - along * length * 0.16f + Up * height;
            var basePoint = center - Up * height * 0.33f;
            var rim = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                float x = Mathf.Cos(a) * Range(0.82f, 1.18f);
                rim[i] = center + along * (length*x) + across * (width*Mathf.Sin(a)*Range(0.8f,1.2f))
                    + Up * (height * (Range(-0.16f,0.13f) - x*0.18f));
            }
            for (int i = 0; i < sides; i++)
            {
                var a = rim[i]; var b = rim[(i+1)%sides];
                Face(peak,b,a,shade + random.Next(0,2));
                Face(basePoint,a,b,shade-1 + (i%3==0 ? 1 : 0));
            }
        }

        public Mesh Pine(bool young)
        {
            // Local units are metres. Instance scale varies the height and crown spread independently.
            float height = young ? 5f : 23f;
            float trunk = young ? 0.16f : 0.61f;
            float spread = young ? 1.55f : 4.85f;
            var lean = Radial(Range(0,6.28f)) * (young ? 0.28f : 1.15f);
            Vector3 Stem(float t) => Up * (height*t) + lean * (t*t);
            Wood(Stem(-0.06f), Stem(0.045f), trunk*1.65f, trunk, 9);
            Wood(Stem(0.045f), Stem(0.49f), trunk, trunk*0.67f, 9);
            Wood(Stem(0.49f), Stem(0.97f), trunk*0.67f, 0.04f, 9);
            if (!young)
            {
                for (int i=0;i<6;i++)
                    Wood(Stem(0.036f), Radial(i*2.4f)*Range(1.1f,1.85f)-Up*0.43f,0.36f,0.09f);
                for (int i=0;i<9;i++)
                {
                    float t = Range(0.13f,0.45f);
                    var tip = Stem(t) + Radial(i*2.4f)*Range(0.65f,2.2f) + Up*Range(-0.65f,0.6f);
                    Wood(Stem(t),tip,0.17f,0.035f,5);
                    if (i%3==0) Spray(tip,i*2.4f,1.45f,0.96f,0.74f,5);
                }
            }
            int tiers = young ? 4 : 6;
            float bottom = young ? Range(0.14f,0.24f) : Range(0.38f,0.52f);
            for (int i=0;i<tiers;i++)
            {
                float k = i/(float)tiers;
                float t = Mathf.Lerp(bottom,0.96f,k);
                int count = young ? 5 : 7;
                int shade = (young ? 10 : 5) + (int)(k*2.7f);
                for (int j=0;j<count;j++)
                {
                    float angle = j*2*Mathf.PI/count + i*2.4f + Range(-0.18f,0.18f);
                    var dir = Radial(angle);
                    float reach = spread * (1f-k*0.72f) * Range(0.78f,1.18f);
                    var root = Stem(t);
                    var center = root + dir*reach*0.49f + Up*Range(-0.027f,0.017f)*height;
                    Wood(root,center,0.23f*trunk,0.06f*trunk,4);
                    Spray(center,angle,reach*0.54f,reach*0.34f,height*(young?0.14f:0.075f),shade);
                    // Split the branch tips so there are slivers of daylight between boughs.
                    for (int side=-1;side<=1;side++)
                    {
                        var outer = center + dir*reach*(side==0?0.42f:0.26f)
                            + Radial(angle+1.57f)*side*reach*0.23f - Up*height*Range(0.008f,0.035f);
                        Spray(outer,angle+side*0.6f,reach*Range(0.29f,0.43f),reach*0.17f,
                            height*(young?0.085f:0.043f),shade,5);
                    }
                }
            }
            Spray(Stem(0.9f),0,spread*0.28f,spread*0.28f,height*0.14f,young?12:7,9);
            return Finish(p =>
            {
                float t = Mathf.Clamp01(p.y/height);
                var offset = p-Stem(t);
                float reach = new Vector2(offset.x,offset.z).magnitude/spread;
                // Outer needles move most. Keep the tips flexible even near the crown.
                return (young ? 0.115f : 0.205f) * Mathf.Clamp01(reach + 0.42f*t*t);
            });
        }

        public Mesh Thicket()
        {
            for (int i=0;i<8;i++)
            {
                float angle=i*2.4f;
                var p = Radial(angle)*Range(0.25f,0.94f)+Up*Range(0.65f,1.65f);
                Wood(-Up*0.25f,p,0.052f,0.012f,4);
                for (int j=0;j<6;j++)
                {
                    float t=0.32f+j*0.13f;
                    float a=angle+j*2.4f;
                    var basePoint=Vector3.Lerp(-Up*0.25f,p,t);
                    var length=Range(0.24f,0.52f);
                    var center=basePoint+Radial(a)*length*0.68f;
                    Spray(center,a,length,length*0.51f,Range(0.17f,0.35f),j<3?10:random.Next(10,13),5);
                }
            }
            return Finish(p => 0.072f*Mathf.Clamp01(p.y/1.6f));
        }

        public Mesh Fern()
        {
            int shade = random.Next(6)==0 ? 18 : random.Next(14,16);
            for (int i=0;i<19;i++)
            {
                float angle=i*2.4f;
                var d=Radial(angle); var side=Radial(angle+1.57f)*Range(0.08f,0.19f);
                float length=Range(0.38f,1.14f);
                var start=-Up*0.13f;
                var mid=d*length*0.42f+Up*Range(0.29f,0.65f);
                var tip=d*length+Up*Range(0.13f,0.64f);
                var ridge=mid+Up*0.065f;
                void Blade(Vector3 a, Vector3 b, Vector3 c, int color)
                {
                    Face(a,b,c,color); Face(c,b,a,color);
                }
                Blade(start,mid-side,ridge,shade);
                Blade(start,ridge,mid+side,shade+1);
                Blade(mid-side,tip,ridge,shade);
                Blade(ridge,tip,mid+side,shade+1);
            }
            // A low, long frond still bends at its tip. Negative travel selects
            // the faster ground-level flutter in the shared vertex shader.
            return Finish(p => p.y <= 0 ? 0 : -0.12f*Mathf.Clamp01(new Vector2(p.x,p.z).sqrMagnitude));
        }

        Mesh Finish(Func<Vector3,float> travel)
        {
            // The palette is one texel high. Store travel in metres in its unused V
            // coordinate. Duplicate corners get identical weights to keep faces joined.
            for (int i=0; i<vertices.Count; i++)
            {
                float u = uv[i].x;
                uv[i] = new Vector2(u, u*Palette.Length < 4f ? 0f : travel(vertices[i]));
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            // Include wind displacement even for the smallest scaled plants.
            var bounds = mesh.bounds;
            bounds.Expand(new Vector3(0.8f,0.2f,0.6f));
            mesh.bounds = bounds;
            return mesh;
        }
    }
}
