using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Shows each skybox material in turn and labels it with its material, shader and texture names.
/// </summary>
public class SkyboxCycler : MonoBehaviour
{
    [SerializeField] Material[] skyboxes;
    [SerializeField] Text label;
    [SerializeField, Min(0.1f)] float secondsPerSkybox = 5f;

    [Tooltip("Optional. Turned slowly so more of each sky comes into view.")]
    [SerializeField] Transform cameraToTurn;
    [SerializeField] float cameraDegreesPerSecond = 4f;
    [Tooltip("Turn speed multiplier while Space is held.")]
    [SerializeField] float boostMultiplier = 3f;

    // Texture slots read by SineVFX's GalaxyMaterialSkybox shader.
    static readonly (string property, string title)[] TextureSlots =
    {
        ("_StarsTexture", "Stars"),
        ("_CloudsTexture", "Clouds"),
        ("_CloudsRamp", "Clouds ramp"),
        ("_DarkCloudsTexture", "Dark clouds"),
    };

    int index;
    float elapsed;

    void Start()
    {
        if (skyboxes == null || skyboxes.Length == 0)
        {
            Debug.LogWarning("SkyboxCycler has no skybox materials assigned.", this);
            enabled = false;
            return;
        }

        Show(0);
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;

        if (cameraToTurn != null)
        {
            bool boosting = keyboard != null && keyboard.spaceKey.isPressed;
            float speed = cameraDegreesPerSecond * (boosting ? boostMultiplier : 1f);
            cameraToTurn.Rotate(0f, speed * Time.deltaTime, 0f, Space.World);
        }

        // A = previous, D = next.
        int step = 0;
        if (keyboard != null)
        {
            if (keyboard.aKey.wasPressedThisFrame) step--;
            if (keyboard.dKey.wasPressedThisFrame) step++;
        }

        if (step != 0)
        {
            // A manual swap gets the full duration before auto-cycling resumes.
            elapsed = 0f;
            Step(step);
            return;
        }

        elapsed += Time.deltaTime;
        if (elapsed < secondsPerSkybox)
            return;

        elapsed -= secondsPerSkybox;
        Step(1);
    }

    void Step(int direction)
    {
        Show((index + direction + skyboxes.Length) % skyboxes.Length);
    }

    void Show(int newIndex)
    {
        index = newIndex;
        Material material = skyboxes[index];
        RenderSettings.skybox = material;

        if (label != null)
            label.text = Describe(material);
    }

    string Describe(Material material)
    {
        var text = new StringBuilder();
        text.AppendLine($"<b>{material.name}</b>  ({index + 1} / {skyboxes.Length})");
        text.Append($"Shader: {material.shader.name}");

        foreach (var (property, title) in TextureSlots)
        {
            if (!material.HasProperty(property))
                continue;

            Texture texture = material.GetTexture(property);
            if (texture != null)
                text.Append($"\n{title}: {texture.name}");
        }

        return text.ToString();
    }
}
