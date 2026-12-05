using System;
using UnityEngine;

[RequireComponent(typeof(MeshRenderer))]
public sealed class DissolvablePiece : MonoBehaviour
{
    public enum Strategy { MaterialInstance, PropertyBlock }

    static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [SerializeField] Strategy strategy;
    [SerializeField, Min(0.01f)] float duration = 0.4f;

    public event Action<DissolvablePiece> Finished;

    Renderer pieceRenderer;
    Material[] materials;
    MaterialPropertyBlock block;
    float elapsed;
    bool dissolving;

    public void Initialize(Material template, Strategy mode)
    {
        strategy = mode;
        pieceRenderer = GetComponent<Renderer>();
        if (strategy == Strategy.MaterialInstance)
            materials = new[] { new Material(template), new Material(template) };
        else
        {
            materials = new[] { template, template };
            block = new MaterialPropertyBlock();
        }
        pieceRenderer.sharedMaterials = materials;
    }

    public void ResetForReuse(Material surface, Material cap)
    {
        dissolving = false;
        elapsed = 0f;
        SetAppearance(surface, 0);
        SetAppearance(cap, 1);
        SetDissolve(0f);
    }

    void SetAppearance(Material source, int index)
    {
        Texture texture = source.mainTexture != null ? source.mainTexture : Texture2D.whiteTexture;
        if (block == null)
        {
            materials[index].SetTexture(BaseMapId, texture);
            materials[index].SetColor(BaseColorId, source.color);
            return;
        }

        pieceRenderer.GetPropertyBlock(block, index);
        block.SetTexture(BaseMapId, texture);
        block.SetColor(BaseColorId, source.color);
        pieceRenderer.SetPropertyBlock(block, index);
    }

    public void StartDissolve()
    {
        elapsed = 0f;
        dissolving = true;
    }

    void Update()
    {
        if (!dissolving) return;
        elapsed += Time.deltaTime;
        float progress = Mathf.Clamp01(elapsed / duration);
        SetDissolve(progress * 1.05f);
        if (progress < 1f) return;
        dissolving = false;
        Finished?.Invoke(this);
    }

    void SetDissolve(float value)
    {
        for (int i = 0; i < materials.Length; i++)
        {
            if (block == null)
                materials[i].SetFloat(DissolveId, value);
            else
            {
                pieceRenderer.GetPropertyBlock(block, i);
                block.SetFloat(DissolveId, value);
                pieceRenderer.SetPropertyBlock(block, i);
            }
        }
    }

    void OnDisable() => dissolving = false;

    void OnDestroy()
    {
        if (materials == null || strategy != Strategy.MaterialInstance) return;
        foreach (Material material in materials)
            Destroy(material);
    }
}
