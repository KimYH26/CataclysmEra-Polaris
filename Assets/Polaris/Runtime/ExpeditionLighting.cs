using UnityEngine;

namespace Polaris
{
    public enum ExpeditionTime { Day, Night }

    // Reuse the existing directional light and canopy cookie for moonlight.
    // Capture the authored daylight once so repeated switches never compound changes.
    internal sealed class ExpeditionLighting
    {
        readonly Light sun;
        readonly Camera view;
        readonly Renderer shafts, dust;
        readonly Color light, sky, horizon, ground, fog, background;
        readonly float intensity, fogStart, fogEnd, reflection;
        readonly bool showShafts, showDust;
        readonly Material daySky;
        readonly CameraClearFlags dayClear;
        Material nightSky;
        Light flashlight;
        public bool FlashlightOn => flashlight && flashlight.isActiveAndEnabled;

        public void SetFlashlight(bool on)
        {
            if (!flashlight)
            {
                if (!on) return;
                // Follow the view without a per-frame script. Only allocate on first use.
                var lamp = new GameObject("Expedition flashlight");
                lamp.transform.SetParent(view.transform, false);
                lamp.transform.localPosition = new Vector3(-0.08f, 0.12f, 0.14f);
                flashlight = lamp.AddComponent<Light>();
                flashlight.type = LightType.Spot;
                flashlight.color = new Color(1f, 0.95f, 0.84f);
                flashlight.range = 20f;
                flashlight.spotAngle = 54f;
                flashlight.innerSpotAngle = 19f;
                flashlight.intensity = 54f;
                flashlight.shadows = LightShadows.None;
            }
            flashlight.gameObject.SetActive(on);
        }

        public ExpeditionLighting(Transform basin, Camera view)
        {
            this.view = view;
            sun = RenderSettings.sun;
            shafts = basin.Find("Canopy sun shafts").GetComponent<Renderer>();
            dust = basin.Find("Sunlit dust").GetComponent<Renderer>();
            showShafts = shafts.enabled;
            showDust = dust.enabled;
            light = sun.color;
            intensity = sun.intensity;
            sky = RenderSettings.ambientSkyColor;
            horizon = RenderSettings.ambientEquatorColor;
            ground = RenderSettings.ambientGroundColor;
            reflection = RenderSettings.reflectionIntensity;
            fog = RenderSettings.fogColor;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
            background = view.backgroundColor;
            daySky = RenderSettings.skybox;
            dayClear = view.clearFlags;
        }

        public void Apply(ExpeditionTime time)
        {
            bool night = time == ExpeditionTime.Night;
            if (night && !nightSky)
                nightSky = new Material(Resources.Load<Shader>("PolarisNightSky"));
            RenderSettings.skybox = night ? nightSky : daySky;
            view.clearFlags = night ? CameraClearFlags.Skybox : dayClear;
            sun.color = night ? new Color(0.58f,0.74f,1f) : light;
            sun.intensity = night ? 0.68f : intensity;
            RenderSettings.ambientSkyColor = night ? new Color(0.32f,0.42f,0.60f) : sky;
            RenderSettings.ambientEquatorColor = night ? new Color(0.24f,0.31f,0.44f) : horizon;
            RenderSettings.ambientGroundColor = night ? new Color(0.16f,0.19f,0.26f) : ground;
            RenderSettings.reflectionIntensity = night ? 0.15f : reflection;
            RenderSettings.fogColor = night ? new Color(0.095f,0.145f,0.235f) : fog;
            RenderSettings.fogStartDistance = night ? 6f : fogStart;
            RenderSettings.fogEndDistance = night ? 64f : fogEnd;
            // Skip drawing the expanded forest beyond the fully opaque fog.
            view.farClipPlane = RenderSettings.fogEndDistance + 12f;
            view.backgroundColor = night ? new Color(0.065f,0.105f,0.19f) : background;
            shafts.enabled = !night && showShafts;
            dust.enabled = !night && showDust;
        }

        public void Release()
        {
            if (flashlight) Object.Destroy(flashlight.gameObject);
            if (!nightSky) return;
            if (RenderSettings.skybox == nightSky) RenderSettings.skybox = daySky;
            Object.Destroy(nightSky);
        }
    }
}
