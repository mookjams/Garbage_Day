using System;
using System.Collections.Generic;
using UnityEngine;
using GarbageDay.Bins;

namespace GarbageDay.Route
{
    /// <summary>
    /// Tracks how much of the street has been collected.
    ///
    /// A bin counts only once it has been BOTH emptied AND returned to its kerbside slot.
    /// Emptying alone isn't the job - step 8 of the loop is "players return bins", and if
    /// the counter ticked on emptying, returning would be unrewarded busywork that
    /// players would correctly learn to skip.
    ///
    /// The obvious risk in that rule is confusion: you empty a bin, the counter doesn't
    /// move, and you assume it's broken. So AwaitingReturn is exposed separately and the
    /// HUD shows it, turning a silent non-event into an explicit "1 bin still to put back".
    ///
    /// Everything is event-driven. Bins raise Emptied, markers raise HomeStateChanged,
    /// and both are rare - a handful of times per route - so nothing polls.
    ///
    /// Bins are gathered in Start, not Awake: each bin sets its own state in Awake, and
    /// Unity gives no ordering guarantee between two Awakes, so asking a bin whether it
    /// is Full during Awake is a coin flip.
    /// </summary>
    public class RouteManager : MonoBehaviour
    {
        [Header("Bins")]
        [Tooltip("Find every bin in the scene automatically at startup. Default ON.\n\n" +
                 "Only bins that START full count toward the route - a bin left empty in " +
                 "the scene is scenery, not work. That's also how you'd stage a shorter " +
                 "test round without deleting bins.")]
        [SerializeField] private bool autoFindBins = true;

        [Tooltip("The bins making up this route. Filled automatically when Auto Find Bins " +
                 "is on. Editing at runtime won't re-subscribe.")]
        [SerializeField] private List<GarbageBin> requiredBins = new List<GarbageBin>();

        [Header("Rules")]
        [Tooltip("Require bins to be returned to their kerbside slot, not just emptied. " +
                 "Default ON.\n\n" +
                 "ON  = a bin counts only once emptied AND back in its marker. Makes the " +
                 "return trip part of the job.\n" +
                 "OFF = counts the moment it's emptied, and the walk back is optional.\n\n" +
                 "A bin with no home marker always counts on emptying alone, whatever " +
                 "this is set to - otherwise it could never be completed.")]
        [SerializeField] private bool requireReturnToSlot = true;

        [Header("Debug")]
        [Tooltip("Logs each collection, each bin awaiting return, and route completion. " +
                 "Default ON.")]
        [SerializeField] private bool logProgress = true;

        // A set, not a counter, so a bin can never be counted twice. GarbageBin.TryEmpty
        // already guarantees one Emptied event per bin, but the route total is the number
        // players will argue about - worth being certain in two independent places.
        private readonly HashSet<GarbageBin> _collected = new HashSet<GarbageBin>();
        private readonly Dictionary<GarbageBin, BinHomeMarker> _markers =
            new Dictionary<GarbageBin, BinHomeMarker>();

        /// <summary>Bins emptied AND returned.</summary>
        public int Collected => _collected.Count;

        /// <summary>Bins needed for this route.</summary>
        public int Required => requiredBins.Count;

        /// <summary>Bins emptied but not yet back in their slot.</summary>
        public int AwaitingReturn { get; private set; }

        public bool IsComplete { get; private set; }

        /// <summary>Raised on any change, with (collected, required, awaitingReturn).</summary>
        public event Action<int, int, int> ProgressChanged;

        /// <summary>Raised once, when the last required bin is emptied and returned.</summary>
        public event Action RouteCompleted;

        private void Start()
        {
            if (autoFindBins) GatherBins();

            MapMarkersToBins();

            foreach (GarbageBin bin in requiredBins)
            {
                if (bin == null) continue;

                bin.Emptied += HandleBinEmptied;

                if (_markers.TryGetValue(bin, out BinHomeMarker marker) && marker != null)
                    marker.HomeStateChanged += HandleHomeStateChanged;
            }

            if (logProgress)
                Debug.Log($"[Route] Tracking {Required} bins. " +
                          $"Return required: {requireReturnToSlot}.", this);

            Evaluate();
        }

        private void OnDestroy()
        {
            foreach (GarbageBin bin in requiredBins)
            {
                if (bin == null) continue;

                bin.Emptied -= HandleBinEmptied;

                if (_markers.TryGetValue(bin, out BinHomeMarker marker) && marker != null)
                    marker.HomeStateChanged -= HandleHomeStateChanged;
            }
        }

        private void GatherBins()
        {
            requiredBins.Clear();

            GarbageBin[] all = FindObjectsByType<GarbageBin>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (GarbageBin bin in all)
            {
                if (bin != null && bin.IsFull) requiredBins.Add(bin);
            }

            // Sorted so the list reads in street order in the Inspector.
            requiredBins.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        }

        private void MapMarkersToBins()
        {
            _markers.Clear();

            BinHomeMarker[] markers = FindObjectsByType<BinHomeMarker>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (BinHomeMarker marker in markers)
            {
                if (marker != null && marker.Bin != null)
                    _markers[marker.Bin] = marker;
            }
        }

        private void HandleBinEmptied(GarbageBin bin) => Evaluate();

        private void HandleHomeStateChanged(BinHomeMarker marker) => Evaluate();

        /// <summary>
        /// Recomputes the whole route from current state.
        ///
        /// Cheaper than it looks - eight bins, and only on discrete events. Recomputing
        /// wholesale rather than incrementing per event means the count can never drift
        /// out of step with reality, which is exactly the failure this counter must not
        /// have.
        /// </summary>
        private void Evaluate()
        {
            int awaiting = 0;
            bool changed = false;

            foreach (GarbageBin bin in requiredBins)
            {
                if (bin == null) continue;
                if (_collected.Contains(bin)) continue;

                if (!bin.IsEmpty) continue;

                if (IsBackInSlot(bin))
                {
                    if (_collected.Add(bin))
                    {
                        changed = true;
                        if (logProgress)
                            Debug.Log($"[Route] {_collected.Count} / {Required} - " +
                                      $"'{bin.name}' emptied and returned.", bin);
                    }
                }
                else
                {
                    awaiting++;
                }
            }

            if (awaiting != AwaitingReturn)
            {
                AwaitingReturn = awaiting;
                changed = true;
            }

            if (!changed) return;

            ProgressChanged?.Invoke(Collected, Required, AwaitingReturn);

            if (!IsComplete && Required > 0 && Collected >= Required)
            {
                IsComplete = true;
                if (logProgress) Debug.Log("[Route] ROUTE COMPLETE", this);
                RouteCompleted?.Invoke();
            }
        }

        private bool IsBackInSlot(GarbageBin bin)
        {
            if (!requireReturnToSlot) return true;

            // No marker means nothing to return to. Counting on emptying alone is the
            // only sane fallback - otherwise that bin could never be completed.
            if (!_markers.TryGetValue(bin, out BinHomeMarker marker) || marker == null)
                return true;

            return marker.BinIsHome;
        }

        /// <summary>
        /// Clears progress and refills every bin. The only way to run the route twice
        /// without reloading the scene.
        /// </summary>
        [ContextMenu("Debug: Reset Route")]
        public void ResetRoute()
        {
            _collected.Clear();
            IsComplete = false;
            AwaitingReturn = 0;

            foreach (GarbageBin bin in requiredBins)
            {
                if (bin != null) bin.Refill();
            }

            if (logProgress) Debug.Log($"[Route] Reset. 0 / {Required}", this);
            ProgressChanged?.Invoke(Collected, Required, AwaitingReturn);
        }
    }
}
