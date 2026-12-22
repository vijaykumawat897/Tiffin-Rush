using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;

namespace TiffinRush.Vehicle
{
    /// <summary>
    /// What the scooter's condition feels like on the road (tiers in UpgradeCatalog.TierOf):
    /// Battered wobbles, Heavily damaged trails white smoke, Critical trails dark smoke, throws
    /// sparks and sputters, Wrecked kills the engine: the rider pushes, or calls a paid tow to
    /// the garage. Top speed and acceleration come from ScooterSetup.
    /// </summary>
    [RequireComponent(typeof(ScooterController))]
    public class ScooterCondition : MonoBehaviour
    {
        public static ScooterCondition Instance { get; private set; }

        [Tooltip("Where the exhaust is, in the scooter's local space.")]
        public Vector3 exhaustLocal = new Vector3(0.14f, 0.32f, -0.9f);

        ScooterController scooter;
        ParticleSystem smoke, sparks;
        ConditionTier tier = ConditionTier.Good;
        bool tierKnown;
        float nextSputter, sputterUntil, nextSparks;
        float dieAt = -1f;  // when a dying engine gives out with a bang
        ScooterAudio sound;

        public ConditionTier Tier => tier;
        /// <summary>Smoke puffs per second right now (0 = none).</summary>
        public float SmokeRate { get; private set; }
        /// <summary>True while sputtering: the failing engine has cut out for a moment.</summary>
        public bool Sputtering => scooter && scooter.PowerFactor < 0.99f;
        /// <summary>Tows called this session (tests).</summary>
        public int Tows { get; private set; }
        /// <summary>True for the second or two between hitting 0% and the bang: the engine is dying.</summary>
        public bool Dying => dieAt > 0f;
        /// <summary>Engines that have blown this session (tests).</summary>
        public int Blowups { get; private set; }

        void Awake()
        {
            Instance = this;
            scooter = GetComponent<ScooterController>();
            sound = GetComponent<ScooterAudio>();
            BuildParticles();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var profile = RiderProfile.Instance;
            float condition = profile ? profile.Condition : 1f;
            var now = UpgradeCatalog.TierOf(condition);
            // Warn when it gets worse (not when a damaged scooter is loaded from a save).
            if (tierKnown && now > tier)
            {
                if (now == ConditionTier.Wrecked) StartDying(); // the warning comes with the bang
                else if (DeliveryManager.Instance) DeliveryManager.Instance.ShowMessage(UpgradeCatalog.TierWarning(now), 4f);
            }
            if (now != ConditionTier.Wrecked) dieAt = -1f; // repaired in time
            tier = now;
            tierKnown = true;
            if (Dying && Time.time >= dieAt) Blowup();

            scooter.Wobble = UpgradeCatalog.ConditionWobble(condition);
            scooter.EngineWorks = tier != ConditionTier.Wrecked || Dying;
            UpdateSputter();
            UpdateEffects();
            UpdateTow();
        }

        // ------------------------------------------------------------------ The engine dies

        void StartDying()
        {
            dieAt = Time.time + Random.Range(1.3f, 1.9f);
            if (sound) sound.PlayDying(dieAt - Time.time);
        }

        /// <summary>The bang at 0%: a burst of black smoke and sparks, and the engine is dead.</summary>
        void Blowup()
        {
            dieAt = -1f;
            Blowups++;
            if (sound) sound.PlayBoom();
            Vector3 at = smoke.transform.position;
            var cloud = new ParticleSystem.EmitParams();
            for (int i = 0; i < 34; i++)
            {
                cloud.position = at + Random.insideUnitSphere * 0.3f;
                cloud.velocity = new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(0.8f, 2.6f), Random.Range(-1.6f, 1.6f));
                cloud.startSize = Random.Range(0.9f, 1.8f);
                cloud.startLifetime = Random.Range(2.2f, 3.4f);
                float grey = Random.Range(0.04f, 0.14f);
                cloud.startColor = new Color(grey, grey, grey, 0.95f);
                smoke.Emit(cloud, 1);
            }
            var burst = new ParticleSystem.EmitParams();
            for (int i = 0; i < 45; i++)
            {
                burst.position = at;
                burst.velocity = Random.insideUnitSphere * 4f + Vector3.up * Random.Range(2.5f, 5.5f);
                burst.startLifetime = Random.Range(0.4f, 0.9f);
                burst.startSize = Random.Range(0.05f, 0.11f);
                burst.startColor = Color.Lerp(new Color(1f, 0.9f, 0.4f), new Color(1f, 0.4f, 0.08f), Random.value);
                sparks.Emit(burst, 1);
            }
            if (DeliveryManager.Instance)
                DeliveryManager.Instance.ShowMessage(UpgradeCatalog.TierWarning(ConditionTier.Wrecked) + " Push it, or press E to call a tow.", 4f);
        }

        // A failing engine cuts out now and then for a moment; a dying one lurches.
        void UpdateSputter()
        {
            if (Dying) { scooter.PowerFactor = Mathf.Lerp(0.15f, 1f, Mathf.PerlinNoise(Time.time * 9f, 4.2f)); return; }
            if (tier != ConditionTier.Critical) { scooter.PowerFactor = 1f; return; }
            if (Time.time >= nextSputter)
            {
                sputterUntil = Time.time + Random.Range(0.25f, 0.6f);
                nextSputter = sputterUntil + Random.Range(1.5f, 4f);
            }
            scooter.PowerFactor = Time.time < sputterUntil ? 0.1f : 1f;
        }

        void UpdateEffects()
        {
            SmokeRate = tier switch
            {
                ConditionTier.HeavilyDamaged => 7f,
                ConditionTier.Critical => 16f,
                ConditionTier.Wrecked => Dying ? 28f : 5f,
                _ => 0f
            };
            var emission = smoke.emission;
            emission.rateOverTime = SmokeRate;
            var main = smoke.main;
            main.startColor = tier == ConditionTier.HeavilyDamaged ? new Color(0.95f, 0.95f, 0.95f, 0.75f) : new Color(0.3f, 0.3f, 0.32f, 0.9f);

            // Sparks: a shower every second or so while a critical scooter is moving.
            if (tier == ConditionTier.Critical && scooter.SpeedKmh > 5f && Time.time >= nextSparks)
            {
                sparks.Emit(Random.Range(6, 14));
                nextSparks = Time.time + Random.Range(0.4f, 1.4f);
            }
        }

        // ------------------------------------------------------------------ Tow

        /// <summary>Text for the HUD while the scooter is wrecked, or null.</summary>
        public string Prompt
        {
            get
            {
                if (tier != ConditionTier.Wrecked || Dying || !GarageZone.Instance) return null;
                if (GarageZone.Instance.PlayerInside) return null; // the garage's own prompt: repair here
                return $"Press E / (A): tow to {GarageZone.Instance.displayName} (Rs {UpgradeCatalog.TowFee})";
            }
        }

        void UpdateTow()
        {
            if (Prompt == null || !scooter.InputEnabled || Time.timeScale == 0f || !GameInput.InteractPressed) return;
            var flow = GameFlow.Instance;
            if (flow && flow.State != GameState.Playing) return;
            // E belongs to whatever else is on screen first (an order, a pickup, a pump).
            var deliveries = DeliveryManager.Instance;
            if (deliveries && (deliveries.OfferTakesInput || !string.IsNullOrEmpty(deliveries.Prompt))) return;
            foreach (var station in FuelStation.All) if (station.Prompt != null) return;
            Tow();
        }

        /// <summary>Pays for a tow (what the rider can afford) and lands the scooter at the garage.</summary>
        public void Tow()
        {
            var garage = GarageZone.Instance;
            if (!garage) return;
            int paid = 0;
            var profile = RiderProfile.Instance;
            if (profile)
            {
                paid = Mathf.Min(UpgradeCatalog.TowFee, profile.Money);
                if (paid > 0 && profile.TrySpend(paid))
                {
                    if (ShiftManager.Instance) ShiftManager.Instance.RecordFuelExpense(paid);
                    profile.Save();
                }
                else paid = 0;
            }
            var t = garage.transform;
            scooter.TeleportTo(new Vector3(t.position.x, t.position.y + 0.3f, t.position.z), Quaternion.Euler(0f, t.eulerAngles.y, 0f));
            Tows++;
            if (DeliveryManager.Instance)
                DeliveryManager.Instance.ShowMessage($"Towed to {garage.displayName}" + (paid > 0 ? $" for Rs {paid}" : "") + ". Repair the scooter here to ride on.", 4f);
        }

        // ------------------------------------------------------------------ Particles

        void BuildParticles()
        {
            var material = new Material(Shader.Find("Sprites/Default")) { name = "Scooter Smoke (runtime)" };
            material.mainTexture = SoftDot();

            var exhaust = new GameObject("Exhaust").transform;
            exhaust.SetParent(transform, false);
            exhaust.gameObject.layer = gameObject.layer; // hidden from the city map like the scooter
            exhaust.localPosition = exhaustLocal;
            exhaust.localRotation = Quaternion.Euler(-160f, 0f, 0f); // back and a little up

            smoke = MakeSystem("Smoke", exhaust, material);
            var main = smoke.main;
            main.startLifetime = 2f;
            main.startSpeed = 0.8f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.7f);
            main.gravityModifier = -0.06f;
            main.maxParticles = 120;
            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 0.04f;
            var size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 3.2f));
            var fade = smoke.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var emission = smoke.emission;
            emission.rateOverTime = 0f;

            sparks = MakeSystem("Sparks", exhaust, material);
            var sm = sparks.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
            sm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.3f), new Color(1f, 0.45f, 0.1f));
            sm.gravityModifier = 1.2f;
            sm.maxParticles = 60;
            var ss = sparks.shape;
            ss.shapeType = ParticleSystemShapeType.Cone;
            ss.angle = 35f;
            ss.radius = 0.05f;
            var se = sparks.emission;
            se.rateOverTime = 0f;
        }

        static ParticleSystem MakeSystem(string name, Transform parent, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true;
            main.loop = true;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            ps.Play();
            return ps;
        }

        /// <summary>A soft round puff: white, fading to clear at the edge.</summary>
        static Texture2D SoftDot()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Soft Dot", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                byte a = (byte)(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - d) * 1.6f)) * 255f);
                px[y * n + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
