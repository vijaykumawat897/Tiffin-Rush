using UnityEngine;

namespace TiffinRush.CameraSystem
{
    /// <summary>Slow aerial orbit around the town behind the main menu. Runs on unscaled time.</summary>
    public class MenuCameraOrbit : MonoBehaviour
    {
        public Vector3 center = new Vector3(125f, 0f, 125f);
        public float radius = 170f;
        public float height = 75f;
        public float degreesPerSecond = 4f;
        public float lookHeight = 0f;

        float angle = 225f;

        void LateUpdate()
        {
            angle += degreesPerSecond * Time.unscaledDeltaTime;
            float rad = angle * Mathf.Deg2Rad;
            transform.position = center + new Vector3(Mathf.Cos(rad) * radius, height, Mathf.Sin(rad) * radius);
            transform.LookAt(center + Vector3.up * lookHeight);
        }
    }
}
