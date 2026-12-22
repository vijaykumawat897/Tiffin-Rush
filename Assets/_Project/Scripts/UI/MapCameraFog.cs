using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TiffinRush.UI
{
    /// <summary>
    /// The street haze is scene-wide fog, measured from the camera. The map cameras look down
    /// from 150 m and more, so it would wash their pictures out: fog is switched off while they
    /// render and back on after.
    /// </summary>
    public static class MapCameraFog
    {
        static readonly HashSet<Camera> clear = new HashSet<Camera>();
        static bool hooked, restore, fogWasOn;

        public static void KeepClear(Camera camera)
        {
            clear.RemoveWhere(c => !c);
            clear.Add(camera);
            if (hooked) return;
            hooked = true;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        static void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (!clear.Contains(camera)) return;
            fogWasOn = RenderSettings.fog;
            RenderSettings.fog = false;
            restore = true;
        }

        static void End(ScriptableRenderContext context, Camera camera)
        {
            if (!restore || !clear.Contains(camera)) return;
            RenderSettings.fog = fogWasOn;
            restore = false;
        }
    }
}
