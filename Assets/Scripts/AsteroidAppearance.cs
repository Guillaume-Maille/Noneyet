using UnityEngine;

// Example of changing an asteroid based on its challenge form. Put it on each asteroid prefab.
// After the form is submitted (and after every edit) it can:
//
//   - Size:   make harder challenges bigger
//   - Models: show a different model per difficulty (e.g. smooth rock -> jagged, glowing rock)
//   - Colour: tint the asteroid along a gradient (easy -> hard)
//
// Use any mix of the three. To react to other answers (e.g. the title), copy this script and
// read data.Get("title") in OnFormDataChanged.
public class AsteroidAppearance : MonoBehaviour, IFormDataReceiver
{
    [Header("Which answer")]
    [SerializeField] private string fieldId = "difficulty";
    [SerializeField] private float minValue = 1f;
    [SerializeField] private float maxValue = 5f;

    [Header("Size")]
    [SerializeField] private bool changeSize = true;
    [Tooltip("Size multiplier at the easiest (x) and hardest (y) value. Applied on top of the random size from placing.")]
    [SerializeField] private Vector2 sizeRange = new Vector2(0.75f, 1.5f);

    [Header("Models (optional)")]
    [Tooltip("Child objects, easiest first. Only the one matching the difficulty is turned on.")]
    [SerializeField] private GameObject[] models;

    [Header("Colour (optional)")]
    [SerializeField] private Renderer[] renderersToTint;
    [SerializeField] private Gradient colourByValue;
    [Tooltip("The colour property of the material. HDRP Lit uses _BaseColor.")]
    [SerializeField] private string colourProperty = "_BaseColor";

    private Vector3 baseScale;
    private bool baseScaleSaved;
    private MaterialPropertyBlock block;

    public void OnFormDataChanged(ObjectFormData data)
    {
        if (!data.Has(fieldId)) return;

        // 0 at the easiest value, 1 at the hardest
        float t = Mathf.InverseLerp(minValue, maxValue, data.GetFloat(fieldId, minValue));

        if (changeSize)
        {
            // Saved the first time, after Manager has applied its random size.
            if (!baseScaleSaved)
            {
                baseScale = transform.localScale;
                baseScaleSaved = true;
            }
            transform.localScale = baseScale * Mathf.Lerp(sizeRange.x, sizeRange.y, t);
        }

        if (models != null && models.Length > 0)
        {
            int index = Mathf.Clamp(Mathf.RoundToInt(t * (models.Length - 1)), 0, models.Length - 1);
            for (int i = 0; i < models.Length; i++)
            {
                if (models[i] != null) models[i].SetActive(i == index);
            }
        }

        if (renderersToTint != null && renderersToTint.Length > 0 && colourByValue != null)
        {
            if (block == null) block = new MaterialPropertyBlock();
            Color colour = colourByValue.Evaluate(t);

            foreach (Renderer r in renderersToTint)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(colourProperty, colour);
                r.SetPropertyBlock(block);
            }
        }
    }
}
