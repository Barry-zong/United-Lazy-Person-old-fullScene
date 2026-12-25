#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

// The Oculus plugin starts with foveation at 0, so URP's foveated passes stay off until a script sets a level.
static class QuestFoveation
{
    const float Level = 0.5f; // 0 off, below 0.33 low, below 0.66 medium, up to 1 high
    static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init() => Application.onBeforeRender += Apply;

    static void Apply()
    {
        SubsystemManager.GetSubsystems(displays);
        if (displays.Count == 0 || !displays[0].running) return;
        Application.onBeforeRender -= Apply;
        displays[0].foveatedRenderingLevel = Level;
        Debug.Log("[Quest3S] foveation " + displays[0].foveatedRenderingLevel);
    }
}
#endif
