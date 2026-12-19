using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TiffinRush.CameraSystem;
using TiffinRush.Delivery;

namespace TiffinRush.EditorTools
{
    /// <summary>
    /// Renders the prototype scene to PNG files without entering Play mode.
    /// Menu: Tiffin Rush > Capture Screenshots. Files go to the project's Screenshots folder.
    /// </summary>
    public static class PrototypeScreenshot
    {
        const int Width = 1600, Height = 900;

        [MenuItem("Tiffin Rush/Capture Screenshots", priority = 20)]
        public static void Capture()
        {
            if (!File.Exists(PrototypeSceneBuilder.ScenePath))
            {
                Debug.LogError("[TiffinRush] Build the prototype scene first.");
                return;
            }
            if (EditorSceneManager.GetActiveScene().path != PrototypeSceneBuilder.ScenePath)
                EditorSceneManager.OpenScene(PrototypeSceneBuilder.ScenePath);

            bool asyncShaders = EditorSettings.asyncShaderCompilation;
            EditorSettings.asyncShaderCompilation = false; // avoid cyan placeholder shaders in captures
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
            Directory.CreateDirectory(folder);

            var cam = Camera.main;
            var follow = cam.GetComponent<FollowCamera>();
            Vector3 savedPos = cam.transform.position;
            Quaternion savedRot = cam.transform.rotation;

            // Light up one restaurant beacon so the shot shows the delivery marker.
            var restaurant = Array.Find(UnityEngine.Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.InstanceID),
                p => p.kind == DeliveryPointKind.Restaurant);
            if (restaurant) restaurant.SetHighlighted(true);

            try
            {
                if (follow) follow.SnapToTarget();
                Render(cam, Path.Combine(folder, "prototype_chase.png"));

                cam.transform.position = new Vector3(-60f, 140f, -60f);
                cam.transform.LookAt(new Vector3(125f, 0f, 125f));
                Render(cam, Path.Combine(folder, "prototype_overview.png"));
            }
            finally
            {
                if (restaurant) restaurant.SetHighlighted(false);
                cam.transform.SetPositionAndRotation(savedPos, savedRot);
                EditorSettings.asyncShaderCompilation = asyncShaders;
            }
            Debug.Log($"[TiffinRush] Screenshots saved to {folder}");
        }

        static void Render(Camera cam, string path)
        {
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render(); // first frame warms up post-processing (colour grading LUT)
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null;
            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
