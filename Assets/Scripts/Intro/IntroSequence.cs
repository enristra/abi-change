using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Opening sequence for the ABI.change pitch demo.
/// The mascot wakes up with its back to the camera, walks to the window,
/// discovers the huge world outside, turns around and explains the rules.
///
/// Every pose is an empty Transform in the scene and every timing is a field,
/// so the whole sequence can be tuned from the Inspector without touching code.
/// Camera shots are CinemachineCameras: activating one makes the CinemachineBrain
/// blend to it (blend time is set on the brain, on the Main Camera).
/// </summary>
[AddComponentMenu("ABI/Intro Sequence")]
public class IntroSequence : MonoBehaviour
{
    [Header("Mascot")]
    [Tooltip("Root of the mascot. Its pivot must be at the feet. Swap the model by replacing its child.")]
    public Transform mascot;
    public Transform poseLying;
    public Transform poseStanding;
    public Transform poseWindow;

    [Header("Camera shots (CinemachineCamera GameObjects)")]
    public GameObject camBed;
    public GameObject camWindow;
    public GameObject camWorld;
    public GameObject camFront;

    [Header("UI")]
    public CanvasGroup fade;
    public CanvasGroup dialogueGroup;
    public TMP_Text speakerText;
    public TMP_Text bodyText;
    public TMP_Text hintText;
    public CanvasGroup titleGroup;

    [Header("Monologue")]
    public string speakerName = "Mascotte";
    [TextArea(2, 5)]
    public string[] lines =
    {
        "Mmh... che dormita.",
        "Ehi! Sì, dico proprio a te. Hai visto là fuori? Il mondo è ENORME.",
        "[Regola 1: scrivi qui la prima regola del gioco]",
        "[Regola 2: scrivi qui la seconda regola]",
        "[Regola 3: scrivi qui la terza regola]",
        "Allora, sei pronto? Andiamo!"
    };
    [Tooltip("Seconds per character for the typewriter effect.")]
    public float charDelay = 0.035f;

    [Header("Timings (seconds)")]
    public float fadeInTime = 2f;
    public float sleepTime = 2f;
    public float wakeUpTime = 0.8f;
    public float lookAroundTime = 1.4f;
    public float hopTime = 0.35f;
    public float hopHeight = 0.35f;
    [Tooltip("Must match the Default Blend time on the CinemachineBrain.")]
    public float cameraBlendTime = 2.5f;
    public float windowHoldTime = 1.2f;
    public float worldHoldTime = 3f;
    public float turnTime = 0.7f;
    public float titleFadeTime = 1.5f;

    Vector3 _baseScale;
    bool _talking;

    void Start()
    {
        _baseScale = mascot.localScale;

        SetShot(camBed);
        SetPose(poseLying);

        SetAlpha(fade, 1f);
        SetAlpha(dialogueGroup, 0f);
        SetAlpha(titleGroup, 0f);
        if (hintText != null) hintText.enabled = false;

        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        // 1. Fade in on the sleeping mascot, seen from behind.
        StartCoroutine(Breathe(sleepTime + fadeInTime));
        yield return Fade(fade, 1f, 0f, fadeInTime);
        yield return new WaitForSeconds(sleepTime);

        // 2. Wake up: from lying on the bed to standing on it.
        yield return Squash(0.15f);
        yield return MoveTo(poseStanding.position, poseStanding.rotation, wakeUpTime, hopHeight * 1.5f);
        yield return LookAround();

        // 3. Hop off the bed and walk to the window, back to the camera.
        Vector3 floor = new Vector3(poseStanding.position.x, poseWindow.position.y, poseStanding.position.z + 1.3f);
        yield return MoveTo(floor, poseWindow.rotation, hopTime * 1.3f, hopHeight * 1.2f);
        yield return HopsTo(poseWindow.position, poseWindow.rotation, 4);

        // 4. Over the shoulder, then out of the window: the world is huge.
        SetShot(camWindow);
        yield return new WaitForSeconds(cameraBlendTime + windowHoldTime);
        SetShot(camWorld);
        yield return new WaitForSeconds(cameraBlendTime + worldHoldTime);

        // 5. Back inside, facing the mascot, which turns around to the player.
        SetShot(camFront);
        yield return new WaitForSeconds(cameraBlendTime);
        Quaternion facePlayer = poseWindow.rotation * Quaternion.Euler(0f, 180f, 0f);
        yield return MoveTo(poseWindow.position, facePlayer, turnTime, hopHeight);
        yield return Squash(0.12f);
        yield return new WaitForSeconds(0.3f);

        // 6. The monologue: the mascot explains the rules in first person.
        yield return Monologue();

        // 7. Title card.
        yield return Fade(fade, 0f, 1f, titleFadeTime);
        yield return Fade(titleGroup, 0f, 1f, titleFadeTime);
    }

    // ---------- Monologue ----------

    IEnumerator Monologue()
    {
        if (speakerText != null) speakerText.text = speakerName;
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

    IEnumerator HopsTo(Vector3 targetPos, Quaternion targetRot, int hops)
    {
        Vector3 start = mascot.position;
        Quaternion startRot = mascot.rotation;
        for (int i = 1; i <= hops; i++)
        {
            float k = (float)i / hops;
            yield return MoveTo(Vector3.Lerp(start, targetPos, k), Quaternion.Slerp(startRot, targetRot, k), hopTime, hopHeight);
            yield return Squash(0.08f);
        }
    }

    IEnumerator LookAround()
    {
        Quaternion baseRot = mascot.rotation;
        float half = lookAroundTime / 3f;
        yield return Rotate(baseRot, baseRot * Quaternion.Euler(0f, -30f, 0f), half);
        yield return Rotate(mascot.rotation, baseRot * Quaternion.Euler(0f, 30f, 0f), half);
        yield return Rotate(mascot.rotation, baseRot, half);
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
        Vector3 squashed = new Vector3(_baseScale.x * 1.15f, _baseScale.y * 0.85f, _baseScale.z * 1.15f);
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
                float s = 1f + Mathf.Abs(Mathf.Sin(t * 14f)) * 0.06f;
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

    // ---------- Helpers ----------

    void SetPose(Transform pose)
    {
        mascot.SetPositionAndRotation(pose.position, pose.rotation);
    }

    void SetShot(GameObject shot)
    {
        foreach (var cam in new[] { camBed, camWindow, camWorld, camFront })
        {
            if (cam != null) cam.SetActive(cam == shot);
        }
    }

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
