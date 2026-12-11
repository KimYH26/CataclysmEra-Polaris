using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Polaris
{
    // The two new props and their menu art share the same layered colour shapes.
    // The original model keeps its authored mesh and has a matching side illustration.
    internal static class FieldArt
    {
        internal readonly struct Panel
        {
            internal readonly Color Tint;
            internal readonly float Depth;
            internal readonly Vector2[] Points;

            internal Panel(Color tint, float depth, params float[] xy)
            {
                Tint = tint;
                Depth = depth;
                Points = new Vector2[xy.Length / 2];
                for (int i = 0; i < Points.Length; i++)
                    Points[i] = new Vector2(xy[2*i], xy[2*i+1]);
            }
        }

        static readonly Color Dark = new Color32(42,56,66,255);
        static readonly Color Slate = new Color32(72,91,101,255);
        static readonly Color Steel = new Color32(139,159,162,255);
        static readonly Color Ivory = new Color32(216,212,178,255);
        static readonly Color Aqua = new Color32(44,207,196,255);
        static readonly Color Ice = new Color32(195,239,231,255);
        static readonly Color Purple = new Color32(148,119,203,255);
        static readonly Color Lilac = new Color32(213,186,255,255);
        static readonly Color Amber = new Color32(255,178,68,255);

        static readonly Panel[] Standard =
        {
            new(Slate,0, 0,12, 26,11, 26,21, 0,27),
            new(Steel,0, 16,31, 24,18, 29,18, 16,36),
            new(Steel,0, 33,17, 38,17, 39,38, 36,33),
            new(Slate,0, 17,7, 76,7, 76,17, 17,20),
            new(Ivory,0, 23,6, 47,6, 47,15, 23,15),
            new(Aqua,0, 25,9, 35,9, 35,11.5f, 25,11.5f),
            new(Steel,0, 22,0, 26,0, 26,6, 22,6),
            new(Steel,0, 68,0, 72,0, 72,7, 68,7),
            new(Steel,0, 76,9, 91,9, 91,14, 76,14),
            new(Slate,0, 90,8, 100,8, 100,15, 90,15)
        };

        internal static readonly Panel[] Wisp =
        {
            new(Dark,7, 16,22, 39,22, 25,62, 4,62),
            new(Slate,7.5f, 17,29, 30,29, 21,56, 9,56),
            new(Aqua,8, 6,55, 27,55, 25,61, 4,61),
            new(Slate,7, 27,25, 55,25, 48,40, 26,40),
            new(Dark,7.5f, 34,28, 49,28, 45,36, 31,36),
            new(Dark,8, 0,10, 7,4, 80,4, 84,8, 84,22, 64,27, 9,27, 0,21),
            new(Steel,9, 71,7, 87,7, 87,19, 71,19),
            new(Dark,9.3f, 81,6, 90,6, 90,20, 81,20),
            new(Aqua,10, 1,10, 8,3, 65,3, 75,10, 65,19, 1,19),
            new(Ice,10.2f, 23,3, 62,3, 68,8, 57,16, 19,16),
            new(Dark,10.4f, 30,4, 35,4, 30,15, 25,15),
            new(Dark,10.4f, 39,4, 44,4, 39,15, 34,15),
            new(Slate,5, 9,0, 18,0, 18,4, 9,4),
            new(Aqua,3, 71,0, 76,0, 76,6, 71,6),
            new(Dark,7, -0.6f,11, 4,11, 4,18, -0.6f,18),
            new(Ice,4, -1,13, 1,13, 1,15, -1,15)
        };

        internal static readonly Panel[] Nova =
        {
            new(Slate,8, 0,15, 35,13, 35,26, 0,33),
            new(Dark,9, 0,14, 6,14, 6,34, 0,34),
            new(Dark,5, 30,23, 42,23, 33,45, 22,45),
            new(Slate,7, 47,24, 64,24, 70,43, 50,43),
            new(Purple,7.4f, 50,36, 67,36, 68,40, 51,40),
            new(Dark,9, 18,10, 103,10, 103,26, 92,32, 50,32, 18,24),
            new(Steel,6, 95,13, 121,13, 121,23, 95,23),
            new(Dark,9, 111,10, 128,10, 132,14, 132,24, 111,24),
            new(Amber,9.5f, 114,10, 118,10, 118,24, 114,24),
            new(Purple,11, 21,12, 28,6, 57,6, 65,13, 56,25, 27,25, 21,21),
            new(Lilac,11.3f, 30,7, 54,7, 58,11, 26,11),
            new(Dark,11.5f, 26,15, 50,15, 46,20, 26,20),
            new(Amber,11.7f, 29,16, 39,16, 37,19, 29,19),
            new(Slate,11, 59,13, 66,7, 98,7, 104,12, 104,25, 97,29, 59,29),
            new(Purple,11.4f, 67,8, 96,8, 100,12, 93,22, 63,22),
            new(Dark,11.6f, 73,9, 78,9, 72,21, 67,21),
            new(Dark,11.6f, 84,9, 89,9, 83,21, 78,21),
            new(Steel,5, 32,2, 56,2, 56,7, 32,7),
            new(Dark,6, 29,0, 59,0, 59,4, 29,4),
            new(Lilac,3, 28.7f,1, 30,1, 30,3, 28.7f,3),
            new(Amber,3, 94,4, 99,4, 99,8, 94,8)
        };

        internal static void Draw(Painter2D painter, ItemMark mark, Rect rect)
        {
            var panels = mark == ItemMark.Wisp ? Wisp : mark == ItemMark.Nova ? Nova : Standard;
            Vector2 size = mark == ItemMark.Wisp ? new(90,62) : mark == ItemMark.Nova ? new(132,45) : new(100,38);
            float scale = Mathf.Min((rect.width-6)/size.x, (rect.height-5)/size.y);
            Vector2 origin = rect.center - size * (.5f*scale);
            foreach (var panel in panels)
            {
                // Lift the dark surfaces so the outline stays visible over the HUD.
                painter.fillColor = panel.Tint == Dark ? new Color32(92,113,128,255) :
                    panel.Tint == Slate ? new Color32(157,180,190,255) :
                    panel.Tint == Steel ? new Color32(196,215,215,255) : panel.Tint;
                painter.BeginPath();
                painter.MoveTo(origin + panel.Points[0]*scale);
                for (int i=1;i<panel.Points.Length;i++) painter.LineTo(origin + panel.Points[i]*scale);
                painter.ClosePath();
                painter.Fill();
            }
        }
    }

    internal sealed class FieldModel
    {
        readonly MeshFilter filter;
        readonly Material material;
        Mesh wisp, nova;

        internal FieldModel(Transform parent)
        {
            var root = new GameObject("Field model", typeof(MeshFilter), typeof(MeshRenderer));
            root.layer = parent.gameObject.layer;
            root.transform.SetParent(parent,false);
            filter = root.GetComponent<MeshFilter>();
            material = new Material(Resources.Load<Shader>("PolarisFieldModel"));
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Show(FieldGear gear)
        {
            filter.gameObject.SetActive(gear != FieldGear.Carbine);
            if (gear == FieldGear.Wisp) filter.sharedMesh = wisp ??= Build("Wisp", FieldArt.Wisp,.0037f,.16f,.043f);
            if (gear == FieldGear.Nova) filter.sharedMesh = nova ??= Build("Nova", FieldArt.Nova,.0047f,.026f,.049f);
        }

        internal void Dispose()
        {
            Object.Destroy(material);
            if (wisp) Object.Destroy(wisp);
            if (nova) Object.Destroy(nova);
        }

        static Mesh Build(string name, FieldArt.Panel[] panels, float scale, float offset, float height)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var indices = new List<int>();
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            void Vertex(Vector3 point, Color tint)
            {
                indices.Add(vertices.Count);
                vertices.Add(point);
                colors.Add(linear ? tint.linear : tint);
            }
            void Triangle(Vector3 a, Vector3 b, Vector3 c, Color tint)
            {
                Vertex(a,tint); Vertex(b,tint); Vertex(c,tint);
            }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint)
            {
                Triangle(a,b,c,tint); Triangle(c,d,a,tint);
            }

            foreach (var panel in panels)
            {
                var points = panel.Points;
                var center = Vector2.zero;
                foreach (var point in points) center += point;
                center /= points.Length;
                Vector3 At(Vector2 point,float depth) =>
                    new(depth*scale,height-point.y*scale,offset+point.x*scale);
                Vector3 Inset(Vector2 point,int side)
                {
                    var delta = center-point;
                    return At(point+Vector2.ClampMagnitude(delta*.18f,.9f),side*panel.Depth);
                }
                float edge = panel.Depth*.81f;
                for (int i=0;i<points.Length;i++)
                {
                    var a=points[i]; var b=points[(i+1)%points.Length];
                    var normal = (b-a).normalized;
                    float shade = .76f + .27f*normal.x + .07f*normal.y;
                    Quad(At(a,-edge),At(a,edge),At(b,edge),At(b,-edge),panel.Tint*shade);
                    for (int side=-1;side<=1;side+=2)
                    {
                        var u=Inset(a,side); var v=Inset(b,side);
                        Quad(At(a,side*edge),u,v,At(b,side*edge),panel.Tint*(shade+.10f));
                        Triangle(At(center,side*panel.Depth),u,v,panel.Tint*.92f);
                    }
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
