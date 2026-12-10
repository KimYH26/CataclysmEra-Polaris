using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Polaris.Editor
{
    internal static class BasinSunShafts
    {
        const string Name = "Canopy sun shafts";
        const string Folder = "Assets/Polaris/Basin/";
        const int Limit = 128;

        public static void Bake(Transform basin, Transform sun, Color32[] light, float[] depth, int size, float span)
        {
            var ground = basin.Find("Survey terrain").GetComponent<Collider>();
            var candidates = new List<(float score, Vector3 foot, float length)>();
            // Sample the same light-space texels as the cookie. Look for small bright
            // openings bordered by darker foliage, excluding open sky and low shrubs.
            int r = Mathf.RoundToInt(1.25f * size / span);
            int[] ring = { -r, r, -r*size, r*size, -r*size-r, -r*size+r, r*size-r, r*size+r };
            for (int y=r; y<size-r; y+=3)
            for (int x=r; x<size-r; x+=3)
            {
                int i = y*size+x;
                if (light[i].r < 167) continue;
                float center = (light[i].r*2 + light[i-2].r + light[i+2].r
                    + light[i-2*size].r + light[i+2*size].r) / (6f*255f);
                if (center < 0.52f) continue;
                var origin = sun.TransformPoint((x+0.5f-size*0.5f)*span/size,
                    (y+0.5f-size*0.5f)*span/size, -span);
                if (!ground.Raycast(new Ray(origin,sun.forward),out var hit,2*span)) continue;
                float length = 0, contrast = 0;
                int count = 0;
                foreach (int offset in ring)
                {
                    int j = i+offset;
                    float distance = hit.distance-span-depth[j];
                    if (distance < 8 || distance > 40) continue;
                    length += distance;
                    contrast += Mathf.Max(0,center-light[j].r/255f);
                    count++;
                }
                if (count >= 2 && contrast > 0.55f)
                    candidates.Add((contrast*center,hit.point,length/count));
            }

            candidates.Sort((a,b) => b.score.CompareTo(a.score));
            var feet = new List<Vector3>();
            var vertices = new List<Vector3>();
            var uv = new List<Vector4>();
            var indices = new List<int>();
            var random = new System.Random(491);
            foreach (var gap in candidates)
            {
                if (feet.Exists(p => (p-gap.foot).sqrMagnitude < 6.5f*6.5f)) continue;
                feet.Add(gap.foot);
                float width = 0.85f + 0.95f*(float)random.NextDouble();
                float strength = 0.55f + 0.45f*(float)random.NextDouble();
                if (random.Next(2)==0) width = -width; // Mirror the streaks.
                int start = vertices.Count;
                for (int k=0; k<4; k++)
                {
                    float t = k/2;
                    var point = gap.foot - sun.forward*(gap.length*t);
                    vertices.Add(basin.InverseTransformPoint(point));
                    uv.Add(new Vector4(k%2==0 ? -1 : 1,t,width,strength));
                }
                AddQuad(indices, start);
                if (feet.Count == Limit) break;
            }

            SaveBatch(basin, sun, Name, "Polaris/CanopySunShafts", vertices, uv, indices, null);
            BakeDust(basin, sun, vertices, uv);
        }

        // Keep the original shaft layout deterministic when changing the dust density.
        // Each mote starts on its shaft axis. The shader moves it inside a small disk
        // around that axis, so turning the camera never rotates the dust cloud.
        static void BakeDust(Transform basin, Transform sun, List<Vector3> axes, List<Vector4> shafts)
        {
            const int perShaft = 40;
            var random = new System.Random(817);
            float Next() => (float)random.NextDouble();
            var vertices = new List<Vector3>();
            var uv = new List<Vector4>();
            var colors = new List<Color32>();
            var indices = new List<int>();
            for (int i=0; i<axes.Count; i+=4)
            for (int j=0; j<perShaft; j++)
            {
                float t = Mathf.Lerp(0.07f,0.89f,(j+Next())/perShaft);
                var center = Vector3.Lerp(axes[i],axes[i+2],t);
                float radius = Mathf.Abs(shafts[i].z)*Mathf.Lerp(1f,0.68f,t);
                float angle = Next()*2f*Mathf.PI;
                float spread = Mathf.Sqrt(Next())*0.39f;
                float phase = Next()*2f*Mathf.PI;
                float ends = Mathf.SmoothStep(0,1,t/0.18f)*Mathf.SmoothStep(0,1,(1-t)/0.28f);
                // RG stores the disk offset, B the size, A the local shaft brightness.
                Color32 color = new Color(0.5f+spread*Mathf.Cos(angle),0.5f+spread*Mathf.Sin(angle),
                    Next(),ends*shafts[i].w);
                int start = vertices.Count;
                for (int k=0; k<4; k++)
                {
                    vertices.Add(center);
                    uv.Add(new Vector4(k%2==0 ? -1 : 1,k<2 ? -1 : 1,radius,phase));
                    colors.Add(color);
                }
                AddQuad(indices, start);
            }
            SaveBatch(basin, sun, "Sunlit dust", "Polaris/SunlitDust", vertices, uv, indices, colors);
        }

        static void AddQuad(List<int> indices, int start)
        {
            indices.Add(start);
            indices.Add(start+1);
            indices.Add(start+2);
            indices.Add(start+2);
            indices.Add(start+1);
            indices.Add(start+3);
        }

        static void SaveBatch(Transform basin, Transform sun, string name, string shader,
            List<Vector3> vertices, List<Vector4> uv, List<int> indices, List<Color32> colors)
        {
            var mesh = Asset<Mesh>(name, ".asset", () => new Mesh());
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            if (colors != null) mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            // Quads open sideways in the vertex shader. Include their full width in culling.
            var bounds = mesh.bounds;
            bounds.Expand(4f);
            mesh.bounds = bounds;
            var material = Asset<Material>(name, ".mat", () => new Material(Shader.Find(shader)));
            material.SetVector("_ToSun",-sun.forward);
            EditorUtility.SetDirty(mesh);
            EditorUtility.SetDirty(material);

            // Keep this outside the forest geometry projected into the cookie on the next bake.
            var batch = basin.Find(name);
            if (!batch)
            {
                batch = new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer)).transform;
                batch.SetParent(basin,false);
            }
            batch.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = batch.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            AssetDatabase.SaveAssetIfDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        static T Asset<T>(string name, string extension, System.Func<T> create) where T : Object
        {
            string path = Folder+name+extension;
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset) return asset;
            asset = create();
            asset.name = name;
            AssetDatabase.CreateAsset(asset,path);
            return asset;
        }
    }
}
