using UnityEngine;

namespace Polaris
{
    internal sealed class SpellRing
    {
        const int Segments = 64;
        readonly LineRenderer line;
        readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();

        public static Color ColorFor(SpellEffect effect) => effect switch
        {
            SpellEffect.Ember => new Color(1f, 0.58f, 0.32f),
            SpellEffect.Frost => new Color(0.39f, 0.8f, 1f),
            _ => new Color(0.5f, 0.95f, 0.73f)
        };

        public SpellRing(FieldTrial trial, Transform parent, string name = "Spell ring")
        {
            line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = Segments;
            line.widthMultiplier = 0.065f;
            line.generateLightingData = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.sharedMaterial = trial.sampleCanister.GetComponent<Renderer>().sharedMaterial;
        }

        public void Hide() => line.enabled = false;

        public void Show(Vector3 position, float radius, SpellEffect effect) =>
            Show(position, radius, ColorFor(effect));

        public void Show(Vector3 position, float radius, Color color, bool followGround = false)
        {
            tint.SetColor("_BaseColor", color);
            tint.SetColor("_EmissionColor", color * 1.6f);
            line.SetPropertyBlock(tint);
            SetRadius(position, radius, followGround);
            line.enabled = true;
        }

        public void SetRadius(Vector3 position, float radius, bool followGround = false)
        {
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * (2 * Mathf.PI / Segments);
                Vector3 point = position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                if (followGround && UnityEngine.AI.NavMesh.SamplePosition(point, out var ground, 1.5f, UnityEngine.AI.NavMesh.AllAreas))
                    point.y = ground.position.y + 0.12f;
                line.SetPosition(i, point);
            }
        }
    }
}
