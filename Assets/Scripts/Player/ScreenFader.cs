using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Fades the headset view to black and back, using a quad that sits just in front of the camera.
/// Put it on the Main Camera and give it a transparent unlit black material.
/// </summary>
public class ScreenFader : MonoBehaviour
{
    [SerializeField] private Material fadeMaterial;
    [SerializeField] private float distance = 0.06f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private Renderer quad;
    private MaterialPropertyBlock block;
    private Coroutine running;

    public bool IsFading => running != null;

    private void Awake()
    {
        var cam = GetComponent<Camera>();
        if (cam != null) distance = Mathf.Max(distance, cam.nearClipPlane + 0.01f);

        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "ScreenFadeQuad";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, distance);
        go.transform.localScale = Vector3.one * (distance * 6f);
        quad = go.GetComponent<Renderer>();
        quad.sharedMaterial = fadeMaterial;
        quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        quad.receiveShadows = false;
        block = new MaterialPropertyBlock();
        SetAlpha(0f);
    }

    /// <summary>Fade to black, run <paramref name="whileBlack"/>, hold, then fade back in.</summary>
    public void FadeThrough(float fadeOut, float hold, float fadeIn, Action whileBlack)
    {
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(FadeRoutine(fadeOut, hold, fadeIn, whileBlack));
    }

    private IEnumerator FadeRoutine(float fadeOut, float hold, float fadeIn, Action whileBlack)
    {
        yield return Animate(0f, 1f, fadeOut);
        whileBlack?.Invoke();
        if (hold > 0f) yield return new WaitForSeconds(hold);
        yield return Animate(1f, 0f, fadeIn);
        running = null;
    }

    private IEnumerator Animate(float from, float to, float duration)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            SetAlpha(Mathf.Lerp(from, to, t / duration));
            yield return null;
        }
        SetAlpha(to);
    }

    private void SetAlpha(float a)
    {
        if (quad == null) return;
        quad.enabled = a > 0.001f;
        block.SetColor(BaseColorId, new Color(0f, 0f, 0f, a));
        quad.SetPropertyBlock(block);
    }
}
