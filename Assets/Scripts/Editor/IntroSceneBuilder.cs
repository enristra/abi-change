using System.Linq;
using TMPro;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Builds the Intro scene for the ABI.change pitch demo.
/// Menu: ABI > Build Intro Scene
///
/// Creates: a small bedroom with a window, a huge overgrown world outside,
/// the mascot (placeholder model), four Cinemachine shots, the monologue UI,
/// a painterly post-processing Volume, and wires everything into IntroSequence.
/// Running it again rebuilds the scene from scratch (it asks first).
/// </summary>
public static class IntroSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Intro.unity";
    const string OutFolder = "Assets/Art/Intro";
    const string KitPath = "Assets/Art/Platform/Models/kenney_platformer-kit/Models/FBX format/";
    const string PlaceholderMascotPath = "Assets/Art/Platform/Models/kenney_cube-pets_1/Models/FBX format/animal-fox.fbx";
    const string FontPath = "Assets/Art/Fonts/freedoka/Fredoka-VariableFont_wdth,wght SDF.asset";

    const float MascotHeight = 1f;
    const float FloorTop = 0.02f;   // house floor sits just above the outdoor ground
    const float MattressTop = 0.63f;

    // ---------------------------------------------------------------------
    // Menu entries
    // ---------------------------------------------------------------------

    [MenuItem("ABI/Build Intro Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Intro scene", ScenePath + " already exists. Rebuild it from scratch?", "Rebuild", "Cancel"))
            return;

        EnsureFolder(OutFolder);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var mats = new Mats();
        var sun = BuildLighting();
        BuildRoom(mats);
        BuildWorld(mats);

        float mascotDepth;
        var mascot = BuildMascot(AssetDatabase.LoadAssetAtPath<GameObject>(PlaceholderMascotPath), out mascotDepth);

        var poses = new GameObject("Poses").transform;
        var poseLying = MakePose("Pose_Lying", poses, new Vector3(0f, MattressTop + mascotDepth * 0.5f, -0.9f), Quaternion.Euler(-90f, 0f, 0f));
        var poseStanding = MakePose("Pose_Standing", poses, new Vector3(0f, MattressTop, -1.4f), Quaternion.identity);
        var poseWindow = MakePose("Pose_Window", poses, new Vector3(0f, FloorTop, 3.3f), Quaternion.identity);
        mascot.SetPositionAndRotation(poseLying.position, poseLying.rotation);

        // Cameras
        var camRoot = new GameObject("Cameras").transform;
        var mainCam = BuildMainCamera(camRoot);
        var camBed = Shot("Shot_1_Bed", camRoot, new Vector3(0.8f, 1.7f, -3.3f), new Vector3(0f, 0.8f, 0.5f));
        var camWindow = Shot("Shot_2_Window", camRoot, new Vector3(0.55f, 1.15f, 2.1f), new Vector3(0f, 1.6f, 15f));
        var camWorld = Shot("Shot_3_World", camRoot, new Vector3(0f, 4.6f, 8.5f), new Vector3(0f, 9f, 90f));
        var camFront = Shot("Shot_4_Front", camRoot, new Vector3(0f, 1.15f, 1.1f), new Vector3(0f, 0.75f, 3.3f));
        camWindow.SetActive(false);
        camWorld.SetActive(false);
        camFront.SetActive(false);

        BuildVolume();

        // UI + sequence
        var seqGo = new GameObject("IntroSequence");
        var seq = seqGo.AddComponent<IntroSequence>();
        BuildUI(seq);
        seq.mascot = mascot;
        seq.poseLying = poseLying;
        seq.poseStanding = poseStanding;
        seq.poseWindow = poseWindow;
        seq.camBed = camBed;
        seq.camWindow = camWindow;
        seq.camWorld = camWorld;
        seq.camFront = camFront;

        RenderSettings.sun = sun;

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings(ScenePath);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = seqGo;
        Debug.Log("[ABI] Intro scene built at " + ScenePath + ". Press Play to watch it.");
    }

    /// <summary>
    /// Select a model (FBX/prefab) in the Project window, open the Intro scene, then run this
    /// to put it in place of the current mascot. It is rescaled to 1 m and its pivot moved to the feet.
    /// </summary>
    [MenuItem("ABI/Replace Intro Mascot With Selected Model")]
    public static void ReplaceMascot()
    {
        var model = Selection.activeObject as GameObject;
        if (model == null || !EditorUtility.IsPersistent(model))
        {
            EditorUtility.DisplayDialog("Replace mascot", "Select a model or prefab in the Project window first.", "OK");
            return;
        }

        var seq = Object.FindAnyObjectByType<IntroSequence>();
        if (seq == null || seq.mascot == null)
        {
            EditorUtility.DisplayDialog("Replace mascot", "Open the Intro scene first (ABI > Build Intro Scene).", "OK");
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(seq.mascot.gameObject, "Replace mascot");
        for (int i = seq.mascot.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(seq.mascot.GetChild(i).gameObject);

        var pos = seq.mascot.position;
        var rot = seq.mascot.rotation;
        seq.mascot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        float depth = FitModel(model, seq.mascot);
        seq.mascot.SetPositionAndRotation(pos, rot);

        if (seq.poseLying != null)
        {
            Undo.RecordObject(seq.poseLying, "Replace mascot");
            var p = seq.poseLying.position;
            seq.poseLying.position = new Vector3(p.x, MattressTop + depth * 0.5f, p.z);
        }

        EditorSceneManager.MarkSceneDirty(seq.gameObject.scene);
        Debug.Log("[ABI] Mascot replaced with " + model.name + ". Save the scene to keep it.");
    }

    // ---------------------------------------------------------------------
    // Lighting, sky, fog
    // ---------------------------------------------------------------------

    static Light BuildLighting()
    {
        var root = new GameObject("Lighting").transform;

        // Sun behind the world, shining into the window: backlit, dreamy look.
        var sunGo = new GameObject("Sun");
        sunGo.transform.SetParent(root);
        sunGo.transform.rotation = Quaternion.Euler(22f, 165f, 0f);
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.9f, 0.74f);
        sun.intensity = 1.8f;
        sun.shadows = LightShadows.Soft;

        var windowGlow = new GameObject("WindowGlow").AddComponent<Light>();
        windowGlow.transform.SetParent(root);
        windowGlow.transform.position = new Vector3(0f, 2.3f, 3.2f);
        windowGlow.type = LightType.Point;
        windowGlow.color = new Color(1f, 0.85f, 0.6f);
        windowGlow.range = 7f;
        windowGlow.intensity = 2.5f;

        var roomFill = new GameObject("RoomFill").AddComponent<Light>();
        roomFill.transform.SetParent(root);
        roomFill.transform.position = new Vector3(-1.5f, 2.8f, -2f);
        roomFill.type = LightType.Point;
        roomFill.color = new Color(0.7f, 0.8f, 1f);
        roomFill.range = 6f;
        roomFill.intensity = 0.8f;

        var sky = SaveMaterial(new Material(Shader.Find("Skybox/Procedural")), "Sky");
        sky.SetFloat("_SunSize", 0.06f);
        sky.SetFloat("_AtmosphereThickness", 1.25f);
        sky.SetColor("_SkyTint", new Color(0.55f, 0.72f, 0.7f));
        sky.SetColor("_GroundColor", new Color(0.35f, 0.42f, 0.3f));
        sky.SetFloat("_Exposure", 1.3f);
        RenderSettings.skybox = sky;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.7f);
        RenderSettings.ambientEquatorColor = new Color(0.5f, 0.52f, 0.42f);
        RenderSettings.ambientGroundColor = new Color(0.25f, 0.24f, 0.2f);

        // Fog sells the scale of the world.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.009f;
        RenderSettings.fogColor = new Color(0.74f, 0.84f, 0.8f);

        return sun;
    }

    // ---------------------------------------------------------------------
    // Bedroom
    // ---------------------------------------------------------------------

    static void BuildRoom(Mats m)
    {
        var room = new GameObject("Room").transform;

        // Inner space: x -3..3, z -3.5..4, height 3.6. Window on the +Z wall.
        const float h = 3.6f, t = 0.2f;
        Box("Floor", room, new Vector3(0f, FloorTop - 0.06f, 0.25f), new Vector3(6.4f, 0.12f, 7.9f), m.woodDark);
        Box("Ceiling", room, new Vector3(0f, h + t * 0.5f, 0.25f), new Vector3(6.4f, t, 7.9f), m.wall);
        Box("Wall_Back", room, new Vector3(0f, h * 0.5f, -3.5f - t * 0.5f), new Vector3(6.4f, h, t), m.wall);
        Box("Wall_Left", room, new Vector3(-3f - t * 0.5f, h * 0.5f, 0.25f), new Vector3(t, h, 7.9f), m.wall);
        Box("Wall_Right", room, new Vector3(3f + t * 0.5f, h * 0.5f, 0.25f), new Vector3(t, h, 7.9f), m.wall);

        // Front wall with the window opening: x -1.3..1.3, y 0.55..2.8
        const float wz = 4f + t * 0.5f, wx = 1.3f, wy0 = 0.55f, wy1 = 2.8f;
        Box("Wall_Front_L", room, new Vector3(-(3f + t + wx) * 0.5f, h * 0.5f, wz), new Vector3(3f + t - wx, h, t), m.wall);
        Box("Wall_Front_R", room, new Vector3((3f + t + wx) * 0.5f, h * 0.5f, wz), new Vector3(3f + t - wx, h, t), m.wall);
        Box("Wall_Front_Bottom", room, new Vector3(0f, wy0 * 0.5f, wz), new Vector3(wx * 2f, wy0, t), m.wall);
        Box("Wall_Front_Top", room, new Vector3(0f, (wy1 + h) * 0.5f, wz), new Vector3(wx * 2f, h - wy1, t), m.wall);

        // Window frame
        const float f = 0.08f;
        Box("Frame_Sill", room, new Vector3(0f, wy0, wz - 0.05f), new Vector3(wx * 2f + 0.3f, f, t + 0.25f), m.wood);
        Box("Frame_Top", room, new Vector3(0f, wy1, wz), new Vector3(wx * 2f + 0.2f, f, t + 0.06f), m.wood);
        Box("Frame_L", room, new Vector3(-wx, (wy0 + wy1) * 0.5f, wz), new Vector3(f, wy1 - wy0, t + 0.06f), m.wood);
        Box("Frame_R", room, new Vector3(wx, (wy0 + wy1) * 0.5f, wz), new Vector3(f, wy1 - wy0, t + 0.06f), m.wood);

        // Bed: x -0.7..0.7, z -2.7..-0.5
        var bed = new GameObject("Bed").transform;
        bed.SetParent(room);
        Box("Bed_Frame", bed, new Vector3(0f, 0.25f, -1.6f), new Vector3(1.4f, 0.45f, 2.2f), m.wood);
        Box("Bed_Headboard", bed, new Vector3(0f, 0.7f, -2.72f), new Vector3(1.5f, 1.1f, 0.12f), m.wood);
        Box("Mattress", bed, new Vector3(0f, MattressTop - 0.09f, -1.6f), new Vector3(1.3f, 0.18f, 2.1f), m.mattress);
        Box("Pillow", bed, new Vector3(0f, MattressTop + 0.08f, -2.4f), new Vector3(0.9f, 0.16f, 0.4f), m.mattress);
        Box("Blanket", bed, new Vector3(0f, MattressTop + 0.02f, -0.95f), new Vector3(1.36f, 0.05f, 0.9f), m.blanket);

        Box("Rug", room, new Vector3(0f, FloorTop + 0.01f, 1.4f), new Vector3(2.2f, 0.02f, 2.6f), m.rug);
        Box("Shelf", room, new Vector3(-2.75f, 1.6f, 1f), new Vector3(0.4f, 0.06f, 1.6f), m.wood);
        Box("Nightstand", room, new Vector3(1.1f, 0.3f, -2.3f), new Vector3(0.5f, 0.6f, 0.5f), m.woodDark);

        // A bit of nature already creeping in
        Prop("plant.fbx", room, new Vector3(-2.5f, FloorTop, 3.4f), 30f, 1.6f);
        Prop("plant.fbx", room, new Vector3(2.5f, FloorTop, 3.4f), 200f, 1.3f);
        Prop("flowers.fbx", room, new Vector3(-0.9f, wy0 + 0.04f, 4f), 0f, 0.5f);
        Prop("mushrooms.fbx", room, new Vector3(0.9f, wy0 + 0.04f, 4f), 90f, 0.4f);
        Prop("flowers-tall.fbx", room, new Vector3(-2.6f, 1.63f, 0.6f), 0f, 0.5f);
        Prop("plant.fbx", room, new Vector3(2.4f, FloorTop, -3f), 120f, 1.2f);
    }

    // ---------------------------------------------------------------------
    // The huge world outside
    // ---------------------------------------------------------------------

    static void BuildWorld(Mats m)
    {
        var world = new GameObject("World").transform;
        var rnd = new System.Random(7);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        Box("Ground", world, new Vector3(0f, -0.5f, 0f), new Vector3(1000f, 1f, 1000f), m.grass);

        // Just outside the window: flowers and mushrooms that are already big for the mascot
        var near = new GameObject("Near").transform;
        near.SetParent(world);
        for (int i = 0; i < 10; i++)
            Prop(i % 3 == 0 ? "mushrooms.fbx" : "flowers-tall.fbx", near, new Vector3(R(-9f, 9f), 0f, R(6f, 14f)), R(0f, 360f), R(3f, 5f));
        for (int i = 0; i < 4; i++)
            Prop("stones.fbx", near, new Vector3(R(-8f, 8f), 0f, R(6f, 12f)), R(0f, 360f), R(2f, 4f));

        // Giant trees in front of the window
        var trees = new GameObject("GiantTrees").transform;
        trees.SetParent(world);
        for (int i = 0; i < 20; i++)
        {
            float a = R(-70f, 70f) * Mathf.Deg2Rad, d = R(25f, 230f);
            Prop(i % 3 == 0 ? "tree-pine.fbx" : "tree.fbx", trees, new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d + 6f), R(0f, 360f), R(14f, 38f));
        }
        // ...and some all around the house
        for (int i = 0; i < 10; i++)
        {
            float a = R(0f, 360f) * Mathf.Deg2Rad, d = R(30f, 120f);
            Prop("tree.fbx", trees, new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d), R(0f, 360f), R(12f, 30f));
        }

        // Overgrown ruins: giant broken columns, tilted, with plants on top
        var ruins = new GameObject("Ruins").transform;
        ruins.SetParent(world);
        for (int i = 0; i < 9; i++)
        {
            float a = R(-60f, 60f) * Mathf.Deg2Rad, d = R(35f, 190f);
            var basePos = new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d + 6f);
            float height = R(18f, 55f), width = R(5f, 8f);
            var col = Column("Column_" + i, ruins, basePos, width, height, i % 2 == 0 ? m.stone : m.mossStone);
            col.rotation = Quaternion.Euler(R(-16f, 16f), R(0f, 360f), R(-16f, 16f));
            var top = col.TransformPoint(new Vector3(0f, 1f, 0f));
            Prop("plant.fbx", ruins, top, R(0f, 360f), width * 1.6f);
        }

        // Two giant arches
        ArchAt(ruins, new Vector3(-30f, 0f, 70f), 18f, 34f, m);
        ArchAt(ruins, new Vector3(45f, 0f, 120f), 24f, 46f, m);

        // Giant rocks
        for (int i = 0; i < 7; i++)
        {
            float a = R(-80f, 80f) * Mathf.Deg2Rad, d = R(20f, 150f);
            Prop("rocks.fbx", world, new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d + 6f), R(0f, 360f), R(10f, 28f));
        }
    }

    static void ArchAt(Transform parent, Vector3 center, float span, float height, Mats m)
    {
        var arch = new GameObject("Arch").transform;
        arch.SetParent(parent);
        arch.position = center;
        arch.rotation = Quaternion.Euler(0f, 15f, 0f);
        const float w = 6f;
        var l = Column("Pillar_L", arch, Vector3.zero, w, height, m.stone);
        l.localPosition = new Vector3(-span * 0.5f, height * 0.5f, 0f);
        var r = Column("Pillar_R", arch, Vector3.zero, w, height * 0.8f, m.mossStone); // broken one
        r.localPosition = new Vector3(span * 0.5f, height * 0.4f, 0f);
        var lintel = Box("Lintel", arch, Vector3.zero, new Vector3(span + w * 1.4f, w * 0.8f, w), m.stone);
        lintel.localPosition = new Vector3(-2f, height + w * 0.2f, 0f);
        lintel.localRotation = Quaternion.Euler(0f, 0f, -6f);
        Prop("plant.fbx", arch, arch.TransformPoint(new Vector3(-span * 0.5f, height + w * 0.6f, 0f)), 0f, 9f);
        Prop("flowers-tall.fbx", arch, arch.TransformPoint(new Vector3(span * 0.5f, height * 0.8f, 0f)), 0f, 8f);
    }

    // ---------------------------------------------------------------------
    // Mascot
    // ---------------------------------------------------------------------

    static Transform BuildMascot(GameObject model, out float depth)
    {
        var root = new GameObject("Mascot").transform;
        depth = 0.6f;
        if (model == null)
        {
            Debug.LogWarning("[ABI] Placeholder mascot not found at " + PlaceholderMascotPath + ". Using a capsule.");
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.DestroyImmediate(capsule.GetComponent<Collider>());
            capsule.name = "Model";
            capsule.transform.SetParent(root, false);
            capsule.transform.localScale = new Vector3(0.6f, 0.5f, 0.6f);
            capsule.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            return root;
        }
        depth = FitModel(model, root);
        return root;
    }

    /// <summary>Instantiates the model under root (root must be at the origin, unrotated),
    /// scales it to MascotHeight and moves it so the root pivot is at its feet. Returns its depth.</summary>
    static float FitModel(GameObject model, Transform root)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        go.name = "Model";
        go.transform.SetParent(root, false);
        go.transform.localPosition = Vector3.zero;

        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0.6f;
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);

        float s = b.size.y > 0.0001f ? MascotHeight / b.size.y : 1f;
        go.transform.localScale = go.transform.localScale * s;
        go.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z) * s;
        return b.size.z * s;
    }

    // ---------------------------------------------------------------------
    // Cameras and post-processing
    // ---------------------------------------------------------------------

    static Camera BuildMainCamera(Transform parent)
    {
        var go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        go.transform.SetParent(parent);
        var cam = go.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1500f;
        go.AddComponent<AudioListener>();
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        var brain = go.AddComponent<CinemachineBrain>();
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 2.5f);
        return cam;
    }

    static GameObject Shot(string name, Transform parent, Vector3 position, Vector3 lookAt)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
        go.AddComponent<CinemachineCamera>();
        return go;
    }

    static void BuildVolume()
    {
        string path = OutFolder + "/IntroVolumeProfile.asset";
        AssetDatabase.DeleteAsset(path);

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);

        var tonemap = profile.Add<Tonemapping>(true);
        tonemap.mode.Override(TonemappingMode.ACES);

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.85f);
        bloom.intensity.Override(0.9f);
        bloom.scatter.Override(0.75f);

        var color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(0.3f);
        color.contrast.Override(-8f);
        color.saturation.Override(18f);
        color.colorFilter.Override(new Color(1f, 0.97f, 0.9f));

        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.28f);
        vignette.smoothness.Override(0.5f);

        foreach (var component in profile.components)
            AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);

        var volumeGo = new GameObject("Post Processing");
        var volume = volumeGo.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;
    }

    // ---------------------------------------------------------------------
    // UI
    // ---------------------------------------------------------------------

    static void BuildUI(IntroSequence seq)
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

        var canvasGo = new GameObject("IntroUI", typeof(RectTransform));
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Dialogue box (drawn first, so the fade covers it)
        var box = MakeRect("Dialogue", canvasGo.transform, new Vector2(0.12f, 0.04f), new Vector2(0.88f, 0.27f));
        box.gameObject.AddComponent<Image>().color = new Color(0.07f, 0.1f, 0.08f, 0.86f);
        seq.dialogueGroup = box.gameObject.AddComponent<CanvasGroup>();

        var speaker = MakeRect("Speaker", box, new Vector2(0f, 1f), new Vector2(0f, 1f));
        speaker.pivot = new Vector2(0f, 0f);
        speaker.sizeDelta = new Vector2(420f, 64f);
        speaker.anchoredPosition = new Vector2(24f, -8f);
        speaker.gameObject.AddComponent<Image>().color = new Color(0.93f, 0.72f, 0.33f, 1f);
        seq.speakerText = Label(MakeRect("Name", speaker, Vector2.zero, Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, 0f)),
            "Mascotte", 38f, TextAlignmentOptions.Left, new Color(0.12f, 0.1f, 0.06f), font);
        seq.speakerText.fontStyle = FontStyles.Bold;

        seq.bodyText = Label(MakeRect("Body", box, Vector2.zero, Vector2.one, new Vector2(40f, 40f), new Vector2(-40f, -30f)),
            "", 40f, TextAlignmentOptions.TopLeft, new Color(0.96f, 0.95f, 0.9f), font);

        seq.hintText = Label(MakeRect("Hint", box, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-460f, 10f), new Vector2(-24f, 56f)),
            "Spazio / Click  >", 26f, TextAlignmentOptions.BottomRight, new Color(0.93f, 0.72f, 0.33f), font);

        // Fade to/from black
        var fade = MakeRect("Fade", canvasGo.transform, Vector2.zero, Vector2.one);
        fade.gameObject.AddComponent<Image>().color = Color.black;
        seq.fade = fade.gameObject.AddComponent<CanvasGroup>();
        seq.fade.blocksRaycasts = false;

        // Title card (on top of the fade)
        var title = MakeRect("Title", canvasGo.transform, Vector2.zero, Vector2.one);
        seq.titleGroup = title.gameObject.AddComponent<CanvasGroup>();
        seq.titleGroup.alpha = 0f;
        var titleText = Label(MakeRect("Name", title, new Vector2(0f, 0.45f), new Vector2(1f, 0.65f)),
            "ABI.change", 140f, TextAlignmentOptions.Center, new Color(0.95f, 0.85f, 0.6f), font);
        titleText.fontStyle = FontStyles.Bold;
        Label(MakeRect("Tagline", title, new Vector2(0f, 0.36f), new Vector2(1f, 0.45f)),
            "Il mondo è più grande di quanto pensi", 44f, TextAlignmentOptions.Center, new Color(0.85f, 0.88f, 0.82f), font);
    }

    static RectTransform MakeRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
    {
        return MakeRect(name, parent, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
    }

    static RectTransform MakeRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return rt;
    }

    static TextMeshProUGUI Label(RectTransform rt, string text, float size, TextAlignmentOptions align, Color color, TMP_FontAsset font)
    {
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = align;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    // ---------------------------------------------------------------------
    // Small helpers
    // ---------------------------------------------------------------------

    class Mats
    {
        public readonly Material wall = Lit("Wall", new Color(0.86f, 0.78f, 0.66f));
        public readonly Material wood = Lit("Wood", new Color(0.55f, 0.36f, 0.22f));
        public readonly Material woodDark = Lit("WoodDark", new Color(0.36f, 0.24f, 0.16f));
        public readonly Material mattress = Lit("Mattress", new Color(0.93f, 0.91f, 0.86f));
        public readonly Material blanket = Lit("Blanket", new Color(0.33f, 0.53f, 0.72f));
        public readonly Material rug = Lit("Rug", new Color(0.72f, 0.38f, 0.3f));
        public readonly Material grass = Lit("Grass", new Color(0.36f, 0.55f, 0.26f));
        public readonly Material stone = Lit("Stone", new Color(0.64f, 0.62f, 0.56f));
        public readonly Material mossStone = Lit("MossStone", new Color(0.45f, 0.53f, 0.37f));
    }

    static Material Lit(string name, Color color)
    {
        string path = OutFolder + "/M_Intro_" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", 0.12f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material SaveMaterial(Material mat, string name)
    {
        string path = OutFolder + "/M_Intro_" + name + ".mat";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Transform Box(string name, Transform parent, Vector3 position, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = position;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    static Transform Column(string name, Transform parent, Vector3 basePosition, float width, float height, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = basePosition + Vector3.up * height * 0.5f;
        go.transform.localScale = new Vector3(width, height * 0.5f, width);
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    static void Prop(string file, Transform parent, Vector3 position, float yaw, float scale)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(KitPath + file);
        if (asset == null)
        {
            Debug.LogWarning("[ABI] Missing model " + KitPath + file);
            return;
        }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = go.transform.localScale * scale;
    }

    static Transform MakePose(string name, Transform parent, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(position, rotation);
        return go.transform;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    static void AddToBuildSettings(string path)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == path)) return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
