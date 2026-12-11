using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Polaris
{
    // Batch the building into one vertex-coloured mesh. Only indicators and the pulse change.
    internal sealed class HallArt : IDisposable
    {
        static readonly Color32 Ink=new(21,35,42,255), Steel=new(57,78,85,255),
            Wall=new(153,174,173,255), Ivory=new(240,241,213,255), Floor=new(78,99,102,255),
            Gold=new(255,175,49,255), Blue=new(51,223,250,255), Green=new(90,250,161,255),
            Glass=new(29,86,101,255), White=new(255,255,255,255);
        readonly Transform root;
        readonly Material surface, lettering;
        readonly Font font;
        readonly List<Mesh> meshes=new();
        readonly List<Vector3> vertices=new(), normals=new();
        readonly List<Color32> colors=new();
        readonly List<int> indices=new();
        readonly GameObject[] lights=new GameObject[PracticeHall.Boards.Length];
        readonly GameObject sample, scan, exit, trace, miss, sampleSign;
        GameObject sampleLabel;
        float flash;
        readonly Shape cube, cylinder;

        sealed class Shape
        {
            internal readonly Vector3[] points, normals;
            internal readonly int[] indices;
            internal Shape(PrimitiveType type)
            {
                var source=GameObject.CreatePrimitive(type);
                source.SetActive(false);
                var mesh=source.GetComponent<MeshFilter>().sharedMesh;
                points=mesh.vertices; normals=mesh.normals; indices=mesh.triangles;
                Object.Destroy(source);
            }
        }

        internal HallArt(Transform parent)
        {
            root=parent;
            surface=new Material(Resources.Load<Shader>("PolarisHall"));
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            lettering=new Material(surface){mainTexture=font.material.mainTexture};
            cube=new Shape(PrimitiveType.Cube);
            cylinder=new Shape(PrimitiveType.Cylinder);
            Shell(); Gallery(); Course();
            Bake("Training hangar");
            Box(8,2.16f,4.055f,2.14f,.49f,.07f,Ink);
            sampleSign=Bake("Sample sign");
            for(int i=0;i<lights.Length;i++)
            {
                var p=PracticeHall.Boards[i];
                Disc(p+Vector3.back*.047f,1.62f,Gold);
                Disc(p+Vector3.back*.062f,1.02f,Ink);
                Disc(p+Vector3.back*.077f,.76f,Gold);
                Disc(p+Vector3.back*.092f,.28f,White);
                lights[i]=Bake("Active disc");
            }
            Box(8,1.25f,4,.38f,.54f,.38f,Blue);
            foreach(float y in new[]{1.01f,1.51f}) Box(8,y,4,.45f,.1f,.45f,Ivory);
            sample=Bake("Practice specimen");
            Box(13,2.63f,16,.24f,.62f,.24f,Blue);
            scan=Bake("Survey beacon");
            Box(4,3.23f,19,2.8f,.16f,.16f,Green);
            exit=Bake("Recovery beacon");
            Box(0,0,.5f,.024f,.024f,1,Green); trace=Bake("Match");
            Box(0,0,.5f,.016f,.016f,1,Gold); miss=Bake("Pulse");

            trace.SetActive(false); miss.SetActive(false);
            Show(-1,false,false);
        }

        void Add(Shape shape,Vector3 p,Vector3 size,Quaternion rotation,Color32 tint)
        {
            int offset=vertices.Count;
            foreach(var index in shape.indices) indices.Add(index+offset);
            for(int i=0;i<shape.points.Length;i++)
            {
                vertices.Add(p+rotation*Vector3.Scale(shape.points[i],size));
                normals.Add(rotation*shape.normals[i]);
                colors.Add(tint);
            }
        }

        void Box(float x,float y,float z,float w,float h,float d,Color32 tint,bool solid=false,float tilt=0)
        {
            Vector3 p=new(x,y,z),size=new(w,h,d);
            Add(cube,p,size,Quaternion.Euler(0,0,tilt),tint);
            if(solid)
            {
                var box=root.gameObject.AddComponent<BoxCollider>();
                box.center=p; box.size=size;
            }
        }

        void Disc(Vector3 p,float diameter,Color32 color)
            => Add(cylinder,p,new Vector3(diameter,.006f,diameter),Quaternion.Euler(90,0,0),color);

        GameObject Bake(string name)
        {
            var mesh=new Mesh{name=name};
            if(vertices.Count>65535) mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetColors(colors);
            mesh.SetTriangles(indices,0); mesh.UploadMeshData(true);
            meshes.Add(mesh);
            vertices.Clear(); normals.Clear(); colors.Clear(); indices.Clear();
            var obj=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(root,false);
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=surface;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return obj;
        }

        GameObject Sign(string text,float x,float y,float z,float width,Color32 tint,bool reverse=false)
        {
            var t=new GameObject(text).AddComponent<TextMesh>();
            t.transform.SetParent(root,false);
            t.transform.localPosition=new Vector3(x,y,z);
            if(reverse) t.transform.localRotation=Quaternion.Euler(0,180,0);
            t.font=font; t.fontSize=96; t.anchor=TextAnchor.MiddleCenter;
            t.color=tint; t.text=text;
            var r=t.GetComponent<MeshRenderer>();
            r.sharedMaterial=lettering; r.shadowCastingMode=ShadowCastingMode.Off;
            t.transform.localScale=Vector3.one*(width/Mathf.Max(.01f,r.bounds.size.x));
            return t.gameObject;
        }

        void Station(float x,float y,float z,Color32 accent)
        {
            Box(x,y+.012f,z,2.15f,.022f,1.75f,Ink);
            Box(x,y+.46f,z,1.16f,.92f,.84f,Steel,true);
            Box(x,y+.88f,z,1.26f,.12f,.92f,accent);
            Box(x,y+.48f,z-.43f,.78f,.38f,.04f,Ink);
            for(int i=0;i<3;i++) Box(x-.22f+i*.16f,y+.48f,z-.46f,.08f,.15f,.02f,accent);
        }

        void Shell()
        {
            Box(0,-.2f,7.5f,36,.4f,30,Floor,true);
            Box(0,8.25f,7.5f,36,.5f,30,Ink,true);
            for(int x=-16;x<=16;x+=2) Box(x,.001f,7.5f,.022f,.002f,29,Steel);
            for(int z=-6;z<=22;z+=2) Box(0,.001f,z,34,.002f,.022f,Steel);
            foreach(int side in new[]{-1,1})
            {
                float x=side*17.4f;
                Box(x,4,7.5f,.8f,8,30,Wall,true);
                Box(x,1,7.5f,.84f,2,30,Steel);
                Box(x,2,7.5f,.87f,.14f,30,side<0?Gold:Blue);
                for(int z=-4;z<=20;z+=4)
                {
                    Box(x,4,z,1.1f,8,.36f,Ink);
                    Box(x-side*.6f,6.85f,z,3.3f,.29f,.4f,Steel,false,side*-48);
                    Box(x-side*.43f,4.65f,z+1.85f,.08f,2.35f,3.25f,Glass);
                    Box(x-side*.49f,5.6f,z+1.85f,.04f,.16f,3.25f,Ivory);
                    Box(side*8,7.46f,z,13,.1f,.36f,Steel);
                    Box(side*8,7.38f,z,12,.055f,.23f,White);
                }
                for(int z=-2;z<5;z++)
                    Box(side*8,.008f,z,2,.012f,.09f,side<0?Gold:Blue);
                Box(side*4,.006f,-1.8f,8,.009f,.13f,side<0?Gold:Blue);
                Box(side*8,5.78f,7.5f,13,1.72f,.24f,Ink);
                Box(side*8,4.94f,7.5f,13,.12f,.28f,side<0?Gold:Blue);
                foreach(int dx in new[]{-5,5}) Box(side*8+dx,7.2f,7.5f,.1f,2.35f,.1f,Steel);
            }
            foreach(float z in new[]{-7.25f,22.25f}) Box(0,4,z,35,8,.5f,Steel,true);
            for(int z=-4;z<=20;z+=4)
            {
                Box(0,7.78f,z,34,.34f,.33f,Steel);
                Box(0,7.96f,z+1.8f,4.6f,.04f,3.54f,new Color32(176,222,231,255));
                Box(0,7.92f,z+1.8f,.12f,.08f,3.54f,Ink);
            }
            Box(0,3,13,1,6,18,Steel,true);
            Box(0,3,3.92f,1.1f,6,.2f,Ink);
            for(int i=0;i<3;i++) Box(0,1.82f+i*.34f,3.8f,.48f,.13f,.05f,Ivory,false,30);
            Sign("01    LIGHT RANGE",-7.85f,5.78f,7.36f,8.7f,Gold);
            Sign("02    MOCK EXPEDITION",7.85f,5.78f,7.36f,9.7f,Blue);
            for(int i=0;i<6;i++)
            {
                float z=5.4f+i*2.9f;
                Box(.52f,2.5f,z,.06f,4.9f,2.76f,Wall);
                Box(.56f,.8f,z,.05f,1.6f,2.76f,Steel);
                Box(.6f,1.61f,z,.03f,.1f,2.76f,Blue);
                Box(.6f,4.66f,z,.04f,.11f,2.35f,Ivory);
            }
            Station(PracticeHall.Desk.x,0,PracticeHall.Desk.z,Green);
            Box(0,1.64f,2.6f,.13f,1.42f,.12f,Steel);
            Box(0,2.34f,2.6f,2.78f,1.03f,.14f,Ink);
            Box(0,2.84f,2.6f,2.78f,.06f,.16f,Green);
            Sign("DEPLOY",0,2.51f,2.51f,1.69f,Green);
            Sign("EXPEDITION SETUP",0,2.07f,2.51f,2.15f,Ivory);
            Sign("POLARIS    /    CAMP",0,3.45f,-6.93f,8,Green,true);
            Sign("EXPEDITION SETUP",0,2.36f,-6.93f,5,Ivory,true);
            for(int side=-1;side<=1;side+=2)
                for(int i=0;i<4;i++)
                {
                    float x=side*(11+i%2*1.65f), y=.68f+i/2*1.38f;
                    Box(x,y,-5.95f,1.58f,1.36f,1.6f,Steel,true);
                    Box(x,y,-5.12f,1.38f,1.05f,.07f,Wall);
                    foreach(float dx in new[]{-.48f,.48f}) Box(x+dx,y,-5.06f,.12f,1.1f,.06f,Ink);
                    Box(x,y,-5.05f,.4f,.22f,.06f,Gold);
                }
        }

        void Gallery()
        {
            Station(-8,0,4,Gold);
            Box(-8.75f,.54f,6,16.5f,1.08f,.26f,Ink,true);
            Box(-8.75f,1.07f,6,16.5f,.06f,.32f,Gold);
            for(int i=0;i<5;i++)
            {
                float x=-13+2.5f*i;
                Box(x,.54f,5.85f,2.34f,.91f,.06f,Steel);
                for(int j=0;j<4;j++) Box(x,.29f+j*.12f,5.81f,1.74f,.052f,.03f,Ink);
                Box(x,.87f,5.8f,.4f,.055f,.04f,Gold);
                Box(x,3,14.005f,.08f,5.9f,.03f,Ink);
            }
            Box(-8.75f,4,14.42f,16.5f,8,.6f,Ink,true);
            for(int i=0;i<17;i++) Box(-16.5f+i,3,14.08f,.91f,6,.08f,Steel);
            Sign("PHOTON   /   30 SEC",-8,5.8f,13.98f,7,Ivory);
            foreach(var p in PracticeHall.Boards)
            {
                Box(p.x,.01f,10,.045f,.02f,7,Gold);
                Disc(p,1.87f,Ink);
                Disc(p+Vector3.back*.015f,1.6f,Wall);
                Disc(p+Vector3.back*.03f,1.4f,Ink);
                Disc(p+Vector3.back*.043f,.41f,Steel);
                var hit=root.gameObject.AddComponent<BoxCollider>();
                hit.center=p; hit.size=new Vector3(1.87f,1.87f,.16f);
            }
        }

        void Course()
        {
            Station(8,0,4,Blue);
            Box(9.5f,.008f,9,9,.012f,3.2f,Ink);
            for(int i=0;i<21;i++) Box(5.23f+i*.425f,.017f,9,.19f,.009f,3,Gold);
            foreach(float z in new[]{7.4f,10.6f}) Box(9.5f,.02f,z,9,.02f,.1f,Gold);
            for(int i=0;i<4;i++)
            {
                float h=.25f*(i+1), z=12+i*.62f;
                Box(13,h/2,z,4,h,.62f,Steel,true);
                Box(13,h,z-.29f,4,.025f,.05f,Blue);
            }
            Box(13,.5f,16,5,1,3.68f,Steel,true);
            Station(13,1,16,Blue);
            Box(13,4,17,6,1,.18f,Ink);
            Sign("B   /   SURVEY",13,4,16.88f,4.5f,Blue);
            Box(4,.024f,17,4.9f,.035f,3,Green);
            Box(4,.045f,17,4.65f,.018f,2.75f,Steel);
            Box(4,1.54f,19.75f,3.4f,2.25f,3.85f,Wall,true);
            Box(4,2.52f,19.75f,3.54f,.36f,3.96f,Steel);
            Box(4,1.5f,17.78f,2.5f,2.06f,.18f,Ink);
            Box(4,1.43f,17.67f,1.9f,1.8f,.08f,Glass);
            Box(4,1.43f,17.61f,.1f,1.8f,.04f,Ink);
            foreach(float x in new[]{2.54f,5.46f})
            {
                Box(x,1.35f,17.7f,.16f,1.4f,.14f,Green);
                foreach(float z in new[]{18.5f,21f})
                    Add(cylinder,new Vector3(x,.59f,z),new Vector3(1.16f,.38f,1.16f),Quaternion.Euler(0,0,90),Ink);
            }
            Box(4,3.92f,19.14f,5.6f,1,.18f,Ink);
            Sign("C   /   EXTRACT",4,3.9f,19,4.3f,Green);
            Sign("POLARIS      07",4,2.5f,17.72f,1.65f,Ivory);
            Box(4,2.82f,19.75f,3.2f,.2f,3.45f,Ink);
            Box(4,.32f,17.6f,3.55f,.24f,.36f,Steel);
            foreach(float x in new[]{2.29f,5.71f})
            {
                Box(x,1.91f,19.78f,.06f,.8f,3.56f,Ink);
                Box(x,1.3f,19.78f,.07f,.18f,3.56f,Green);
                foreach(float z in new[]{18.63f,19.78f,20.93f})
                    Box(x,1.91f,z,.08f,.65f,1.04f,Glass);
                foreach(float z in new[]{18.5f,21f})
                    Add(cylinder,new Vector3(x,.59f,z),new Vector3(.55f,.22f,.55f),Quaternion.Euler(0,0,90),Steel);
            }
            for(int i=0;i<6;i++)
            {
                float x=2+i*2.76f;
                Box(x,3,21.94f,2.62f,6,.08f,Wall);
                Box(x,5.38f,21.85f,2.1f,.1f,.1f,Ivory);
                Box(x,1.5f,21.85f,2.62f,.22f,.1f,Steel);
            }
            sampleLabel=Sign("A   /   SAMPLE",8,2.16f,4,1.68f,Blue);
        }

        internal void Show(int target,bool carrying,bool returning)
        {
            for(int i=0;i<lights.Length;i++) lights[i].SetActive(i==target);
            sample.SetActive(!carrying); scan.SetActive(!returning); exit.SetActive(returning);
            sampleLabel.SetActive(!carrying);
            sampleSign.SetActive(!carrying);

        }

        internal void Trace(Vector3 start,Vector3 end,bool matched)
        {
            trace.SetActive(matched); miss.SetActive(!matched);
            var t=(matched?trace:miss).transform;
            t.SetPositionAndRotation(start,Quaternion.LookRotation(end-start));
            t.localScale=new Vector3(1,1,Vector3.Distance(start,end));
            flash=.085f;
        }

        internal void Tick(float dt,Transform view)
        {
            bool label=sample.activeSelf && (view.position-root.position-PracticeHall.Sample).sqrMagnitude>8;
            if(sampleLabel.activeSelf!=label) { sampleLabel.SetActive(label); sampleSign.SetActive(label); }

            if(lettering.mainTexture!=font.material.mainTexture) lettering.mainTexture=font.material.mainTexture;
            if(flash<=0) return;
            flash-=dt;
            if(flash<=0) { trace.SetActive(false); miss.SetActive(false); }
        }

        public void Dispose()
        {
            foreach(var mesh in meshes) Object.Destroy(mesh);
            Object.Destroy(surface); Object.Destroy(lettering);
        }
    }
}
