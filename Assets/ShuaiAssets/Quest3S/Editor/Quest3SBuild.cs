using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

// Runs before static batching. Only the build copy of the full scene is changed.
public sealed class Quest3SBuild : IProcessSceneWithReport
{
    public const string ScenePath = "Assets/ShuaiAssets/MultiMrTryBiggerPlace.unity";
    const string Root = "Assets/ShuaiAssets/Quest3S/";
    public int callbackOrder => -10000;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report != null && report.summary.platform == BuildTarget.Android && scene.path == ScenePath)
            Apply(scene);
    }

    static T Load<T>(string path) where T : UnityEngine.Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(Root + path);
        if (asset == null) throw new BuildFailedException("Missing Quest asset: " + path);
        return asset;
    }

    static bool IsTarget(Mesh mesh)
    {
        string path = AssetDatabase.GetAssetPath(mesh);
        const string models = "Assets/ShuaiAssets/Model/";
        switch (mesh.name)
        {
            case "Plane.017": case "Plane.027": return path == models + "mouse_keyboard.fbx";
            case "Ultrawide Monitor": return path == models + "ultrawide-monitor/source/Ultrawide Monitor/Ultrawide Monitor/Ultrawide Monitor.fbx";
            case "Cable head": return path == models + "PowerStrip_head2.fbx";
            case "Circle.002": return path == models + "PowerStrip_body.fbx";
            case "UNlogo": return path == models + "UnLogo.fbx";
            default: return false;
        }
    }

    static long Triangles(Mesh mesh)
    {
        long n = 0;
        for (int i = 0; i < mesh.subMeshCount; i++) n += mesh.GetIndexCount(i) / 3;
        return n;
    }

    // Also used for validation on an isolated editor preview.
    public static void Apply(Scene scene)
    {
        if (scene.path != ScenePath || (!BuildPipeline.isBuildingPlayer && !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(scene)))
            throw new InvalidOperationException("Quest substitutions require a build or preview scene.");

        var roots = scene.GetRootGameObjects();
        int count = 0;
        long before = 0, after = 0;
        foreach (var filter in roots.SelectMany(root => root.GetComponentsInChildren<MeshFilter>(true)))
        {
            var source = filter.sharedMesh;
            if (!source || !IsTarget(source)) continue;
            var mobile = Load<Mesh>("Meshes/" + source.name + ".asset");
            if (mobile.subMeshCount != source.subMeshCount || (mobile.bounds.size - source.bounds.size).sqrMagnitude > 0.000001f)
            {
                Debug.LogWarning("Quest mesh differs from source, keeping original: " + source.name);
                continue;
            }
            filter.sharedMesh = mobile;
            before += Triangles(source);
            after += Triangles(mobile);
            count++;
        }

        foreach (var tutorial in roots.SelectMany(root => root.GetComponentsInChildren<StartTutorioManager>(true)))
        {
            ReplaceGrabPage(tutorial.tutorialUI3);
            ReplaceClip(tutorial.tutorialUI4, "TapWatchVideo", "Watch");
            ReplaceClip(tutorial.tutorialUI5, "0509 tutorio guide-1", "Teleport");
        }
        int trimmed = TrimSmallShadows(roots.SelectMany(root => root.GetComponentsInChildren<Renderer>(true)));
        bool passthrough = roots.Any(root => root.GetComponentInChildren<OVRPassthroughLayer>(true));
        foreach (var manager in roots.SelectMany(root => root.GetComponentsInChildren<OVRManager>(true)))
        {
            // Otherwise OVRManager replaces the MSAA level of the URP asset at runtime.
            manager.useRecommendedMSAALevel = false;
            // The service has a per-frame cost even when no layer shows it.
            if (!passthrough) manager.isInsightPassthroughEnabled = false;
        }
        Debug.Log($"[Quest3S] shadow casting off on {trimmed} small renderers, passthrough layers present: {passthrough}");

        int players = roots.Sum(root => root.GetComponentsInChildren<VideoPlayer>(true).Length);
        Debug.Log($"[Quest3S] {count} mesh instances, {before} -> {after} triangles, {players} video players including TVs");
    }

    // Small props are drawn again for every shadow cascade, for a shadow of a few texels.
    // Uses the saved size: plants that scale up from zero at runtime are saved at full size.
    public static int TrimSmallShadows(System.Collections.Generic.IEnumerable<Renderer> renderers)
    {
        int count = 0;
        foreach (var renderer in renderers)
        {
            if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) || renderer.shadowCastingMode != ShadowCastingMode.On) continue;
            Vector3 size = renderer.bounds.size;
            float largest = Mathf.Max(size.x, size.y, size.z);
            if (largest <= 0f || largest >= 0.3f) continue; // zero: mesh is generated at runtime
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            count++;
        }
        return count;
    }

    static void ReplaceClip(GameObject page, string expected, string name)
    {
        foreach (var player in page.GetComponentsInChildren<VideoPlayer>(true))
        {
            if (player.clip == null || player.clip.name != expected) continue;
            player.clip = Load<VideoClip>("Video/" + name + ".mp4");
            player.audioOutputMode = VideoAudioOutputMode.None;
        }
    }

    static void ReplaceGrabPage(GameObject page)
    {
        // Top row left to right, then bottom row. The original five square RawImages
        // keep their individual transforms and curved UI effects.
        string[] order = { "GrabHightObj", "0509 tutorio guide-3", "0509 tutorio guide-2",
                           "0509 tutorio guide-5", "0509 tutorio guide-4" };
        var players = page.GetComponentsInChildren<VideoPlayer>(true);
        var tiles = order.Select(name => players.FirstOrDefault(v => v.clip && v.clip.name == name)).ToArray();
        if (players.Length != order.Length || tiles.Any(v => !v || !v.GetComponent<RawImage>() ||
                v.GetComponent<RawImage>().texture != v.targetTexture))
        {
            Debug.LogWarning("Quest tutorial layout changed, keeping original grab videos.");
            return;
        }
        var target = Load<RenderTexture>("Video/GrabAtlas.renderTexture");
        for (int i = 0; i < tiles.Length; i++)
        {
            var image = tiles[i].GetComponent<RawImage>();
            image.texture = target;
            // Half a texel inset prevents bleeding at the tile borders.
            image.uvRect = new Rect((i % 3 * 512 + 0.5f) / 1536, ((1 - i / 3) * 512 + 0.5f) / 1024,
                                    511f / 1536, 511f / 1024);
            if (i > 0) UnityEngine.Object.DestroyImmediate(tiles[i]);
        }
        tiles[0].clip = Load<VideoClip>("Video/GrabAtlas.mp4");
        tiles[0].targetTexture = target;
        tiles[0].audioOutputMode = VideoAudioOutputMode.None;
        tiles[0].aspectRatio = VideoAspectRatio.Stretch;
    }
}
