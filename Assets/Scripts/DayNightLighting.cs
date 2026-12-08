using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Light))]
public sealed class DayNightLighting : MonoBehaviour
{
    static readonly int Exposure = Shader.PropertyToID("_Exposure");
    static readonly Color TwilightSun = new Color(1f, 0.62f, 0.38f);
    static readonly Color Moonlight = new Color(0.52f, 0.64f, 0.90f);
    static readonly Color NightFog = new Color(0.06f, 0.08f, 0.13f);

    Light sun;
    Material originalSky;
    Material runtimeSky;
    Quaternion originalRotation;
    Color daytimeSunColor;
    Color daytimeFog;
    float daytimeIntensity;
    float daytimeShadowStrength;
    float daytimeAmbient;
    float daytimeReflections;
    float daytimeSkyExposure;
    float noonAzimuth;

    void OnEnable()
    {
        sun = GetComponent<Light>();
        originalRotation = sun.transform.rotation;
        daytimeSunColor = sun.color;
        daytimeIntensity = sun.intensity;
        daytimeShadowStrength = sun.shadowStrength;
        noonAzimuth = sun.transform.eulerAngles.y;

        daytimeFog = RenderSettings.fogColor;
        daytimeAmbient = RenderSettings.ambientIntensity;
        daytimeReflections = RenderSettings.reflectionIntensity;
        originalSky = RenderSettings.skybox;
        if (originalSky != null && originalSky.HasProperty(Exposure))
        {
            runtimeSky = new Material(originalSky);
            daytimeSkyExposure = runtimeSky.GetFloat(Exposure);
            RenderSettings.skybox = runtimeSky;
        }
    }

    void LateUpdate()
    {
        var clock = GameClock.Instance;
        if (clock == null || clock.gameObject.scene != gameObject.scene) return;

        float hour = Mathf.Repeat(clock.TotalMinutes / 60f, 24f);
        float elevation = Mathf.Sin((hour - 6f) * Mathf.PI / 12f) * 65f;
        float daylight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-9f, 26f, elevation));
        float warmth = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 34f, elevation));
        float sunAzimuth = noonAzimuth + (hour - 12f) * 13f;
        float moonAzimuth = noonAzimuth + 45f;
        sun.transform.rotation = Quaternion.Euler(
            Mathf.Lerp(38f, Mathf.Max(0f, elevation), daylight),
            Mathf.Lerp(moonAzimuth, sunAzimuth, daylight), 0f);
        sun.color = Color.Lerp(Moonlight, Color.Lerp(daytimeSunColor, TwilightSun, warmth), daylight);
        sun.intensity = daytimeIntensity * Mathf.Lerp(0.12f, 1f, daylight);
        sun.shadowStrength = daytimeShadowStrength * Mathf.Lerp(0.22f, 1f, daylight);

        RenderSettings.fogColor = Color.Lerp(NightFog, daytimeFog, daylight);
        RenderSettings.ambientIntensity = daytimeAmbient * Mathf.Lerp(0.20f, 1f, daylight);
        RenderSettings.reflectionIntensity = daytimeReflections * Mathf.Lerp(0.22f, 1f, daylight);
        if (runtimeSky != null)
            runtimeSky.SetFloat(Exposure, daytimeSkyExposure * Mathf.Lerp(0.055f, 1f, daylight));
    }

    void OnDisable()
    {
        sun.transform.rotation = originalRotation;
        sun.color = daytimeSunColor;
        sun.intensity = daytimeIntensity;
        sun.shadowStrength = daytimeShadowStrength;

        if (gameObject.scene == SceneManager.GetActiveScene())
        {
            RenderSettings.fogColor = daytimeFog;
            RenderSettings.ambientIntensity = daytimeAmbient;
            RenderSettings.reflectionIntensity = daytimeReflections;
            if (runtimeSky != null && RenderSettings.skybox == runtimeSky)
                RenderSettings.skybox = originalSky;
        }

        if (runtimeSky != null) Destroy(runtimeSky);
    }
}
