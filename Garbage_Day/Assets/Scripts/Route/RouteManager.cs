using System;
using System.Collections.Generic;
using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Collect;

namespace GarbageDay.Route
{
    /// <summary>
    /// Tracks how much of the street has been collected.
    ///
    /// Tracks bins and bags together. Neither type is named anywhere below - the route
    /// asks the shared Collectable contract whether a thing has been delivered and
    /// whether it still needs putting back, which is what let bags arrive without this
    /// file growing a single branch.
    ///
    /// A bin counts only once it has been BOTH emptied AND returned to its kerbside slot.
    /// A bag counts the moment it goes into the truck, because there is no empty bag left
    /// to return - that falls out of NeedsReturn, not out of a special case.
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
        [Tooltip("Find every bin AND bag in the scene automatically at startup. " +
                 "Default ON.\n\n" +
                 "Only things that start as work count toward the route - an already-empty " +
                 "bin or an already-collected bag is scenery. That's also how you'd stage " +
                 "a shorter test round without deleting anything.")]
        [SerializeField] private bool autoFindBins = true;

        [Tooltip("Everything making up this route - bins and bags together. Filled " +
                 "automatically when Auto Find Bins is on. Editing at runtime won't " +
                 "re-subscribe.\n\n" +
                 "One list rather than one per type, because the route doesn't care what " +
                 "a thing is - only whether it's been delivered and whether it still " +
                 "needs putting back.")]
        [SerializeField] private List<Collectable> requiredBins = new List<Collectable>();

        [Header("Rules")]
        [Tooltip("Require bins to be returned to their kerbside slot, not just emptied. " +
                 "Default ON.\n\n" +
                 "Bags ignore this entirely - the whole bag goes into the truck, so there " +
                 "is nothing left to return.\n\n" +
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

        // A set, not a counter, so nothing can be counted twice. Collectable.TryDeliver
        // already guarantees one Delivered event each, but the route total is the number
        // players will argue about - worth being certain in two independent places.
        private readonly HashSet<Collectable> _collected = new HashSet<Collectable>();
        private readonly Dictionary<Collectable, BinHomeMarker> _markers =
            new Dictionary<Collectable, BinHomeMarker>();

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

            foreach (Collectable bin in requiredBins)
            {
                if (bin == null) continue;

                bin.Delivered += HandleBinEmptied;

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
            foreach (Collectable bin in requiredBins)
            {
                if (bin == null) continue;

                bin.Delivered -= HandleBinEmptied;

                if (_markers.TryGetValue(bin, out BinHomeMarker marker) && marker != null)
                    marker.HomeStateChanged -= HandleHomeStateChanged;
            }
        }

        private void GatherBins()
        {
            requiredBins.Clear();

            Collectable[] all = FindObjectsByType<Collectable>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (Collectable bin in all)
            {
                if (bin != null && bin.StartsAsWork) requiredBins.Add(bin);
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

        private void HandleBinEmptied(Collectable bin) => Evaluate();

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

            foreach (Collectable bin in requiredBins)
            {
                if (bin == null) continue;
                if (_collected.Contains(bin)) continue;

                if (!bin.IsDelivered) continue;

                if (IsBackInSlot(bin))
                {
                    if (_collected.Add(bin))
                    {
                        changed = true;
                        if (logProgress)
                            Debug.Log($"[Route] {_collected.Count} / {Required} - " +
                                      $"'{bin.name}' collected.", bin);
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

        private bool IsBackInSlot(Collectable bin)
        {
            // A bag is gone the moment it's collected - there is no empty bag to put
            // back. Asking the shared contract rather than testing the type is what
            // keeps this method from needing to know bags exist.
            if (!bin.NeedsReturn) return true;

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

            foreach (Collectable bin in requiredBins)
            {
                if (bin != null) bin.ResetForRoute();
            }

            if (logProgress) Debug.Log($"[Route] Reset. 0 / {Required}", this);
            ProgressChanged?.Invoke(Collected, Required, AwaitingReturn);
        }
    }
}
