using System.Collections.Generic;
using UnityEngine;

namespace Polaris
{
    internal sealed class SporeArt
    {
        readonly List<Vector3> points=new();
        readonly List<Color32> colors=new();
        readonly List<int> indices=new();
        readonly bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
        static readonly Color Gold=new(1,.78f,.22f), Cream=new(1,.95f,.66f), Rust=new(.63f,.15f,.08f);

        void Triangle(Vector3 a,Vector3 b,Vector3 c,Color color)
        {
            int i=points.Count;
            points.Add(a); points.Add(b); points.Add(c);
            Color32 tint=linear ? color.linear : color;
            colors.Add(tint); colors.Add(tint); colors.Add(tint);
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
        }
        Mesh Finish(string name)
        {
            var mesh=new Mesh {name=name};
            mesh.SetVertices(points); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            return mesh;
        }
        static Vector3 Rim(float angle) => new(Mathf.Cos(angle),0,Mathf.Sin(angle));
        void Bead(Vector3 p,float radius,Color color)
        {
            for (int i=0;i<4;i++)
            {
                var a=p+Rim(i*Mathf.PI/2)*radius;
                var b=p+Rim((i+1)*Mathf.PI/2)*radius;
                Triangle(p+Vector3.up*radius,a,b,color);
                Triangle(p-Vector3.up*radius,b,a,color*.72f);
            }
        }

        void Shelf(Vector3 p,float size)
        {
            Vector3 At(int i,float radius,float h)
            {
                float a=i*Mathf.PI/8;
                var d=Rim(a);
                d.z*=.88f;
                return p+size*(d*(radius*(1+.045f*Mathf.Sin(3*a)))+Vector3.up*(h+.025f*Mathf.Sin(5*a)));
            }
            var orange=new Color(1,.36f,.09f);
            for (int i=0;i<16;i++)
            {
                void Band(float r,float h,float r2,float h2,Color tint)
                {
                    var a=At(i,r,h); var b=At(i+1,r,h);
                    var c=At(i+1,r2,h2); var d=At(i,r2,h2);
                    Triangle(a,b,c,tint); Triangle(a,c,d,tint*.96f);
                }
                Triangle(p+size*new Vector3(0,-.22f,-.65f),At(i,1,0),At(i+1,1,0),i%2==0 ? Rust : Gold*.68f);
                Band(1,0,1,.10f,Cream);
                Band(1,.10f,.86f,.23f,Gold);
                Band(.86f,.23f,.51f,.47f,orange);
                Triangle(At(i,.51f,.47f),At(i+1,.51f,.47f),p+Vector3.up*(.56f*size),Rust*1.22f);
                if (i%2==0) Bead(At(i,.68f,.37f),size*.091f,Cream);
                if (i%4==1) Bead(At(i,.32f,.52f),size*.07f,Gold);
            }
        }

        internal static Mesh Caps()
        {
            var art=new SporeArt();
            art.Shelf(new(0,-.17f,-.06f),.46f);
            art.Shelf(new(-.24f,.04f,-.13f),.33f);
            art.Shelf(new(.18f,.17f,-.12f),.39f);
            art.Shelf(new(-.07f,.43f,-.13f),.23f);
            return art.Finish("Amber shelf cluster");
        }

        internal static Mesh Cloud()
        {
            var art=new SporeArt();
            var rng=new System.Random(91);
            float Next() => (float)rng.NextDouble();
            for (int i=0;i<180;i++)
            {
                var d=new Vector3(Next()*2-1,Next()*1.35f-.25f,Next()*2-1).normalized;
                art.Bead(d*(.13f+.87f*Next()),.012f+.038f*Next(),i%3==0 ? Cream : Gold);
            }
            return art.Finish("Amber motes");
        }

        internal static AudioClip Pop()
        {
            const int rate=22050;
            var data=new float[rate*3/4];
            var rng=new System.Random(92);
            float wind=0;
            for (int i=0;i<data.Length;i++)
            {
                float t=(float)i/rate;
                wind+=.21f*((float)rng.NextDouble()*2-1-wind);
                data[i]=Mathf.Min(1,t*300)*(.52f*Mathf.Sin(6.283f*(97*t+2*(1-Mathf.Exp(-36*t))))*
                    Mathf.Exp(-17*t)+wind*Mathf.Exp(-6*t));
            }
            var clip=AudioClip.Create("Shelf puff",data.Length,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }
    }
}
