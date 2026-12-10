using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Polaris.Editor
{
    // Baked into the scene. The player never needs to scatter vegetation or rebuild navigation.
    internal sealed class BasinForest
    {
        const string Folder = "Assets/Polaris/Basin/Forest";
        readonly System.Random random = new(120326);
        readonly List<Vector2> landmarks = new();
        readonly List<Vector3> stems = new(); // x, z and trunk radius
        readonly List<Vector3> crowns = new();
        readonly List<Bounds> rocks = new();
        FieldTrial field;
        Collider ground;
        Transform forest;
        Material material;

        [MenuItem("Polaris/Rebuild Basin Forest")]
        static void Rebuild()
        {
            var trial = Object.FindAnyObjectByType<FieldTrial>();
            if (Application.isPlaying || !trial || trial.gameObject.scene.path != "Assets/Scenes/FieldTrial.unity")
                throw new InvalidOperationException("Open FieldTrial in Edit mode first.");
            if (trial.gameObject.scene.isDirty)
                throw new InvalidOperationException("Save your scene edits before rebuilding the forest.");
            new BasinForest().Build(trial);
        }

        float Range(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
        static Vector2 XZ(Vector3 p) => new(p.x,p.z);
        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false);
            return t;
        }

        // Keep asset GUIDs stable across rebuilds.
        static T Save<T>(T item, string name, string extension = ".asset") where T : Object
        {
            string path = Folder + "/" + name + extension;
            item.name = name;
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!old) { AssetDatabase.CreateAsset(item,path); return item; }
            EditorUtility.CopySerialized(item,old);
            Object.DestroyImmediate(item);
            EditorUtility.SetDirty(old);
            return old;
        }

        bool outer;

        internal void Build(FieldTrial trial)
        {
            field = trial;
            var basin = field.sampleCanister.transform.parent;
            ground = basin.Find("Survey terrain").GetComponent<Collider>();
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Polaris/Basin","Forest");
            var previous = basin.Find("Basin forest");
            if (previous) Object.DestroyImmediate(previous.gameObject);
            forest = Group(basin,"Basin forest");
            Physics.SyncTransforms();
            foreach (var rock in basin.GetComponentsInChildren<Collider>())
                if (rock.name == "Weathered basalt") rocks.Add(rock.bounds);
            landmarks.Add(XZ(field.insertion.position));
            landmarks.Add(XZ(field.sampleCanister.transform.position));
            landmarks.Add(XZ(field.rules.creatureSpawn));
            foreach (var p in field.rules.outerHabitats) landmarks.Add(XZ(p));
            foreach (var p in field.rules.additionalSamples) landmarks.Add(XZ(p.position));
            foreach (var p in field.surveySites) landmarks.Add(XZ(p.position));

            var palette = new Texture2D(ForestMesh.Palette.Length,1,TextureFormat.RGBA32,false)
                { filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp };
            for (int i=0;i<palette.width;i++)
            {
                ColorUtility.TryParseHtmlString("#"+ForestMesh.Palette[i],out var color);
                palette.SetPixel(i,0,color);
            }
            palette.Apply();
            var mat = new Material(Shader.Find("Polaris/ForestWind")) { enableInstancing=true };
            mat.SetTexture("_BaseMap",Save(palette,"Forest colors"));
            mat.SetFloat("_Smoothness",0.06f);
            material = Save(mat,"Forest",".mat");

            var tall = Models("Crown pine",5, m=>m.Pine(false));
            var young = Models("Young fir",4, m=>m.Pine(true));
            var shrubs = Models("Broadleaf",4, m=>m.Thicket());
            var ferns = Models("Fern",4, m=>m.Fern());
            Trees(tall,false);
            Trees(young,true);
            Brush(shrubs,620,false);
            Brush(ferns,1250,true);
            // Keep the original station clearing and seeded inner forest stable.
            outer = true;
            landmarks.Add(XZ(field.rules.listenerHabitat));
            Trees(tall,false);
            Trees(young,true);
            Brush(shrubs,1350,false);
            Brush(ferns,2100,true);
            Physics.SyncTransforms();
            Chart();
            BasinSunlight.Bake(basin);
            FieldNavigationBaker.Bake();
            EditorSceneManager.MarkSceneDirty(basin.gameObject.scene);
            if (!EditorSceneManager.SaveScene(basin.gameObject.scene))
                throw new IOException("Could not save the forest scene.");
            Debug.Log($"Basin forest saved with {crowns.Count} mature trees and {stems.Count-crowns.Count} saplings.");
        }

        Mesh[] Models(string name, int count, Func<ForestMesh,Mesh> make)
        {
            var models = new Mesh[count];
            for (int i=0;i<count;i++) models[i] = Save(make(new ForestMesh(random.Next())),name+" "+i);
            return models;
        }

        // The only graded surfaces are the outer vehicle loop and four departure bays.
        static bool Road(Vector2 p, float margin)
        {
            float x=Mathf.Abs(p.x), z=Mathf.Abs(p.y-3);
            return (x<76+margin && z<90+margin && (x>72-margin || z>86-margin))
                || (x<6+margin && z>86-margin) || (z<6+margin && x>72-margin);
        }

        float Ground(Vector2 p)
        {
            var ray = new Ray(new Vector3(p.x,15,p.y),Vector3.down);
            return ground.Raycast(ray,out var hit,30) ? hit.point.y : -1;
        }

        bool Site(Vector2 p, float margin, out Vector3 position)
        {
            position=default;
            float x=Mathf.Abs(p.x), z=Mathf.Abs(p.y-3);
            if (outer)
            {
                if ((x<27 && z<33) || Road(p,margin)) return false;
            }
            else if (x>43.4f || z>51.4f ||
                (x<32+margin && z<38+margin && (x>28-margin || z>34-margin)) ||
                (x<6+margin && z>34-margin) || (z<6+margin && x>28-margin)) return false;
            foreach (var mark in landmarks)
                if ((mark-p).sqrMagnitude < Mathf.Pow(1.15f+margin,2)) return false;
            position = new Vector3(p.x,Ground(p),p.y);
            if (position.y < -0.1f) return false;
            foreach (var hazard in field.hazards)
                if (hazard.bounds.SqrDistance(position)<margin*margin) return false;
            foreach (var rock in rocks)
                if (rock.SqrDistance(position)<margin*margin) return false;
            return true;
        }

        GameObject Plant(Transform parent, Mesh mesh, float yaw, Vector3 pos, float width, float height)
        {
            var plant = Group(parent,mesh.name);
            plant.position=pos;
            plant.localRotation=Quaternion.Euler(0,yaw,0);
            plant.localScale=new Vector3(width,height,width);
            plant.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=plant.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            return plant.gameObject;
        }

        Vector2 Point() => outer ? new(Range(-87,87),Range(-100,106)) : new(Range(-43,43),Range(-48,54));

        void Trees(Mesh[] models, bool young)
        {
            var parent=Group(forest,(outer?"Outer ":"")+(young?"Understory":"Canopy"));
            int attempts=outer ? (young ? 5500 : 17000) : (young ? 2400 : 5200);
            for (int i=0;i<attempts;i++)
            {
                var p=Point();
                float width=Range(0.78f,1.22f);
                float height=young ? Range(0.62f,1.58f) : Range(0.78f,1.25f);
                float radius=width*(young?0.18f:0.65f);
                if (!Site(p,young?1.35f:1.85f,out var pos)) continue;
                // Preserve space for the first encounter on the east side of the station.
                if ((p-new Vector2(6.2f,1.6f)).sqrMagnitude<16f) continue;
                float spacing=young ? 1.75f : 2.65f;
                bool crowded=false;
                foreach (var other in stems)
                {
                    float min=spacing+radius+other.z;
                    if ((p-new Vector2(other.x,other.y)).sqrMagnitude<min*min) { crowded=true; break; }
                }
                if (crowded) continue;
                var mesh=models[random.Next(models.Length)];
                float yaw=Range(0,360);
                // Thin saplings around the landing and the eastern habitat clearing.
                if (young && ((p-XZ(field.insertion.position)).sqrMagnitude < 3.1f*3.1f ||
                    (p-new Vector2(6.2f,1.6f)).sqrMagnitude < 5.1f*5.1f)) continue;
                var plant=Plant(parent,mesh,yaw,pos,width,height);
                var trunk=plant.AddComponent<CapsuleCollider>();
                trunk.radius=radius/width;
                trunk.height=young?5.5f:21f;
                trunk.center=Vector3.up*(trunk.height*0.5f-0.7f);
                stems.Add(new Vector3(p.x,p.y,radius));
                if (!young) crowns.Add(new Vector3(p.x,p.y,width));
            }
        }

        void Brush(Mesh[] models, int count, bool fern)
        {
            var parent=Group(forest,(outer?"Outer ":"")+(fern?"Forest floor":"Thickets"));
            int planted=0;
            for (int i=0;i<count*8 && planted<count;i++)
            {
                var p=Point();
                // Irregular thickets break up long views without blocking movement.
                float density=Mathf.PerlinNoise(p.x*0.12f+18,p.y*0.12f+31);
                if (!fern && density<0.4f) continue;
                if (!Site(p,fern?0.45f:1.2f,out var pos)) continue;
                float scale=Range(0.65f,1.4f);
                float height=fern ? scale : Range(0.65f,1.32f);
                // Keep a first glimpse of the station from the insertion point.
                if (Mathf.Abs(p.x)<1.3f && p.y>-11 && p.y<0) height*=0.42f;
                var plant=Plant(parent,models[random.Next(models.Length)],Range(0,360),
                    pos-Vector3.up*0.06f,scale,height);
                if (fern) plant.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
                planted++;
            }
        }

        void Chart()
        {
            const int size=832;
            var pixels=new Color[size*size];
            Vector2 World(int x,int y) => new((x+0.5f)/4-104,(y+0.5f)/4-101);
            for (int y=0;y<size;y++)
            for (int x=0;x<size;x++)
            {
                var p=World(x,y);
                Color c=new Color32(33,54,58,255);
                if (Mathf.Abs(p.x)<88)
                {
                    float h=Ground(p);
                    c=Color.Lerp(new Color32(77,108,86,255),new Color32(183,174,125,255),h/4.6f);
                    if (h>0.2f && Mathf.Repeat(h,0.65f)<0.075f) c*=0.73f;
                    foreach (var hazard in field.hazards)
                    {
                        var b=hazard.bounds;
                        if (p.x>=b.min.x && p.x<=b.max.x && p.y>=b.min.z && p.y<=b.max.z)
                            c=new Color32(233,146,47,255);
                    }
                    if (Road(p,0)) c=new Color32(207,177,133,255);
                }
                c.a=1;
                pixels[y*size+x]=c;
            }
            foreach (var crown in crowns)
            {
                int cx=Mathf.RoundToInt((crown.x+104)*4), cy=Mathf.RoundToInt((crown.y+101)*4);
                int r=Mathf.RoundToInt(crown.z*5.6f);
                for (int y=cy-r;y<=cy+r;y++)
                for (int x=cx-r;x<=cx+r;x++)
                {
                    if (x<0 || y<0 || x>=size || y>=size || (x-cx)*(x-cx)+(y-cy)*(y-cy)>r*r) continue;
                    if (pixels[y*size+x].r<0.74f)
                        pixels[y*size+x]=Color.Lerp(pixels[y*size+x],new Color32(17,57,47,255),0.67f);
                }
            }
            var map=new Texture2D(size,size,TextureFormat.RGB24,false);
            map.SetPixels(pixels);
            map.Apply();
            string path=AssetDatabase.GetAssetPath(field.fieldMap);
            File.WriteAllBytes(path,map.EncodeToPNG());
            Object.DestroyImmediate(map);
            AssetDatabase.ImportAsset(path);
        }
    }
}
