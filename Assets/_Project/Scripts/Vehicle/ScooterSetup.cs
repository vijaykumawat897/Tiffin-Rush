using UnityEngine;
using TiffinRush.Core;

namespace TiffinRush.Vehicle
{
    /// <summary>
    /// Turns the rider's garage (upgrades, paint, petrol or electric, condition) into the
    /// scooter's actual numbers and looks. Re-applies whenever the garage changes.
    /// </summary>
    [RequireComponent(typeof(ScooterController))]
    public class ScooterSetup : MonoBehaviour
    {
        public static ScooterSetup Instance { get; private set; }

        [Tooltip("Renderers that take the paint colour (body panels).")]
        public Renderer[] paintedParts;
        [Tooltip("Shown only on the electric scooter.")]
        public GameObject electricTrim;

        ScooterController scooter;
        ScooterFuel fuel;
        ScooterAudio audioFx;
        Material paint;
        RiderProfile profile;

        void Awake()
        {
            Instance = this;
            scooter = GetComponent<ScooterController>();
            fuel = GetComponent<ScooterFuel>();
            audioFx = GetComponent<ScooterAudio>();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (profile) profile.GarageChanged -= Apply;
            if (paint) Destroy(paint);
        }

        void Start()
        {
            profile = RiderProfile.Instance;
            if (profile) profile.GarageChanged += Apply;
            Apply();
        }

        public void Apply()
        {
            if (!profile) return;
            bool electric = profile.UseElectric;
            int engine = profile.UpgradeLevel(UpgradeId.Engine);
            int brakes = profile.UpgradeLevel(UpgradeId.Brakes);
            int tank = profile.UpgradeLevel(UpgradeId.FuelTank);

            scooter.maxSpeedKmh = UpgradeCatalog.TopSpeedKmh(engine) * UpgradeCatalog.ConditionSpeedFactor(profile.Condition);
            scooter.acceleration = UpgradeCatalog.Acceleration(engine, electric);
            scooter.brakeDeceleration = UpgradeCatalog.BrakeDeceleration(brakes);
            scooter.lateralGrip = UpgradeCatalog.Grip(brakes);

            if (fuel)
            {
                fuel.SetElectric(electric);
                fuel.tankRangeKm = UpgradeCatalog.RangeKm(tank, electric);
                fuel.capacity = UpgradeCatalog.TankCapacity(tank, electric);
                fuel.fullTankPrice = UpgradeCatalog.FullTankPrice(tank, electric);
            }
            if (audioFx) audioFx.electric = electric;
            if (electricTrim) electricTrim.SetActive(electric);
            ApplyPaint(UpgradeCatalog.Paints[profile.Paint].color);
        }

        void ApplyPaint(Color color)
        {
            if (paintedParts == null || paintedParts.Length == 0) return;
            if (!paint)
            {
                var source = paintedParts[0] ? paintedParts[0].sharedMaterial : null;
                if (!source) return;
                paint = new Material(source) { name = "Scooter Paint (runtime)" };
                foreach (var r in paintedParts)
                    if (r) r.sharedMaterial = paint;
            }
            paint.SetColor("_BaseColor", color);
            paint.color = color;
        }

        /// <summary>
        /// Crash wear on the scooter. Returns a short note for the crash message when the
        /// scooter is getting worn, or null.
        /// </summary>
        public string ApplyCrash(float impact)
        {
            if (!profile) return null;
            float before = profile.Condition;
            profile.DamageScooter(UpgradeCatalog.ConditionLoss(impact));
            float after = profile.Condition;
            if (after >= UpgradeCatalog.WornCondition) return null;
            return before >= UpgradeCatalog.WornCondition
                ? $"Scooter worn ({after * 100f:0}%) - it is slower now. Repair at the garage."
                : $"Scooter {after * 100f:0}%.";
        }
    }
}
