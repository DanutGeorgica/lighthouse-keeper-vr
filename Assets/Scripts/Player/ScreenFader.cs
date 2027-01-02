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
    private bool leavingScene;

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
        // Would cancel the reload that waits for the fade out.
        if (leavingScene) return;
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(FadeRoutine(fadeOut, hold, fadeIn, whileBlack));
    }

    /// <summary>Fade to black and stay there (before a scene reload).</summary>
    public void FadeOut(float duration, Action whenBlack)
    {
        leavingScene = true;
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(FadeOutRoutine(duration, whenBlack));
    }

    /// <summary>Start black and fade in (after the scene has loaded).</summary>
    public void FadeIn(float duration)
    {
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(FadeInRoutine(duration));
    }

    private IEnumerator FadeOutRoutine(float duration, Action whenBlack)
    {
        yield return Animate(0f, 1f, duration);
        whenBlack?.Invoke();
    }

    private IEnumerator FadeInRoutine(float duration)
    {
        // The first frames after a load are slow and the fog hasn't settled yet: keep them black.
        SetAlpha(1f);
        for (int i = 0; i < 15; i++)
            yield return null;
        yield return new WaitForSecondsRealtime(0.3f);

        yield return Animate(1f, 0f, duration);
        running = null;
    }

    private IEnumerator FadeRoutine(float fadeOut, float hold, float fadeIn, Action whileBlack)
    {
        yield return Animate(0f, 1f, fadeOut);
        whileBlack?.Invoke();
        if (hold > 0f) yield return new WaitForSecondsRealtime(hold);
        yield return Animate(1f, 0f, fadeIn);
        running = null;
    }

    private IEnumerator Animate(float from, float to, float duration)
    {
        for (float t = 0f; t < duration; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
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
