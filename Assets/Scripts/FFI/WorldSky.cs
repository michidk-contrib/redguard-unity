using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

// Glide projection, palette and sun rules:
// https://michidk.github.io/redguard-preservation/engine/sky.html
internal sealed class WorldSky : IDisposable
{
    private readonly Material previous = RenderSettings.skybox;
    private readonly Material material;
    private Texture2D clouds, sun;

    private WorldSky(Shader shader)
    {
        material = new Material(shader) { name = "Redguard world sky" };
    }

    internal static WorldSky Load(FFIWorldStore.WorldData world)
    {
        if (string.IsNullOrEmpty(world.skyBoxBSI) && string.IsNullOrEmpty(world.sunImage))
            return null;

        if (SkyDisabled()) return null;

        var shader = Resources.Load<Shader>("WorldSky");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogWarning("Redguard world sky shader unavailable.");
            return null;
        }

        var sky = new WorldSky(shader);
        try
        {
            if (!string.IsNullOrEmpty(world.skyBoxBSI))
                sky.LoadClouds(world);
            if (!string.IsNullOrEmpty(world.sunImage))
                sky.LoadSun(world);

            if (sky.clouds == null && sky.sun == null)
            {
                sky.Dispose();
                return null;
            }

            sky.material.SetVector("_FogRgb", (Color)world.fogColor);
            RenderSettings.skybox = sky.material;
            return sky;
        }
        catch
        {
            sky.Dispose();
            throw;
        }
    }

    private static bool SkyDisabled()
    {
        string path = Path.Combine(Game.pathManager.GetRootFolder(), "SYSTEM.INI");
        if (!File.Exists(path)) return false;
        bool engine = false;
        foreach (string line in File.ReadLines(path))
        {
            string entry = line.Split(';')[0].Trim();
            if (entry.StartsWith("["))
                engine = entry.Equals("[xngine]", StringComparison.OrdinalIgnoreCase);
            if (!engine) continue;
            int separator = entry.IndexOf('=');
            if (separator > 0 && entry.Substring(0, separator).Trim().Equals("sky_disable", StringComparison.OrdinalIgnoreCase))
                return entry.Substring(separator + 1).Trim() == "1";
        }
        return false;
    }

    private static byte[] ReadAsset(string stem, string extension)
    {
        string path = FFIPathUtils.ResolveFile(Game.pathManager.GetArtFolder(), stem, extension);
        if (path == null)
            throw new FileNotFoundException(stem + extension);
        return File.ReadAllBytes(path);
    }

    private void LoadClouds(FFIWorldStore.WorldData world)
    {
        try
        {
            var image = new SkyImage(ReadAsset(world.skyBoxBSI, ".BSI"));
            clouds = image.CreateTexture(world.skyBoxBSI, ReadAsset(world.skyBoxBSI, ".COL"));
            material.SetTexture("_Clouds", clouds);
            material.SetVector("_Plane", new Vector4(world.skyLevel == 0 ? -3500 : world.skyLevel,
                world.skyScale == 0 ? 2000 : world.skyScale, image.Width, image.Height));

            float direction = new System.Random().Next(2048) * (2f * Mathf.PI / 2048f);
            float speed = (world.skySpeed & 255) / 16f;
            material.SetVector("_Motion", new Vector4(Mathf.Sin(direction) * speed,
                Mathf.Cos(direction) * speed, Time.time, 0));
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
        {
            Debug.LogWarning($"Cannot load sky {world.skyBoxBSI}: {ex.Message}");
        }
    }

    private void LoadSun(FFIWorldStore.WorldData world)
    {
        try
        {
            var image = new SkyImage(ReadAsset(world.sunImage, ".BSI"));
            sun = image.CreateTexture(world.sunImage);
            material.SetTexture("_Sun", sun);
            material.SetVector("_SunTint", (Color)world.sunTint);
            float scale = (world.sunScale == 0 ? 12800 : world.sunScale) / 100f * image.Scale;
            material.SetVector("_SunSize", new Vector4(image.Width * scale, image.Height * scale, 0, 0));
            material.SetVector("_SunCenter", SunCenter(world.sunAngle, world.sunSkew));
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
        {
            Debug.LogWarning($"Cannot load sun {world.sunImage}: {ex.Message}");
        }
    }

    internal static Vector3 SunCenter(int angle, int skew)
    {
        const float radians = 2f * Mathf.PI / 2048f;
        // The scene transform reverses the engine's downward Y axis.
        return new Vector3(-(int)(16000 * Mathf.Sin(angle * radians)),
            (int)(16000 * Mathf.Cos(angle * radians)), -(int)(16000 * Mathf.Sin(skew * radians)));
    }

    public void Dispose()
    {
        if (RenderSettings.skybox == material)
            RenderSettings.skybox = previous;
        Object.Destroy(material);
        Object.Destroy(clouds);
        Object.Destroy(sun);
    }
}
