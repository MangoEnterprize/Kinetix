using UnityEngine;
using UnityEngine.UI;

/// <summary>Generates radial edge streaks at runtime so no art asset is needed.</summary>
[RequireComponent(typeof(RawImage))]
public class SpeedLinesTexture : MonoBehaviour
{
    [SerializeField] private int size = 512;
    [SerializeField] private int streakCount = 180;
    [SerializeField, Range(0f, 1f)] private float density = 0.35f;
    [SerializeField, Range(0f, 1f)] private float clearRadius = 0.55f;
    [SerializeField] private Color tint = new Color(0.6f, 0.95f, 1f, 1f);
    [SerializeField] private float flickerRate = 18f;

    private RawImage image;
    private Texture2D texture;
    private float timer;

    private void Awake()
    {
        image = GetComponent<RawImage>();
        image.raycastTarget = false;
        texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp
        };

        float[] streaks = new float[streakCount];
        var random = new System.Random(7);
        for (int i = 0; i < streakCount; i++)
            streaks[i] = random.NextDouble() < density ? 0.35f + 0.65f * (float)random.NextDouble() : 0f;

        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float radius = Mathf.Sqrt(u * u + v * v);
                float angle = Mathf.Atan2(v, u) / (Mathf.PI * 2f) + 0.5f;
                int index = Mathf.Min((int)(angle * streakCount), streakCount - 1);
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(clearRadius, 1.2f, radius));

                Color color = tint;
                color.a = streaks[index] * edge;
                pixels[y * size + x] = color;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        image.texture = texture;
        image.color = Color.white;
    }

    private void Update()
    {
        // Mirror the image periodically for cheap motion.
        timer += Time.deltaTime;
        if (timer < 1f / Mathf.Max(1f, flickerRate)) return;
        timer = 0f;

        bool flipX = Random.value < 0.5f;
        bool flipY = Random.value < 0.5f;
        image.uvRect = new Rect(flipX ? 1f : 0f, flipY ? 1f : 0f, flipX ? -1f : 1f, flipY ? -1f : 1f);
    }

    private void OnDestroy()
    {
        if (texture != null) Destroy(texture);
    }
}
