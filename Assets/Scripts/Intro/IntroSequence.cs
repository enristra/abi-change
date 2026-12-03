using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Opening sequence for the ABI.change pitch demo.
/// Inside a sunlit, overgrown stone tower the mascot wakes up, walks to the window,
/// takes a spyglass from its pocket and looks down at a glade reclaimed by nature,
/// then turns to the player and speaks in a visual novel dialogue box.
///
/// Poses are empty Transforms in the scene and every timing is a field, so the whole
/// sequence can be tuned from the Inspector. Camera shots are CinemachineCameras:
/// activating one makes the CinemachineBrain blend to it.
/// </summary>
[AddComponentMenu("ABI/Intro Sequence")]
public class IntroSequence : MonoBehaviour
{
    [Header("Mascot")]
    [Tooltip("Root of the mascot. Its pivot must be at the feet, facing +Z.")]
    public Transform mascot;
    public Transform poseLying;
    public Transform poseStanding;
    public Transform poseWindow;

    [Header("Spyglass (children of the mascot)")]
    public Transform spyglass;
    public Transform spyglassPocket;
    public Transform spyglassEye;

    [Header("Camera shots (CinemachineCamera GameObjects)")]
    public CinemachineBrain brain;
    public GameObject camBed;
    public GameObject camWindow;
    public GameObject camSpyglass;
    public GameObject camFront;

    [Header("UI")]
    public CanvasGroup fade;
    public CanvasGroup spyglassOverlay;
    [Tooltip("Round lens image inside the spyglass overlay. Its see-through mask is generated at runtime.")]
    public Image spyglassLens;
    public CanvasGroup dialogueGroup;
    public GameObject speakerPanel;
    public TMP_Text speakerText;
    public TMP_Text bodyText;
    public TMP_Text hintText;
    public CanvasGroup titleGroup;

    [Header("Dialogue")]
    [Tooltip("Leave empty to hide the name tag.")]
    public string speakerName = "";
    [TextArea(2, 5)]
    public string[] lines =
    {
        "I've been up here so long... help me get down!"
    };
    [Tooltip("Seconds per character for the typewriter effect.")]
    public float charDelay = 0.04f;

    [Header("Timings (seconds)")]
    public float fadeInTime = 2f;
    public float sleepTime = 2f;
    public float wakeUpTime = 0.8f;
    public float lookAroundTime = 1.4f;
    public int walkSteps = 7;
    public float stepTime = 0.3f;
    public float stepHeight = 0.1f;
    [Tooltip("Must match the Default Blend time on the CinemachineBrain.")]
    public float cameraBlendTime = 2.5f;
    public float takeSpyglassTime = 0.8f;
    public float spyglassViewTime = 3.5f;
    public float spyglassPanDegrees = 14f;
    public float turnTime = 0.7f;
    public float titleFadeTime = 1.5f;

    [Header("World trailer (seen through the spyglass)")]
    [Tooltip("Scene built by ABI > Build Trailer Scene. Leave empty to skip the trailer.")]
    public string trailerScene = "Trailer_World";
    public float spyglassZoomTime = 0.9f;
    public float spyglassZoomScale = 3.6f;

    [Header("Gentle camera push (metres forward)")]
    public float bedPush = 0.5f;
    public float frontPush = 0.5f;
    public float frontPushTime = 9f;

    Vector3 _baseScale;
    bool _talking;
    TrailerDirector _trailer;

    void Start()
    {
        _baseScale = mascot.localScale;

        SetShot(camBed);
        mascot.SetPositionAndRotation(poseLying.position, poseLying.rotation);
        PutSpyglassAway();

        SetupSpyglassLens();
        SetAlpha(fade, 1f);
        SetAlpha(spyglassOverlay, 0f);
        SetAlpha(dialogueGroup, 0f);
        SetAlpha(titleGroup, 0f);
        if (hintText != null) hintText.enabled = false;

        StartCoroutine(LoadTrailer());
        StartCoroutine(Run());
    }

    /// <summary>Loads the trailer scene in the background, far away from the tower.</summary>
    IEnumerator LoadTrailer()
    {
        if (string.IsNullOrEmpty(trailerScene)) yield break;
        if (!Application.CanStreamedLevelBeLoaded(trailerScene))
        {
            Debug.LogWarning("[ABI] Trailer scene '" + trailerScene + "' is not in the build settings. Run ABI > Build Trailer Scene.");
            yield break;
        }
        var op = SceneManager.LoadSceneAsync(trailerScene, LoadSceneMode.Additive);
        while (op != null && !op.isDone) yield return null;
        _trailer = Object.FindAnyObjectByType<TrailerDirector>();
    }

    IEnumerator Run()
    {
        // 1. Fade in on the sleeping mascot, seen from behind, with a slow push in.
        StartCoroutine(Push(camBed, bedPush, fadeInTime + sleepTime + wakeUpTime + lookAroundTime + 2f));
        StartCoroutine(Breathe(sleepTime + fadeInTime));
        yield return Fade(fade, 1f, 0f, fadeInTime);
        yield return new WaitForSeconds(sleepTime);

        // 2. Wake up: from lying on the bed to standing on it, then look around.
        yield return Squash(0.15f);
        yield return MoveTo(poseStanding.position, poseStanding.rotation, wakeUpTime, 0.5f);
        yield return LookAround();

        // 3. Hop off the bed and waddle to the window, back to the camera.
        Vector3 floor = new Vector3(poseStanding.position.x, poseWindow.position.y, poseStanding.position.z + 1.3f);
        yield return MoveTo(floor, poseWindow.rotation, 0.45f, 0.4f);
        yield return Squash(0.1f);
        yield return Walk(poseWindow.position, poseWindow.rotation);

        // 4. Over the shoulder: take the spyglass out of the pocket.
        SetShot(camWindow);
        yield return new WaitForSeconds(cameraBlendTime * 0.6f);
        yield return TakeSpyglass();
        yield return new WaitForSeconds(0.4f);

        // 5. Through the spyglass: the glade, butterflies, a slow pan.
        yield return Fade(fade, 0f, 1f, 0.25f);
        yield return CutTo(camSpyglass);
        SetAlpha(spyglassOverlay, 1f);
        StartCoroutine(Pan(camSpyglass, spyglassPanDegrees, spyglassViewTime + 0.5f));
        yield return Fade(fade, 1f, 0f, 0.4f);
        yield return new WaitForSeconds(spyglassViewTime);

        // 6. The circle zooms to full screen and the world trailer plays.
        yield return Fade(fade, 0f, 1f, 0.25f);
        if (_trailer != null)
        {
            yield return WithCut(() => { SetShot(null); _trailer.Begin(); });
            yield return Fade(fade, 1f, 0f, 0.3f);
            StartCoroutine(ZoomSpyglass());
            yield return _trailer.Play();
            yield return Fade(fade, 0f, 1f, 0.6f);
            _trailer.Stop();
        }
        ResetSpyglassOverlay();

        // 7. Back inside, facing the mascot, which lowers the spyglass and turns around.
        PutSpyglassAway();
        yield return CutTo(camFront);
        StartCoroutine(Push(camFront, frontPush, frontPushTime));
        yield return Fade(fade, 1f, 0f, 0.4f);
        yield return new WaitForSeconds(0.4f);
        Quaternion facePlayer = poseWindow.rotation * Quaternion.Euler(0f, 180f, 0f);
        yield return MoveTo(poseWindow.position, facePlayer, turnTime, 0.2f);
        yield return Squash(0.12f);
        yield return new WaitForSeconds(0.3f);

        // 8. Visual novel dialogue.
        yield return Dialogue();

        // 9. Title card.
        yield return Fade(fade, 0f, 1f, titleFadeTime);
        yield return Fade(titleGroup, 0f, 1f, titleFadeTime);
    }

    // ---------- Dialogue ----------

    IEnumerator Dialogue()
    {
        bool hasName = !string.IsNullOrEmpty(speakerName);
        if (speakerPanel != null) speakerPanel.SetActive(hasName);
        if (speakerText != null) speakerText.text = speakerName;
        bodyText.text = "";
        yield return Fade(dialogueGroup, 0f, 1f, 0.3f);

        StartCoroutine(TalkBob());

        foreach (string line in lines)
        {
            bodyText.text = line;
            bodyText.maxVisibleCharacters = 0;
            if (hintText != null) hintText.enabled = false;

            _talking = true;
            for (int i = 1; i <= line.Length; i++)
            {
                bodyText.maxVisibleCharacters = i;
                float t = 0f;
                while (t < charDelay)
                {
                    if (AdvancePressed()) { i = line.Length; break; }
                    t += Time.deltaTime;
                    yield return null;
                }
            }
            bodyText.maxVisibleCharacters = int.MaxValue;
            _talking = false;

            if (hintText != null) hintText.enabled = true;
            yield return null; // don't reuse the press that skipped the typewriter
            while (!AdvancePressed()) yield return null;
        }

        _talking = false;
        if (hintText != null) hintText.enabled = false;
        yield return Fade(dialogueGroup, 1f, 0f, 0.3f);
    }

    static bool AdvancePressed()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) return true;
        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame) return true;
        var pad = Gamepad.current;
        return pad != null && pad.buttonSouth.wasPressedThisFrame;
    }

    // ---------- Spyglass ----------

    /// <summary>Builds the lens mask in memory: black outside, see-through circle inside.</summary>
    void SetupSpyglassLens()
    {
        if (spyglassLens == null && spyglassOverlay != null)
        {
            var lensTransform = spyglassOverlay.transform.Find("Lens");
            if (lensTransform != null) spyglassLens = lensTransform.GetComponent<Image>();
        }
        if (spyglassLens == null) return;

        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 0.98f, d));
            pixels[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255f));
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        spyglassLens.sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        spyglassLens.color = Color.white;
    }

    void PutSpyglassAway()
    {
        if (spyglass == null) return;
        spyglass.gameObject.SetActive(false);
        if (spyglassPocket != null)
            spyglass.SetLocalPositionAndRotation(spyglassPocket.localPosition, spyglassPocket.localRotation);
    }

    IEnumerator TakeSpyglass()
    {
        if (spyglass == null || spyglassPocket == null || spyglassEye == null) yield break;
        spyglass.SetLocalPositionAndRotation(spyglassPocket.localPosition, spyglassPocket.localRotation);
        spyglass.gameObject.SetActive(true);

        // Pull it out of the pocket (up), then raise it to the eye.
        Vector3 pulled = spyglassPocket.localPosition + Vector3.up * 0.15f;
        yield return MoveLocal(spyglass, pulled, spyglassPocket.localRotation, takeSpyglassTime * 0.4f);
        yield return MoveLocal(spyglass, spyglassEye.localPosition, spyglassEye.localRotation, takeSpyglassTime * 0.6f);
        yield return Squash(0.1f);
    }

    static IEnumerator MoveLocal(Transform target, Vector3 pos, Quaternion rot, float duration)
    {
        Vector3 p0 = target.localPosition;
        Quaternion r0 = target.localRotation;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            target.SetLocalPositionAndRotation(Vector3.Lerp(p0, pos, k), Quaternion.Slerp(r0, rot, k));
            yield return null;
        }
        target.SetLocalPositionAndRotation(pos, rot);
    }

    // ---------- Mascot motion ----------

    IEnumerator MoveTo(Vector3 targetPos, Quaternion targetRot, float duration, float arcHeight)
    {
        Vector3 startPos = mascot.position;
        Quaternion startRot = mascot.rotation;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            Vector3 p = Vector3.Lerp(startPos, targetPos, k);
            p.y += Mathf.Sin(k * Mathf.PI) * arcHeight;
            mascot.SetPositionAndRotation(p, Quaternion.Slerp(startRot, targetRot, k));
            yield return null;
        }
        mascot.SetPositionAndRotation(targetPos, targetRot);
    }

    IEnumerator Walk(Vector3 targetPos, Quaternion targetRot)
    {
        Vector3 start = mascot.position;
        Quaternion startRot = mascot.rotation;
        for (int i = 1; i <= walkSteps; i++)
        {
            float k = (float)i / walkSteps;
            // waddle: rock left and right on every step
            Quaternion rock = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 6f : -6f));
            Quaternion rot = Quaternion.Slerp(startRot, targetRot, k) * (i == walkSteps ? Quaternion.identity : rock);
            yield return MoveTo(Vector3.Lerp(start, targetPos, k), rot, stepTime, stepHeight);
        }
    }

    IEnumerator LookAround()
    {
        Quaternion baseRot = mascot.rotation;
        float third = lookAroundTime / 3f;
        yield return Rotate(baseRot, baseRot * Quaternion.Euler(0f, -30f, 0f), third);
        yield return Rotate(mascot.rotation, baseRot * Quaternion.Euler(0f, 30f, 0f), third);
        yield return Rotate(mascot.rotation, baseRot, third);
    }

    IEnumerator Rotate(Quaternion from, Quaternion to, float duration)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            mascot.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration));
            yield return null;
        }
        mascot.rotation = to;
    }

    IEnumerator Squash(float duration)
    {
        Vector3 squashed = new Vector3(_baseScale.x * 1.12f, _baseScale.y * 0.88f, _baseScale.z * 1.12f);
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            mascot.localScale = Vector3.Lerp(_baseScale, squashed, Mathf.Sin(t / duration * Mathf.PI));
            yield return null;
        }
        mascot.localScale = _baseScale;
    }

    IEnumerator Breathe(float duration)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float s = 1f + Mathf.Sin(t * 2.5f) * 0.04f;
            mascot.localScale = new Vector3(_baseScale.x * s, _baseScale.y, _baseScale.z * s);
            yield return null;
        }
        mascot.localScale = _baseScale;
    }

    IEnumerator TalkBob()
    {
        float t = 0f;
        while (dialogueGroup.alpha > 0f || _talking)
        {
            if (_talking)
            {
                t += Time.deltaTime;
                float s = 1f + Mathf.Abs(Mathf.Sin(t * 14f)) * 0.05f;
                mascot.localScale = new Vector3(_baseScale.x, _baseScale.y * s, _baseScale.z);
            }
            else
            {
                mascot.localScale = Vector3.Lerp(mascot.localScale, _baseScale, Time.deltaTime * 10f);
            }
            yield return null;
        }
        mascot.localScale = _baseScale;
    }

    // ---------- Camera ----------

    void SetShot(GameObject shot)
    {
        foreach (var cam in new[] { camBed, camWindow, camSpyglass, camFront })
        {
            if (cam != null) cam.SetActive(cam == shot);
        }
    }

    /// <summary>Switches shot with no blend (used behind a quick fade).</summary>
    IEnumerator CutTo(GameObject shot)
    {
        return WithCut(() => SetShot(shot));
    }

    /// <summary>Runs a camera change with the brain set to cut instead of blend.</summary>
    IEnumerator WithCut(System.Action change)
    {
        if (brain == null) { change(); yield break; }
        var previous = brain.DefaultBlend;
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
        change();
        yield return null;
        yield return null;
        brain.DefaultBlend = previous;
    }

    /// <summary>The spyglass circle grows until it fills the screen, then disappears.</summary>
    IEnumerator ZoomSpyglass()
    {
        if (spyglassOverlay == null) yield break;
        var rt = (RectTransform)spyglassOverlay.transform;
        for (float t = 0f; t < spyglassZoomTime; t += Time.deltaTime)
        {
            float k = t / spyglassZoomTime;
            rt.localScale = Vector3.one * Mathf.Lerp(1f, spyglassZoomScale, k * k);
            yield return null;
        }
        ResetSpyglassOverlay();
    }

    void ResetSpyglassOverlay()
    {
        if (spyglassOverlay == null) return;
        spyglassOverlay.alpha = 0f;
        spyglassOverlay.transform.localScale = Vector3.one;
    }

    /// <summary>Gentle dolly forward of a shot.</summary>
    static IEnumerator Push(GameObject shot, float distance, float duration)
    {
        if (shot == null || duration <= 0f) yield break;
        Transform t = shot.transform;
        Vector3 start = t.position;
        Vector3 end = start + t.forward * distance;
        for (float e = 0f; e < duration; e += Time.deltaTime)
        {
            t.position = Vector3.Lerp(start, end, Mathf.SmoothStep(0f, 1f, e / duration));
            yield return null;
        }
        t.position = end;
    }

    /// <summary>Slow pan of a shot, as if looking around through the spyglass.</summary>
    static IEnumerator Pan(GameObject shot, float degrees, float duration)
    {
        if (shot == null || duration <= 0f) yield break;
        Transform t = shot.transform;
        Quaternion start = t.rotation * Quaternion.Euler(0f, -degrees * 0.5f, 0f);
        Quaternion end = t.rotation * Quaternion.Euler(0f, degrees * 0.5f, 0f);
        for (float e = 0f; e < duration; e += Time.deltaTime)
        {
            t.rotation = Quaternion.Slerp(start, end, Mathf.SmoothStep(0f, 1f, e / duration));
            yield return null;
        }
        t.rotation = end;
    }

    // ---------- UI helpers ----------

    static IEnumerator Fade(CanvasGroup group, float from, float to, float duration)
    {
        if (group == null) yield break;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            group.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        group.alpha = to;
    }

    static void SetAlpha(CanvasGroup group, float alpha)
    {
        if (group != null) group.alpha = alpha;
    }
}
