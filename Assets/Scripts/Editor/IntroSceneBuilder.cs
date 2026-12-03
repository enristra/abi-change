using System.IO;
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
/// A sunlit, overgrown stone tower high above a glade reclaimed by nature.
/// The mascot (a round white character with a light blue hood, purple scarf,
/// teal backpack and brown boots, built from primitives as a stand-in) wakes up,
/// walks to the window, looks through a spyglass at the glade with red butterflies,
/// then speaks in a visual novel dialogue box. Running it again rebuilds the scene.
/// </summary>
public static class IntroSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Intro.unity";
    const string OutFolder = "Assets/Art/Intro";
    const string KitPath = "Assets/Art/Platform/Models/kenney_platformer-kit/Models/FBX format/";
    const string FontPath = "Assets/Art/Fonts/freedoka/Fredoka-VariableFont_wdth,wght SDF.asset";
    const string MascotModelPath = "Assets/Abi2.fbx"; // used if present, otherwise a stand-in built from primitives

    // Tower
    const float E = 18f;            // height of the tower room floor above the glade
    const float R = 3.4f;           // inner radius (to the middle of each wall)
    const float H = 4.2f;           // room height
    const float T = 0.4f;           // wall thickness
    const int Sides = 12;
    const float WinHalf = 0.62f, WinBottom = 0.35f, WinTop = 2.7f;
    const float MattressTop = 0.63f; // above the room floor

    static readonly Vector3 GladeCenter = new Vector3(0f, 0f, 40f);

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
        var spyglassSprite = BuildSpyglassMask();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var m = new Mats();
        var sun = BuildLighting();
        BuildTower(m);
        BuildGlade(m);

        // Mascot
        Transform spyglass, pocket, eye;
        var mascot = BuildMascot(m, out spyglass, out pocket, out eye);
        float lift = LyingLift(mascot);

        var poses = new GameObject("Poses").transform;
        var poseLying = MakePose("Pose_Lying", poses, new Vector3(0f, E + MattressTop + lift, -0.8f), Quaternion.Euler(-90f, 0f, 0f));
        var poseStanding = MakePose("Pose_Standing", poses, new Vector3(0f, E + MattressTop, -1.3f), Quaternion.identity);
        var poseWindow = MakePose("Pose_Window", poses, new Vector3(0f, E, 2.75f), Quaternion.identity);
        mascot.SetPositionAndRotation(poseLying.position, poseLying.rotation);

        // Cameras
        var camRoot = new GameObject("Cameras").transform;
        var brain = BuildMainCamera(camRoot);
        var camBed = Shot("Shot_1_Bed", camRoot, new Vector3(0.9f, E + 1.7f, -2.9f), new Vector3(0f, E + 0.7f, 0.8f));
        var camWindow = Shot("Shot_2_OverShoulder", camRoot, new Vector3(0.55f, E + 1.25f, 1.85f), new Vector3(0f, E - 5f, 20f));
        var camSpyglass = Shot("Shot_3_Spyglass", camRoot, new Vector3(0f, 4.5f, 31f), new Vector3(0f, 1.2f, 40f));
        var camFront = Shot("Shot_4_Front", camRoot, new Vector3(0f, E + 1.15f, 0.55f), new Vector3(0f, E + 0.62f, 2.75f));
        camWindow.SetActive(false);
        camSpyglass.SetActive(false);
        camFront.SetActive(false);

        BuildVolume();

        // UI + sequence
        var seqGo = new GameObject("IntroSequence");
        var seq = seqGo.AddComponent<IntroSequence>();
        BuildUI(seq, spyglassSprite);
        seq.mascot = mascot;
        seq.poseLying = poseLying;
        seq.poseStanding = poseStanding;
        seq.poseWindow = poseWindow;
        seq.spyglass = spyglass;
        seq.spyglassPocket = pocket;
        seq.spyglassEye = eye;
        seq.brain = brain;
        seq.camBed = camBed;
        seq.camWindow = camWindow;
        seq.camSpyglass = camSpyglass;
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
    /// to put it in place of the stand-in mascot. It is rescaled to 1 m with its pivot at the feet.
    /// The spyglass is kept.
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

        var old = seq.mascot.Find("Model");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        var pos = seq.mascot.position;
        var rot = seq.mascot.rotation;
        seq.mascot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        go.name = "Model";
        go.transform.SetParent(seq.mascot, false);
        FitToHeight(go.transform, 1f);
        Undo.RegisterCreatedObjectUndo(go, "Replace mascot");
        float lift = LyingLift(seq.mascot);
        seq.mascot.SetPositionAndRotation(pos, rot);

        if (seq.poseLying != null)
        {
            Undo.RecordObject(seq.poseLying, "Replace mascot");
            var p = seq.poseLying.position;
            seq.poseLying.position = new Vector3(p.x, E + MattressTop + lift, p.z);
        }

        EditorSceneManager.MarkSceneDirty(seq.gameObject.scene);
        Debug.Log("[ABI] Mascot replaced with " + model.name + ". Save the scene to keep it. If it faces the wrong way, rotate Mascot/Model by 180 on Y.");
    }

    // ---------------------------------------------------------------------
    // Lighting, sky, fog (cozy interior values from the lighting guide)
    // ---------------------------------------------------------------------

    static Light BuildLighting()
    {
        var root = new GameObject("Lighting").transform;

        // Warm key light, low enough to come in through the window.
        var sunGo = new GameObject("Sun");
        sunGo.transform.SetParent(root);
        sunGo.transform.rotation = Quaternion.Euler(38f, 200f, 0f);
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.91f, 0.78f);   // #FFE8C8
        sun.intensity = 1.15f;
        sun.shadows = LightShadows.Soft;

        // A shaft of sunlight through the window onto the floor.
        var shaft = new GameObject("SunShaft").AddComponent<Light>();
        shaft.transform.SetParent(root);
        shaft.transform.position = new Vector3(0.6f, E + 4.5f, 7f);
        shaft.transform.rotation = Quaternion.LookRotation(new Vector3(0f, E, 0.4f) - shaft.transform.position);
        shaft.type = LightType.Spot;
        shaft.spotAngle = 38f;
        shaft.innerSpotAngle = 18f;
        shaft.range = 16f;
        shaft.intensity = 28f;
        shaft.color = new Color(1f, 0.86f, 0.64f);
        shaft.shadows = LightShadows.Soft;

        var fill = new GameObject("RoomFill").AddComponent<Light>();
        fill.transform.SetParent(root);
        fill.transform.position = new Vector3(-1.4f, E + 3f, -1.5f);
        fill.type = LightType.Point;
        fill.color = new Color(1f, 0.82f, 0.62f);
        fill.range = 6f;
        fill.intensity = 0.7f;

        var sky = SaveMaterial(new Material(Shader.Find("Skybox/Procedural")), "Sky");
        sky.SetFloat("_SunSize", 0.05f);
        sky.SetFloat("_AtmosphereThickness", 1.1f);
        sky.SetColor("_SkyTint", new Color(0.6f, 0.74f, 0.82f));
        sky.SetColor("_GroundColor", new Color(0.4f, 0.45f, 0.32f));
        sky.SetFloat("_Exposure", 1.25f);
        RenderSettings.skybox = sky;

        // Gradient ambient: cool sky, neutral equator, dark warm ground.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.6f, 0.7f, 0.78f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.53f, 0.47f);
        RenderSettings.ambientGroundColor = new Color(0.27f, 0.22f, 0.17f);

        // Faint warm fog for depth over the glade.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.006f;
        RenderSettings.fogColor = new Color(0.88f, 0.86f, 0.74f);

        return sun;
    }

    // ---------------------------------------------------------------------
    // The tower room
    // ---------------------------------------------------------------------

    static void BuildTower(Mats m)
    {
        var tower = new GameObject("Tower").transform;
        var rnd = new System.Random(3);
        float Rn(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        float outer = R + T;
        float segWidth = 2f * (R + T * 0.5f) * Mathf.Tan(Mathf.PI / Sides) + 0.08f;

        // Walls: a ring of stone segments, the one facing +Z has the window.
        var walls = new GameObject("Walls").transform;
        walls.SetParent(tower);
        for (int i = 0; i < Sides; i++)
        {
            float yaw = i * 360f / Sides;
            var seg = new GameObject("Wall_" + i).transform;
            seg.SetParent(walls);
            seg.SetPositionAndRotation(new Vector3(0f, E + H * 0.5f, 0f) + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (R + T * 0.5f),
                Quaternion.Euler(0f, yaw, 0f));
            var mat = i % 3 == 1 ? m.mossStone : m.stone;

            if (i != 0)
            {
                BoxLocal("Stone", seg, Vector3.zero, new Vector3(segWidth, H, T), mat);
                continue;
            }

            float side = segWidth * 0.5f - WinHalf;
            BoxLocal("Left", seg, new Vector3(-(WinHalf + side * 0.5f), 0f, 0f), new Vector3(side, H, T), mat);
            BoxLocal("Right", seg, new Vector3(WinHalf + side * 0.5f, 0f, 0f), new Vector3(side, H, T), mat);
            BoxLocal("Below", seg, new Vector3(0f, -H * 0.5f + WinBottom * 0.5f, 0f), new Vector3(WinHalf * 2f, WinBottom, T), mat);
            BoxLocal("Above", seg, new Vector3(0f, (WinTop + H) * 0.5f - H * 0.5f, 0f), new Vector3(WinHalf * 2f, H - WinTop, T), mat);
            BoxLocal("Sill", seg, new Vector3(0f, -H * 0.5f + WinBottom, -0.06f), new Vector3(WinHalf * 2f + 0.3f, 0.08f, T + 0.22f), m.stoneLight);
            BoxLocal("Lintel", seg, new Vector3(0f, -H * 0.5f + WinTop, 0f), new Vector3(WinHalf * 2f + 0.3f, 0.12f, T + 0.08f), m.stoneLight);
        }

        // Floor, ceiling, roof and the tower trunk down to the glade.
        Disc("Floor", tower, new Vector3(0f, E - 0.1f, 0f), outer * 2f, 0.1f, m.stoneDark);
        Disc("Ceiling", tower, new Vector3(0f, E + H + 0.1f, 0f), outer * 2f, 0.1f, m.stoneDark);
        Disc("Roof", tower, new Vector3(0f, E + H + 0.35f, 0f), outer * 2f + 0.6f, 0.15f, m.mossStone);
        Disc("Trunk", tower, new Vector3(0f, (E - 0.2f) * 0.5f, 0f), outer * 2f, (E - 0.2f) * 0.5f, m.stone);

        // Bed
        var bed = new GameObject("Bed").transform;
        bed.SetParent(tower);
        Box("Bed_Frame", bed, new Vector3(0f, E + 0.25f, -1.5f), new Vector3(1.4f, 0.45f, 2.1f), m.wood);
        Box("Bed_Headboard", bed, new Vector3(0f, E + 0.7f, -2.6f), new Vector3(1.5f, 1.1f, 0.12f), m.wood);
        Box("Mattress", bed, new Vector3(0f, E + MattressTop - 0.09f, -1.5f), new Vector3(1.3f, 0.18f, 2f), m.mattress);
        Box("Pillow", bed, new Vector3(0f, E + MattressTop + 0.08f, -2.25f), new Vector3(0.9f, 0.16f, 0.4f), m.mattress);
        Box("Blanket", bed, new Vector3(0f, E + MattressTop + 0.02f, -0.85f), new Vector3(1.36f, 0.05f, 0.85f), m.blanket);

        Disc("Rug", tower, new Vector3(0f, E + 0.005f, 0.9f), 2.4f, 0.005f, m.rug);
        Box("Crate", tower, new Vector3(-2.1f, E + 0.25f, -1.8f), new Vector3(0.5f, 0.5f, 0.5f), m.woodDark);
        Box("Crate_Small", tower, new Vector3(-2.15f, E + 0.68f, -1.75f), new Vector3(0.35f, 0.36f, 0.35f), m.wood);

        // Nature reclaiming the room
        var nature = new GameObject("Overgrowth").transform;
        nature.SetParent(tower);
        for (int i = 0; i < 10; i++)
        {
            float a = Rn(0f, 360f) * Mathf.Deg2Rad, d = Rn(2.3f, 3f);
            var p = new Vector3(Mathf.Sin(a) * d, E + 0.006f, Mathf.Cos(a) * d);
            Disc("Moss", nature, p, Rn(0.6f, 1.4f), 0.006f, m.moss);
        }
        for (int i = 0; i < 14; i++)
        {
            // vines hanging from the ceiling along the walls
            float a = Rn(0f, 360f), len = Rn(0.6f, 2.2f);
            if (Mathf.Abs(Mathf.DeltaAngle(a, 0f)) < 20f) continue; // keep the window clear
            var p = Quaternion.Euler(0f, a, 0f) * Vector3.forward * (R - 0.08f);
            var vine = Box("Vine", nature, new Vector3(p.x, E + H - len * 0.5f, p.z), new Vector3(0.06f, len, 0.06f), m.leaf);
            vine.rotation = Quaternion.Euler(0f, a, Rn(-4f, 4f));
        }
        Prop("plant.fbx", nature, new Vector3(-2.4f, E, 1.6f), 30f, 1.6f);
        Prop("plant.fbx", nature, new Vector3(2.4f, E, 1.5f), 200f, 1.4f);
        Prop("plant.fbx", nature, new Vector3(2.2f, E, -1.9f), 120f, 1.2f);
        Prop("flowers.fbx", nature, new Vector3(-0.48f, E + WinBottom + 0.04f, R + 0.1f), 0f, 0.5f);
        Prop("flowers-tall.fbx", nature, new Vector3(0.48f, E + WinBottom + 0.04f, R + 0.1f), 90f, 0.45f);
        Prop("mushrooms.fbx", nature, new Vector3(-1.6f, E, -2.6f), 40f, 0.6f);
        Prop("mushrooms.fbx", nature, new Vector3(1.9f, E, 0.2f), 200f, 0.5f);
        Prop("stones.fbx", nature, new Vector3(-2.6f, E, 0.2f), 0f, 0.8f);
        Prop("flowers.fbx", nature, new Vector3(2.7f, E, 0.8f), 70f, 0.7f);

        // Outside: vines climbing the trunk, bushes at its foot, plants on the roof
        for (int i = 0; i < 16; i++)
        {
            float a = Rn(0f, 360f), len = Rn(3f, 12f);
            var p = Quaternion.Euler(0f, a, 0f) * Vector3.forward * (outer + 0.04f);
            var vine = Box("OuterVine", nature, new Vector3(p.x, Rn(len * 0.5f, E - len * 0.5f), p.z), new Vector3(0.18f, len, 0.06f), m.leaf);
            vine.rotation = Quaternion.Euler(0f, a, Rn(-6f, 6f));
        }
        for (int i = 0; i < 10; i++)
        {
            float a = i * 36f * Mathf.Deg2Rad;
            Prop("plant.fbx", nature, new Vector3(Mathf.Sin(a) * (outer + 0.6f), 0f, Mathf.Cos(a) * (outer + 0.6f)), Rn(0f, 360f), Rn(2.5f, 4f));
        }
        for (int i = 0; i < 5; i++)
        {
            float a = Rn(0f, 360f) * Mathf.Deg2Rad, d = Rn(0.5f, outer - 0.4f);
            Prop("plant.fbx", nature, new Vector3(Mathf.Sin(a) * d, E + H + 0.5f, Mathf.Cos(a) * d), Rn(0f, 360f), Rn(1.5f, 2.5f));
        }
    }

    // ---------------------------------------------------------------------
    // The glade below, reclaimed by nature
    // ---------------------------------------------------------------------

    static void BuildGlade(Mats m)
    {
        var glade = new GameObject("Glade").transform;
        var rnd = new System.Random(7);
        float Rn(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        Vector3 Around(Vector3 c, float r0, float r1)
        {
            float a = Rn(0f, 360f) * Mathf.Deg2Rad, d = Rn(r0, r1);
            return c + new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d);
        }

        Box("Ground", glade, new Vector3(0f, -0.5f, 0f), new Vector3(1000f, 1f, 1000f), m.grass);
        Disc("Clearing", glade, GladeCenter + Vector3.up * 0.01f, 38f, 0.01f, m.grassLight);
        var pond = Disc("Pond", glade, GladeCenter + new Vector3(7f, 0.03f, 6f), 10f, 0.02f, m.water);
        pond.localScale = new Vector3(10f, 0.02f, 7f);

        // Flowers everywhere in the clearing
        var flowers = new GameObject("Flowers").transform;
        flowers.SetParent(glade);
        string[] small = { "flowers.fbx", "flowers-tall.fbx", "flowers.fbx", "mushrooms.fbx" };
        for (int i = 0; i < 60; i++)
            Prop(small[i % small.Length], flowers, Around(GladeCenter, 0f, 17f), Rn(0f, 360f), Rn(1.2f, 2.4f));

        // Ruins at the edge of the clearing: broken, tilted, mossy columns
        var ruins = new GameObject("Ruins").transform;
        ruins.SetParent(glade);
        for (int i = 0; i < 7; i++)
        {
            float a = (i * 51f + Rn(-10f, 10f)) * Mathf.Deg2Rad, d = Rn(13f, 19f);
            var basePos = GladeCenter + new Vector3(Mathf.Sin(a) * d, -0.3f, Mathf.Cos(a) * d);
            float height = Rn(2.5f, 8f), width = Rn(1.1f, 1.7f);
            var col = Column("Column_" + i, ruins, basePos, width, height, i % 2 == 0 ? m.stone : m.mossStone);
            col.rotation = Quaternion.Euler(Rn(-14f, 14f), Rn(0f, 360f), Rn(-14f, 14f));
            Prop("plant.fbx", ruins, col.TransformPoint(new Vector3(0f, 1f, 0f)), Rn(0f, 360f), width * 1.2f);
        }
        ArchAt(ruins, GladeCenter + new Vector3(-9f, 0f, 12f), 6f, 6.5f, m);
        for (int i = 0; i < 9; i++)
            Prop(i % 2 == 0 ? "rocks.fbx" : "stones.fbx", ruins, Around(GladeCenter, 10f, 22f), Rn(0f, 360f), Rn(2f, 5f));

        // A ring of trees around the clearing, and a forest all around the tower
        var trees = new GameObject("Trees").transform;
        trees.SetParent(glade);
        for (int i = 0; i < 45; i++)
            Prop(i % 4 == 0 ? "tree-pine.fbx" : "tree.fbx", trees, Around(GladeCenter, 21f, 75f), Rn(0f, 360f), Rn(7f, 13f));
        for (int i = 0; i < 30; i++)
        {
            var p = Around(Vector3.zero, 9f, 60f);
            if ((p - GladeCenter).magnitude < 21f) continue;
            Prop("tree.fbx", trees, p, Rn(0f, 360f), Rn(7f, 12f));
        }

        // Red butterflies: a big swarm over the glade and a few by the window
        var red = Unlit("ButterflyRed", new Color(0.92f, 0.12f, 0.1f));
        Swarm("Butterflies_Glade", glade, GladeCenter, red, 24, 9f, 1.6f, 0.45f);
        Swarm("Butterflies_Window", glade, new Vector3(0f, E - 1.2f, 6.5f), red, 6, 2.5f, 1.2f, 0.22f);
    }

    static void Swarm(string name, Transform parent, Vector3 center, Material mat, int count, float radius, float height, float size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = center;
        var b = go.AddComponent<Butterflies>();
        b.wingMaterial = mat;
        b.count = count;
        b.radius = radius;
        b.height = height;
        b.wingSize = size;
    }

    static void ArchAt(Transform parent, Vector3 center, float span, float height, Mats m)
    {
        var arch = new GameObject("Arch").transform;
        arch.SetParent(parent);
        arch.SetPositionAndRotation(center, Quaternion.Euler(0f, 25f, 0f));
        const float w = 1.4f;
        var l = Column("Pillar_L", arch, Vector3.zero, w, height, m.stone);
        l.localPosition = new Vector3(-span * 0.5f, height * 0.5f, 0f);
        var r = Column("Pillar_R", arch, Vector3.zero, w, height * 0.7f, m.mossStone); // broken one
        r.localPosition = new Vector3(span * 0.5f, height * 0.35f, 0f);
        var lintel = Box("Lintel", arch, Vector3.zero, new Vector3(span * 0.75f, w * 0.7f, w), m.stone);
        lintel.localPosition = new Vector3(-span * 0.15f, height + w * 0.3f, 0f);
        lintel.localRotation = Quaternion.Euler(0f, 0f, -5f);
        Prop("plant.fbx", arch, arch.TransformPoint(new Vector3(-span * 0.4f, height + w * 0.65f, 0f)), 0f, 2.2f);
        Prop("flowers-tall.fbx", arch, arch.TransformPoint(new Vector3(span * 0.5f, height * 0.7f, 0f)), 0f, 1.6f);
    }

    // ---------------------------------------------------------------------
    // Mascot: stand-in built from primitives
    // ---------------------------------------------------------------------

    static Transform BuildMascot(Mats m, out Transform spyglass, out Transform pocket, out Transform eye)
    {
        var root = new GameObject("Mascot").transform;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(MascotModelPath);
        if (asset != null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name = "Model";
            go.transform.SetParent(root, false);
            FitToHeight(go.transform, 1f);
        }
        else
        {
            BuildStandIn(m, root);
        }

        // Spyglass (brass), held at the eye during the sequence. Its long axis is local +Y.
        spyglass = new GameObject("Spyglass").transform;
        spyglass.SetParent(root, false);
        Part("Tube_Wide", spyglass, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(0.085f, 0.09f, 0.085f), m.brass);
        Part("Tube_Narrow", spyglass, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.06f, 0.08f, 0.06f), m.brass);
        Part("Ring", spyglass, PrimitiveType.Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(0.1f, 0.015f, 0.1f), m.brassDark);

        pocket = MakePose("Spyglass_Pocket", root, Vector3.zero, Quaternion.identity);
        pocket.localPosition = new Vector3(0.3f, 0.2f, 0.2f);
        pocket.localRotation = Quaternion.identity;
        eye = MakePose("Spyglass_Eye", root, Vector3.zero, Quaternion.identity);
        eye.localPosition = new Vector3(0.12f, 0.55f, 0.42f);
        eye.localRotation = Quaternion.Euler(90f, 0f, 0f); // long axis forward
        spyglass.localPosition = pocket.localPosition;
        spyglass.gameObject.SetActive(false);

        return root;
    }

    /// <summary>Round white character with a light blue hood, purple scarf, teal backpack and brown boots,
    /// built from primitives. Faces +Z, feet at y = 0, about 0.9 m tall.</summary>
    static void BuildStandIn(Mats m, Transform root)
    {
        var model = new GameObject("Model").transform;
        model.SetParent(root, false);

        Part("Body", model, PrimitiveType.Sphere, new Vector3(0f, 0.47f, 0f), new Vector3(0.8f, 0.78f, 0.78f), m.white);
        Part("Hood", model, PrimitiveType.Sphere, new Vector3(0f, 0.62f, -0.07f), new Vector3(0.86f, 0.68f, 0.8f), m.hood);
        Part("HoodTip", model, PrimitiveType.Sphere, new Vector3(0f, 0.9f, -0.22f), new Vector3(0.22f, 0.22f, 0.22f), m.hood);
        Part("Scarf", model, PrimitiveType.Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(0.82f, 0.05f, 0.82f), m.scarf);
        Part("ScarfTail", model, PrimitiveType.Cube, new Vector3(0.2f, 0.19f, 0.36f), new Vector3(0.13f, 0.24f, 0.05f), m.scarf)
            .localRotation = Quaternion.Euler(0f, 0f, 12f);
        Part("Backpack", model, PrimitiveType.Cube, new Vector3(0f, 0.45f, -0.42f), new Vector3(0.46f, 0.46f, 0.22f), m.backpack);
        Part("BackpackFlap", model, PrimitiveType.Cube, new Vector3(0f, 0.6f, -0.535f), new Vector3(0.44f, 0.18f, 0.03f), m.backpackDark);
        Part("Boot_L", model, PrimitiveType.Sphere, new Vector3(-0.16f, 0.07f, 0.06f), new Vector3(0.24f, 0.15f, 0.32f), m.boots);
        Part("Boot_R", model, PrimitiveType.Sphere, new Vector3(0.16f, 0.07f, 0.06f), new Vector3(0.24f, 0.15f, 0.32f), m.boots);
        Part("Arm_L", model, PrimitiveType.Sphere, new Vector3(-0.39f, 0.36f, 0.06f), new Vector3(0.16f, 0.2f, 0.16f), m.white);
        Part("Arm_R", model, PrimitiveType.Sphere, new Vector3(0.39f, 0.36f, 0.06f), new Vector3(0.16f, 0.2f, 0.16f), m.white);
        Part("Eye_L", model, PrimitiveType.Sphere, new Vector3(-0.12f, 0.5f, 0.37f), new Vector3(0.075f, 0.09f, 0.05f), m.eyes);
        Part("Eye_R", model, PrimitiveType.Sphere, new Vector3(0.12f, 0.5f, 0.37f), new Vector3(0.075f, 0.09f, 0.05f), m.eyes);
        Part("Cheek_L", model, PrimitiveType.Sphere, new Vector3(-0.2f, 0.42f, 0.34f), new Vector3(0.08f, 0.04f, 0.02f), m.cheeks);
        Part("Cheek_R", model, PrimitiveType.Sphere, new Vector3(0.2f, 0.42f, 0.34f), new Vector3(0.08f, 0.04f, 0.02f), m.cheeks);
        Part("Pocket", model, PrimitiveType.Cube, new Vector3(0.3f, 0.24f, 0.2f), new Vector3(0.14f, 0.12f, 0.03f), m.backpack)
            .localRotation = Quaternion.Euler(0f, 35f, 0f);
    }

    static Transform Part(string name, Transform parent, PrimitiveType type, Vector3 localPos, Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    /// <summary>Scales a model to the given height and moves it so its parent's pivot is at its feet.
    /// The parent must be at the origin, unrotated.</summary>
    static void FitToHeight(Transform model, float height)
    {
        model.localPosition = Vector3.zero;
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        float s = b.size.y > 0.0001f ? height / b.size.y : 1f;
        model.localScale = model.localScale * s;
        model.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z) * s;
    }

    /// <summary>How far above the mattress the root must sit when lying on its back
    /// (the distance from the pivot to the back of the model). Root must be at the origin, unrotated.</summary>
    static float LyingLift(Transform root)
    {
        var model = root.Find("Model");
        if (model == null) return 0.4f;
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0.4f;
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return Mathf.Max(0.05f, -b.min.z);
    }

    // ---------------------------------------------------------------------
    // Cameras and post-processing
    // ---------------------------------------------------------------------

    static CinemachineBrain BuildMainCamera(Transform parent)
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
        return brain;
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
        bloom.threshold.Override(1.1f);
        bloom.intensity.Override(0.3f);
        bloom.scatter.Override(0.7f);

        var color = profile.Add<ColorAdjustments>(true);
        color.saturation.Override(8f);
        color.contrast.Override(5f);

        var white = profile.Add<WhiteBalance>(true);
        white.temperature.Override(10f);

        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.25f);
        vignette.smoothness.Override(0.5f);

        foreach (var component in profile.components)
            AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);

        var volume = new GameObject("Post Processing").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;
    }

    /// <summary>Black texture with a soft round hole, used as the spyglass view overlay.</summary>
    static Sprite BuildSpyglassMask()
    {
        string path = OutFolder + "/SpyglassMask.png";
        const int size = 512;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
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
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // ---------------------------------------------------------------------
    // UI: visual novel dialogue box, spyglass overlay, fade, title
    // ---------------------------------------------------------------------

    static void BuildUI(IntroSequence seq, Sprite spyglassMask)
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

        // Spyglass view: round hole in the middle, black bars on the sides
        var spy = MakeRect("SpyglassView", canvasGo.transform, Vector2.zero, Vector2.one);
        seq.spyglassOverlay = spy.gameObject.AddComponent<CanvasGroup>();
        seq.spyglassOverlay.blocksRaycasts = false;
        var circle = MakeRect("Lens", spy, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        circle.sizeDelta = new Vector2(1080f, 1080f);
        var lens = circle.gameObject.AddComponent<Image>();
        lens.sprite = spyglassMask;
        lens.raycastTarget = false;
        Fill(MakeRect("BarLeft", spy, new Vector2(0f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(-539f, 0f)), Color.black);
        Fill(MakeRect("BarRight", spy, new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(539f, 0f), Vector2.zero), Color.black);

        // Visual novel dialogue box
        var box = MakeRect("DialogueBox", canvasGo.transform, new Vector2(0.1f, 0.04f), new Vector2(0.9f, 0.26f));
        Fill(box, new Color(0.11f, 0.09f, 0.08f, 0.88f));
        seq.dialogueGroup = box.gameObject.AddComponent<CanvasGroup>();
        Fill(MakeRect("TopLine", box, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -4f), Vector2.zero), new Color(0.93f, 0.74f, 0.4f));

        var speaker = MakeRect("NameTag", box, new Vector2(0f, 1f), new Vector2(0f, 1f));
        speaker.pivot = new Vector2(0f, 0f);
        speaker.sizeDelta = new Vector2(380f, 60f);
        speaker.anchoredPosition = new Vector2(30f, -6f);
        Fill(speaker, new Color(0.93f, 0.74f, 0.4f));
        seq.speakerPanel = speaker.gameObject;
        seq.speakerText = Label(MakeRect("Name", speaker, Vector2.zero, Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, 0f)),
            "", 34f, TextAlignmentOptions.Left, new Color(0.16f, 0.11f, 0.06f), font);
        seq.speakerText.fontStyle = FontStyles.Bold;

        seq.bodyText = Label(MakeRect("Body", box, Vector2.zero, Vector2.one, new Vector2(48f, 40f), new Vector2(-48f, -36f)),
            "", 44f, TextAlignmentOptions.TopLeft, new Color(0.98f, 0.96f, 0.9f), font);

        seq.hintText = Label(MakeRect("Hint", box, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-420f, 12f), new Vector2(-28f, 56f)),
            "Space / Click  >", 26f, TextAlignmentOptions.BottomRight, new Color(0.93f, 0.74f, 0.4f), font);

        // Fade to/from black
        var fade = MakeRect("Fade", canvasGo.transform, Vector2.zero, Vector2.one);
        Fill(fade, Color.black);
        seq.fade = fade.gameObject.AddComponent<CanvasGroup>();
        seq.fade.blocksRaycasts = false;

        // Title card (on top of the fade)
        var title = MakeRect("Title", canvasGo.transform, Vector2.zero, Vector2.one);
        seq.titleGroup = title.gameObject.AddComponent<CanvasGroup>();
        seq.titleGroup.alpha = 0f;
        var titleText = Label(MakeRect("Name", title, new Vector2(0f, 0.42f), new Vector2(1f, 0.62f)),
            "ABI.change", 140f, TextAlignmentOptions.Center, new Color(0.95f, 0.85f, 0.6f), font);
        titleText.fontStyle = FontStyles.Bold;
    }

    static void Fill(RectTransform rt, Color color)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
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
    // Materials and geometry helpers
    // ---------------------------------------------------------------------

    class Mats
    {
        public readonly Material stone = Lit("Stone", new Color(0.66f, 0.62f, 0.55f));
        public readonly Material stoneLight = Lit("StoneLight", new Color(0.78f, 0.74f, 0.66f));
        public readonly Material stoneDark = Lit("StoneDark", new Color(0.42f, 0.38f, 0.33f));
        public readonly Material mossStone = Lit("MossStone", new Color(0.47f, 0.53f, 0.36f));
        public readonly Material moss = Lit("Moss", new Color(0.32f, 0.5f, 0.22f));
        public readonly Material leaf = Lit("Leaf", new Color(0.26f, 0.48f, 0.2f));
        public readonly Material wood = Lit("Wood", new Color(0.55f, 0.36f, 0.22f));
        public readonly Material woodDark = Lit("WoodDark", new Color(0.36f, 0.24f, 0.16f));
        public readonly Material mattress = Lit("Mattress", new Color(0.93f, 0.91f, 0.86f));
        public readonly Material blanket = Lit("Blanket", new Color(0.78f, 0.45f, 0.35f));
        public readonly Material rug = Lit("Rug", new Color(0.62f, 0.32f, 0.28f));
        public readonly Material grass = Lit("Grass", new Color(0.33f, 0.55f, 0.24f));
        public readonly Material grassLight = Lit("GrassLight", new Color(0.46f, 0.66f, 0.3f));
        public readonly Material water = Lit("Water", new Color(0.3f, 0.55f, 0.62f), 0.85f);

        // Mascot
        public readonly Material white = Lit("MascotWhite", new Color(0.97f, 0.96f, 0.94f), 0.3f);
        public readonly Material hood = Lit("MascotHood", new Color(0.62f, 0.82f, 0.96f), 0.2f);
        public readonly Material scarf = Lit("MascotScarf", new Color(0.56f, 0.34f, 0.76f));
        public readonly Material backpack = Lit("MascotBackpack", new Color(0.13f, 0.6f, 0.57f));
        public readonly Material backpackDark = Lit("MascotBackpackDark", new Color(0.08f, 0.44f, 0.42f));
        public readonly Material boots = Lit("MascotBoots", new Color(0.46f, 0.29f, 0.16f));
        public readonly Material eyes = Lit("MascotEyes", new Color(0.06f, 0.06f, 0.08f), 0.8f);
        public readonly Material cheeks = Lit("MascotCheeks", new Color(0.96f, 0.6f, 0.64f));
        public readonly Material brass = Lit("Brass", new Color(0.82f, 0.62f, 0.3f), 0.6f, 0.9f);
        public readonly Material brassDark = Lit("BrassDark", new Color(0.55f, 0.4f, 0.2f), 0.5f, 0.9f);
    }

    static Material Lit(string name, Color color, float smoothness = 0.12f, float metallic = 0f)
    {
        string path = OutFolder + "/M_Intro_" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Unlit(string name, Color color)
    {
        string path = OutFolder + "/M_Intro_" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Cull", 0f); // wings are visible from both sides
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

    static Transform BoxLocal(string name, Transform parent, Vector3 localPosition, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    /// <summary>Flat cylinder. halfHeight is half its thickness.</summary>
    static Transform Disc(string name, Transform parent, Vector3 center, float diameter, float halfHeight, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.position = center;
        go.transform.localScale = new Vector3(diameter, halfHeight, diameter);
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
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static void AddToBuildSettings(string path)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == path)) return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
