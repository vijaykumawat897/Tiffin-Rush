using UnityEngine;

namespace TiffinRush.Delivery
{
    /// <summary>
    /// Old floating 3D arrow above the scooter. Replaced by the corner minimap, so it is
    /// hidden by default; tick "Visible" to bring it back. New scenes no longer create it.
    /// </summary>
    public class GuideArrow : MonoBehaviour
    {
        public bool visible = false;
        public float bobAmplitude = 0.08f;
        public float bobSpeed = 3f;

        Vector3 baseLocalPosition;
        Renderer[] renderers;

        void Awake()
        {
            baseLocalPosition = transform.localPosition;
            renderers = GetComponentsInChildren<Renderer>();
        }

        void LateUpdate()
        {
            var manager = DeliveryManager.Instance;
            Transform target = manager ? manager.CurrentTarget : null;
            bool show = visible && target != null;
            foreach (var r in renderers) r.enabled = show;
            if (!show) return;

            Vector3 direction = target.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            transform.localPosition = baseLocalPosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmplitude);
        }
    }
}
