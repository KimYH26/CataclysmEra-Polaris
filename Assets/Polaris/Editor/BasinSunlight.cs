using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Polaris.Editor
{
    // Project the fixed forest into the sun's XY plane once. URP samples the resulting
    // single-channel cookie on the ground, foliage and moving objects without a shadow pass.
    internal sealed class BasinSunlight
    {
        const string Path = "Assets/Polaris/Basin/Forest sunlight.png";
        const int Size = 1024;
        const float Span = 156f;
        readonly float[] leaves = new float[Size * Size];
        readonly float[] shade = new float[Size * Size];
        readonly float[] canopyDepth = new float[Size * Size];

        [MenuItem("Polaris/Bake Basin Sunlight")]
        static void BakeScene()
        {
            var trial = UnityEngine.Object.FindAnyObjectByType<FieldTrial>();
            if (Application.isPlaying || !trial || trial.gameObject.scene.path != "Assets/Scenes/FieldTrial.unity")
                throw new InvalidOperationException("Open FieldTrial in Edit mode first.");
            Bake(trial.sampleCanister.transform.parent);
            EditorSceneManager.MarkSceneDirty(trial.gameObject.scene);
        }

        public static void Bake(Transform basin)
        {
            var sun = RenderSettings.sun;
            var forest = basin.Find("Basin forest");
            if (!sun || !forest) throw new InvalidOperationException("The basin needs its forest and directional sun.");
            var baker = new BasinSunlight();
            baker.Project(forest, sun.transform.worldToLocalMatrix);
            var light = baker.WriteTexture();
            BasinSunShafts.Bake(basin, sun.transform, light, baker.canopyDepth, Size, Span);
            var data = sun.GetComponent<UniversalAdditionalLightData>();
            data.lightCookieSize = Vector2.one * Span;
            data.lightCookieOffset = Vector2.zero;
            sun.cookie = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
            sun.shadows = LightShadows.None;
            EditorUtility.SetDirty(data);
            EditorUtility.SetDirty(sun);
        }

        void Project(Transform forest, Matrix4x4 worldToSun)
        {
            var meshes = new Dictionary<Mesh,(Vector3[] vertices, int[] indices, Vector2[] uv)>();
            var screen = Array.Empty<Vector2>();
            var depth = Array.Empty<float>();
            Array.Fill(canopyDepth, float.NegativeInfinity);
            foreach (var filter in forest.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (!meshes.TryGetValue(mesh,out var geometry))
                {
                    geometry = (mesh.vertices,mesh.triangles,mesh.uv);
                    meshes.Add(mesh,geometry);
                }
                var matrix = worldToSun * filter.transform.localToWorldMatrix;
                if (screen.Length < geometry.vertices.Length) screen = new Vector2[geometry.vertices.Length];
                if (depth.Length < geometry.vertices.Length) depth = new float[geometry.vertices.Length];
                for (int i=0;i<geometry.vertices.Length;i++)
                {
                    var p = matrix.MultiplyPoint3x4(geometry.vertices[i]);
                    depth[i] = p.z;
                    screen[i] = new Vector2(p.x,p.y) * (Size/Span) + Vector2.one * (Size*0.5f-0.5f);
                }
                bool low = !filter.GetComponent<CapsuleCollider>();
                for (int i=0;i<geometry.indices.Length;i+=3)
                {
                    int a=geometry.indices[i], b=geometry.indices[i+1], c=geometry.indices[i+2];
                    // The first four forest palette swatches are opaque wood.
                    bool wood = geometry.uv[a].x * ForestMesh.Palette.Length < 4f;
                    Triangle(screen[a],screen[b],screen[c],wood,low,depth[a],depth[b],depth[c]);
                }
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;

        void Triangle(Vector2 a, Vector2 b, Vector2 c, bool wood, bool low, float za, float zb, float zc)
        {
            // Count one side of each closed spray. Overlapping layers transmit less light.
            float area = Cross(b-a,c-a);
            if (area <= 0f) return;
            var min = Vector2.Max(Vector2.zero,Vector2.Min(a,Vector2.Min(b,c)));
            var max = Vector2.Min(Vector2.one*(Size-1),Vector2.Max(a,Vector2.Max(b,c)));
            for (int y=Mathf.CeilToInt(min.y); y<=max.y; y++)
            for (int x=Mathf.CeilToInt(min.x); x<=max.x; x++)
            {
                var p = new Vector2(x,y);
                float wc = Cross(b-a,p-a), wa = Cross(c-b,p-b), wb = Cross(a-c,p-c);
                if (wc<0 || wa<0 || wb<0) continue;
                int index = y*Size+x;
                if (wood) shade[index] = Mathf.Max(shade[index],low?0.42f:0.79f);
                else if (low) shade[index] = Mathf.Min(0.74f,shade[index]+0.17f);
                else
                {
                    leaves[index]++;
                    // The last leaf along the light ray is the underside of the canopy.
                    canopyDepth[index] = Mathf.Max(canopyDepth[index], (wa*za+wb*zb+wc*zc)/area);
                }
            }
        }

        Color32[] WriteTexture()
        {
            var light = new float[Size*Size];
            for (int y=0;y<Size;y++)
            for (int x=0;x<Size;x++)
            {
                int i=y*Size+x;
                // Break up the solid low-poly boughs into sunlit gaps at several scales.
                float gap = 0.48f*Mathf.PerlinNoise(x*0.041f,y*0.041f)
                    + 0.32f*Mathf.PerlinNoise(x*0.129f,y*0.129f)
                    + 0.20f*Mathf.PerlinNoise(x*0.43f,y*0.43f);
                float opening = Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.48f,0.68f,gap));
                float through = Mathf.Exp(-0.18f*leaves[i]*(1f-opening));
                light[i] = 0.055f+0.945f*through*(1f-shade[i]);
            }
            var pixels = new Color32[light.Length];
            for (int y=0;y<Size;y++)
            for (int x=0;x<Size;x++)
            {
                int i=y*Size+x;
                float v=light[i];
                if (x>0 && y>0 && x<Size-1 && y<Size-1)
                    v=(v*4+light[i-1]+light[i+1]+light[i-Size]+light[i+Size])/8;
                byte level=(byte)Mathf.RoundToInt(255*Mathf.Clamp01(v));
                pixels[i]=new Color32(level,level,level,255);
            }
            var texture = new Texture2D(Size,Size,TextureFormat.RGB24,false,true);
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(Path,texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(Path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(Path);
            importer.textureType=TextureImporterType.SingleChannel;
            var settings=new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.singleChannelComponent=TextureImporterSingleChannelComponent.Red;
            importer.SetTextureSettings(settings);
            importer.sRGBTexture=false;
            importer.mipmapEnabled=true;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.filterMode=FilterMode.Bilinear;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.isReadable=false;
            importer.SaveAndReimport();
            return pixels;
        }
    }
}
