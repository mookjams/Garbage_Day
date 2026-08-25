using System;
using UnityEngine;
using GarbageDay.Collect;

namespace GarbageDay.Bins
{
    /// <summary>
    /// A painted footprint on the kerb showing where one bin belongs.
    ///
    /// Step 8 of the core loop is "players return bins", which is impossible to do
    /// deliberately if nothing marks where a bin came from. With four players shuttling
    /// bins to a truck, "which gap does this one go back in" becomes a real question.
    ///
    /// Deliberately styled differently from DebugEmptyZone: that's a volume you walk
    /// into, this is a slot you place something on. Warm amber while its bin is away,
    /// dim green once it's back.
    ///
    /// Unlike the empty zone, this is NOT throwaway - some version of it survives into
    /// the real game. It's the only feedback telling a player a house is finished.
    /// </summary>
    public class BinHomeMarker : MonoBehaviour
    {
        [Header("Binding")]
        [Tooltip("The bin that belongs in this slot. Auto-assigned by the setup menu.\n\n" +
                 "One marker per bin - they're paired, not pooled, so a bin returned to " +
                 "the wrong slot correctly reads as still missing.")]
        [SerializeField] private Collectable bin;

        [Header("Detection")]
        [Tooltip("How close the bin must be to count as home, in metres. Default 0.7.\n\n" +
                 "Measured horizontally only, so a bin resting slightly high or low still " +
                 "counts.\n" +
                 "Higher = forgiving, bins snap 'home' from a stride away.\n" +
                 "Lower (0.3) = fussy, players have to place it neatly.")]
        [SerializeField] private float homeRadius = 0.7f;

        [Tooltip("Seconds between checks. Default 0.15.\n\n" +
                 "No reason to test a distance every frame for something a player takes " +
                 "seconds to carry. Keeps eight markers off the per-frame budget.")]
        [SerializeField] private float checkInterval = 0.15f;

        [Header("Appearance")]
        [Tooltip("Glow while the bin is away and needs returning. Default amber.\n\n" +
                 "Deliberately not blue - blue is the empty zone, and two similar colours " +
                 "meaning different things is worse than no colour at all.")]
        [SerializeField] private Color awayColour = new Color(1f, 0.55f, 0.12f);

        [Tooltip("Glow once the bin is back in place. Default dim green.\n\n" +
                 "Dim on purpose: a finished house should recede so your eye is drawn to " +
                 "the ones still outstanding.")]
        [SerializeField] private Color homeColour = new Color(0.2f, 0.6f, 0.3f);

        [Tooltip("Brightness multiplier on the glow. Default 2.2.\n\n" +
                 "Needs to carry against a pale concrete sidewalk in daylight.")]
        [SerializeField] private float glowIntensity = 2.2f;

        [Tooltip("How quickly the marker changes colour, in units per second. Default 6.\n\n" +
                 "Fading rather than snapping stops the marker flickering when a bin is " +
                 "wobbling right on the edge of Home Radius.")]
        [SerializeField] private float colourLerpSpeed = 6f;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Color _currentColour;
        private float _nextCheckTime;

        /// <summary>True while this marker's bin is sitting in its slot.</summary>
        public bool BinIsHome { get; private set; }

        /// <summary>
        /// Raised whenever BinIsHome flips, passing this marker.
        ///
        /// RouteManager listens to this rather than polling every bin every frame - a bin
        /// only arrives or leaves a handful of times per route.
        /// </summary>
        public event Action<BinHomeMarker> HomeStateChanged;

        /// <summary>The bin this slot belongs to. Null if never assigned.</summary>
        public Collectable Bin => bin;

        private void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>();
            _block = new MaterialPropertyBlock();

            BinIsHome = EvaluateHome();
            _currentColour = BinIsHome ? homeColour : awayColour;
            ApplyGlow(_currentColour);
        }

        private void Update()
        {
            if (Time.time >= _nextCheckTime)
            {
                _nextCheckTime = Time.time + checkInterval;

                bool nowHome = EvaluateHome();
                if (nowHome != BinIsHome)
                {
                    BinIsHome = nowHome;
                    HomeStateChanged?.Invoke(this);
                }
            }

            Color target = BinIsHome ? homeColour : awayColour;

            if (_currentColour != target)
            {
                _currentColour = Color.Lerp(_currentColour, target, colourLerpSpeed * Time.deltaTime);
                ApplyGlow(_currentColour);
            }
        }

        private bool EvaluateHome()
        {
            if (bin == null) return false;

            // A carried bin is never home, even if the player happens to be standing on
            // the slot. Otherwise the marker would flick green as someone walks past.
            if (bin.IsHeld) return false;

            Vector3 offset = bin.transform.position - transform.position;
            offset.y = 0f;   // horizontal only

            return offset.sqrMagnitude <= homeRadius * homeRadius;
        }

        private void ApplyGlow(Color colour)
        {
            if (_renderers == null) return;

            Color emission = colour * glowIntensity;

            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor("_BaseColor", colour);
                _block.SetColor("_EmissionColor", emission);
                r.SetPropertyBlock(_block);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = BinIsHome ? Color.green : new Color(1f, 0.55f, 0.12f);
            Gizmos.DrawWireSphere(transform.position, homeRadius);

            if (bin != null)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawLine(transform.position, bin.transform.position);
            }
        }
    }
}
