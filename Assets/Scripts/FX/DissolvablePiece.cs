using System;
using System.Collections;
using UnityEngine;

// Dissolution d'un morceau coupé (Part 3). Bonus A1 (facultatif E5) : pas d'Update() à chaque image
// sur chaque morceau, une coroutine qui ne vit que pendant la dissolution ; elle est annulée par
// ResetForReuse et par la désactivation (retour au pool), et Finished n'est émis qu'une fois.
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
    Coroutine dissolving;
    bool startOnEnable;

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
        StopDissolve();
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
        StopDissolve();
        // Un objet inactif ne peut pas lancer de coroutine : la dissolution part à l'activation.
        if (isActiveAndEnabled) dissolving = StartCoroutine(Dissolve());
        else startOnEnable = true;
    }

    IEnumerator Dissolve()
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            yield return null;
            elapsed += Time.deltaTime;
            SetDissolve(Mathf.Min(elapsed / duration, 1f) * 1.05f);
        }
        dissolving = null;
        Finished?.Invoke(this);
    }

    void StopDissolve()
    {
        startOnEnable = false;
        if (dissolving == null) return;
        StopCoroutine(dissolving);
        dissolving = null;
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

    void OnEnable()
    {
        if (startOnEnable) StartDissolve();
    }

    void OnDisable() => dissolving = null; // Unity arrête les coroutines d'un objet désactivé

    void OnDestroy()
    {
        if (materials == null || strategy != Strategy.MaterialInstance) return;
        foreach (Material material in materials)
            Destroy(material);
    }
}
