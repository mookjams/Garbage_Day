using UnityEngine;
using GarbageDay.Collect;

namespace GarbageDay.Fx
{
    /// <summary>
    /// A cloud of flies that reacts to what's happening to the thing it's attached to.
    ///
    /// The particles are plain billboards - camera-facing cards - so the art is entirely
    /// a texture on the material. Nothing here knows or cares what a fly looks like.
    ///
    /// WHY IT REACTS AT ALL
    /// A constant swarm reads as wallpaper within about ten seconds. Tying the density to
    /// state costs almost nothing and does two useful things: it makes a burst bag
    /// visibly worse than an intact one, which is the penalty the game already has but
    /// never showed; and flies scattering when you grab a bag is the sort of small
    /// reaction that makes a world feel like it noticed you.
    ///
    /// Emission RATE is eased rather than snapped. Flies appearing all at once looks like
    /// a spawn; flies gathering looks like flies.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public class FlySwarm : MonoBehaviour
    {
        [Header("Setup")]
        [Tooltip("What these flies belong to. Auto-assigned to the bin or bag on this " +
                 "object or its parents.\n\n" +
                 "Only used to read state - the swarm never changes anything about it.")]
        [SerializeField] private Collectable owner;

        [Header("How many flies")]
        [Tooltip("Flies per second on an undisturbed bag. Default 6.\n\n" +
                 "Combined with a ~2s lifetime that settles at roughly a dozen in the air.\n" +
                 "  2  = the odd fly, barely noticeable\n" +
                 "  6  = a bag you'd rather not stand next to  <- default\n" +
                 "  20 = biblical; funny once, then it's just noise")]
        [SerializeField] private float restingRate = 6f;

        [Tooltip("Flies per second once it has split open. Default 18.\n\n" +
                 "Three times the resting rate, so a burst bag is visibly worse from " +
                 "across the street. This is the mess penalty finally being shown rather " +
                 "than only counted.")]
        [SerializeField] private float burstRate = 18f;

        [Tooltip("Flies per second while it's being carried or thrown. Default 1.\n\n" +
                 "Near zero, because the swarm scatters when disturbed. Set equal to " +
                 "Resting Rate if you'd rather the flies follow it around regardless.")]
        [SerializeField] private float disturbedRate = 1f;

        [Header("What counts as disturbed")]
        [Tooltip("Speed, in m/s, above which the flies scatter. Default 1.2.\n\n" +
                 "Being carried counts as disturbed on its own, whatever the speed. This " +
                 "is for a bag that's been thrown, rolled or nudged by the truck.\n\n" +
                 "Lower = twitchy, flies scatter if anything touches it.\n" +
                 "Higher = only a proper throw disperses them.")]
        [SerializeField] private float disturbSpeed = 1.2f;

        [Tooltip("Seconds the flies take to gather or scatter. Default 1.5.\n\n" +
                 "This is the whole reason it reads as behaviour rather than a switch. " +
                 "Short values (0.2) make the swarm pop in and out, which looks like a " +
                 "bug in the effect.")]
        [SerializeField] private float settleTime = 1.5f;

        private ParticleSystem _particles;
        private ParticleSystem.EmissionModule _emission;
        private Rigidbody _body;
        private float _rate;

        private void Awake()
        {
            _particles = GetComponent<ParticleSystem>();
            _emission = _particles.emission;

            if (owner == null) owner = GetComponentInParent<Collectable>();

            // Found directly rather than via owner.Body, which is only assigned during
            // Collectable's own Awake - and Unity gives no ordering guarantee between two
            // Awakes, so half the bags would silently never detect being thrown.
            _body = GetComponentInParent<Rigidbody>();

            // Start where we'll end up, so a bag sitting on the kerb at scene load already
            // has its flies rather than visibly recruiting them.
            _rate = TargetRate();
            _emission.rateOverTime = _rate;
        }

        private void Update()
        {
            float target = TargetRate();

            // Unscaled would keep the flies moving while the game is paused, which is
            // exactly the sort of detail that makes a pause menu feel broken.
            _rate = Mathf.MoveTowards(_rate, target,
                                      Mathf.Abs(burstRate - disturbedRate) /
                                      Mathf.Max(0.05f, settleTime) * Time.deltaTime);

            _emission.rateOverTime = _rate;
        }

        private float TargetRate()
        {
            if (owner == null) return restingRate;

            // Collected: it's inside the truck. Nothing to hang around.
            if (owner.IsDelivered) return 0f;

            if (owner.IsHeld) return disturbedRate;

            if (_body != null && _body.linearVelocity.sqrMagnitude > disturbSpeed * disturbSpeed)
                return disturbedRate;

            // A split bag is the worst case, so it gets the most flies. Asked via the
            // TrashBag rather than a shared flag, because a knocked-over BIN isn't
            // permanently open the way a burst bag is - it gets stood back up.
            if (owner is TrashBag bag && bag.HasBurst) return burstRate;

            return restingRate;
        }
    }
}
