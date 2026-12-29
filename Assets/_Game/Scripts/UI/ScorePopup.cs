using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Tuning for the world-space score popups ("+10", "3x+10", "+1UP").</summary>
[Serializable]
public class ScorePopupSettings
{
    [Header("Text")]
    [Tooltip("TextMeshPro (3D) font size. World units: ~10 = 1 unit tall.")]
    public float fontSize = 20f;
    public string sortingLayerName = "World_UI";
    public int sortingOrder = 10;

    [Header("Scale per combo")]
    [Tooltip("Scale of a single kill (combo 1).")]
    public float baseScale = 1f;
    [Tooltip("Extra scale added for each kill after the first one by the same shot.")]
    public float scalePerCombo = 0.35f;
    public float maxScale = 3f;
    public float oneUpScale = 1.8f;
    public Vector3 playerPopupOffset = new Vector3(0f, 3f, 0f);

    [Header("Animation")]
    public float popDuration = 0.35f;
    [Tooltip("Scale over the pop (0..1 time). Going above 1 gives the overshoot \"punch\".")]
    public AnimationCurve popCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 4f),
        new Keyframe(0.6f, 1.25f),
        new Keyframe(1f, 1f));
    public float holdDuration = 0.6f;
    public float fadeDuration = 0.4f;
    [Tooltip("How far (world units) the popup drifts up over its whole lifetime.")]
    public float riseDistance = 1.5f;

    [Header("Combo (the combo itself is counted and scored by GameMode)")]
    [Tooltip("A kill closer than this (world units) to the shot's popup still on screen updates that popup " +
             "instead of spawning another one on top of it.")]
    public float mergeRadius = 2.5f;

    [Header("Particles (optional)")]
    [Tooltip("Particle System emitted at the hit point, in the player's color. Leave empty for text only.")]
    public ParticleSystem burstPrefab;
    public int burstBaseCount = 6;
    public int burstCountPerCombo = 4;

    public float GetComboScale(int combo) =>
        Mathf.Min(baseScale + scalePerCombo * Mathf.Max(0, combo - 1), maxScale);
}

/// <summary>A single world-space popup. Pooled and driven by <see cref="ScorePopupSpawner"/>.</summary>
public class ScorePopup : MonoBehaviour
{
    private static int _nextSpawnId;

    private TextMeshPro _text;
    private ScorePopupSettings _settings;
    private Vector3 _startPosition;
    private float _fromScale;
    private float _targetScale;
    private float _elapsed;
    private Action<ScorePopup> _onFinished;

    /// <summary>Changes every time the popup is (re)used from the pool, so old references can tell it's no longer theirs.</summary>
    public int SpawnId { get; private set; }
    public Vector3 Position => _startPosition;

    public bool IsShowing(int spawnId) => this != null && gameObject.activeSelf && SpawnId == spawnId;

    private float TotalDuration => _settings.popDuration + _settings.holdDuration + _settings.fadeDuration;

    public void Init(TMP_FontAsset font, Material fontMaterial)
    {
        _text = gameObject.AddComponent<TextMeshPro>();
        _text.alignment = TextAlignmentOptions.Center;
        _text.textWrappingMode = TextWrappingModes.NoWrap;
        _text.richText = true;

        if (font != null) _text.font = font;
        if (fontMaterial != null) _text.fontSharedMaterial = fontMaterial;
    }

    public void Play(string text, Vector3 position, Color color, float scale, ScorePopupSettings settings,
        Action<ScorePopup> onFinished)
    {
        SpawnId = ++_nextSpawnId;
        _settings = settings;
        _onFinished = onFinished;
        _startPosition = position;
        _fromScale = 0f;
        _targetScale = scale;
        _elapsed = 0f;

        _text.text = text;
        _text.color = color;
        _text.alpha = 1f;
        _text.fontSize = settings.fontSize;
        _text.sortingLayerID = SortingLayer.NameToID(settings.sortingLayerName);
        _text.sortingOrder = settings.sortingOrder;

        transform.position = position;
        transform.localScale = Vector3.zero;
        gameObject.SetActive(true);
    }

    /// <summary>
    /// Reuses a popup that is still on screen: new text, punches from its current size to the new one,
    /// moves to the given position and restarts its lifetime.
    /// </summary>
    public void Refresh(string text, Vector3 position, float scale)
    {
        _fromScale = transform.localScale.x;
        _targetScale = scale;
        _startPosition = position;
        _elapsed = 0f;

        _text.text = text;
        _text.alpha = 1f;
        transform.position = position;
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;

        float total = TotalDuration;
        if (_elapsed >= total)
        {
            gameObject.SetActive(false);
            _onFinished?.Invoke(this);
            return;
        }

        // Pop (scale with overshoot)
        float popT = _settings.popDuration > 0f ? Mathf.Clamp01(_elapsed / _settings.popDuration) : 1f;
        transform.localScale = Vector3.one * Mathf.LerpUnclamped(_fromScale, _targetScale, _settings.popCurve.Evaluate(popT));

        // Drift up (ease out)
        float lifeT = _elapsed / total;
        transform.position = _startPosition + Vector3.up * (_settings.riseDistance * (1f - (1f - lifeT) * (1f - lifeT)));

        // Fade at the end
        float fadeStart = _settings.popDuration + _settings.holdDuration;
        if (_elapsed > fadeStart && _settings.fadeDuration > 0f)
            _text.alpha = 1f - Mathf.Clamp01((_elapsed - fadeStart) / _settings.fadeDuration);
    }
}

/// <summary>
/// Spawns pooled <see cref="ScorePopup"/>s in the world (not on any canvas), plus an optional particle burst.
/// The pool lives under a root object in the active scene and resets itself when the scene is unloaded.
/// </summary>
public static class ScorePopupSpawner
{
    private static Transform _root;
    private static readonly Stack<ScorePopup> Pool = new Stack<ScorePopup>();
    private static readonly Dictionary<ParticleSystem, ParticleSystem> BurstInstances = new Dictionary<ParticleSystem, ParticleSystem>();
    private static readonly Action<ScorePopup> ReturnToPool = popup => Pool.Push(popup);

    public static ScorePopup Spawn(string text, Vector3 position, Color color, float scale, ScorePopupSettings settings,
        TMP_FontAsset font, Material fontMaterial, int burstCount = 0)
    {
        EnsureRoot();

        ScorePopup popup = null;
        while (Pool.Count > 0 && popup == null)
            popup = Pool.Pop();

        if (popup == null)
        {
            var go = new GameObject("ScorePopup");
            go.transform.SetParent(_root, false);
            popup = go.AddComponent<ScorePopup>();
            popup.Init(font, fontMaterial);
        }

        position.z = 0f;
        popup.Play(text, position, color, scale, settings, ReturnToPool);

        EmitBurst(settings, position, color, burstCount);

        return popup;
    }

    /// <summary>Emits the settings' burst particles (if any) at the position, in the given color.</summary>
    public static void EmitBurst(ScorePopupSettings settings, Vector3 position, Color color, int count)
    {
        if (settings.burstPrefab == null || count <= 0) return;

        EnsureRoot();
        position.z = 0f;

        ParticleSystem prefab = settings.burstPrefab;
        if (!BurstInstances.TryGetValue(prefab, out ParticleSystem burst) || burst == null)
        {
            // One shared instance per prefab, simulating in world space, so each Emit stays where it was spawned.
            burst = UnityEngine.Object.Instantiate(prefab, _root);
            var main = burst.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            burst.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            BurstInstances[prefab] = burst;
        }

        var emitParams = new ParticleSystem.EmitParams
        {
            position = position,
            applyShapeToPosition = true,
            startColor = color
        };
        burst.Emit(emitParams, count);
    }

    private static void EnsureRoot()
    {
        if (_root != null) return;

        // The previous root went away with its scene: its popups/bursts are destroyed too.
        Pool.Clear();
        BurstInstances.Clear();
        _root = new GameObject("[ScorePopups]").transform;
    }
}
