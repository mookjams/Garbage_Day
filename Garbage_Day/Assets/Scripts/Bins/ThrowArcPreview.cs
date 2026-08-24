using System.Collections.Generic;
using UnityEngine;
using GarbageDay.Interaction;

namespace GarbageDay.Bins
{
    /// <summary>
    /// Draws where a charged bin would land.
    ///
    /// Without this the throw is guesswork, and guesswork isn't skill - you can't get
    /// better at something you can't see. The arc turns "throw and hope" into "read the
    /// arc, adjust, commit", which is the loop that makes a mechanic worth practising.
    ///
    /// The path is a genuine simulation of what the physics engine will do, not an
    /// approximation: it takes the exact launch velocity from PlayerCarry (which accounts
    /// for the bin's mass and its current motion) and integrates under Physics.gravity in
    /// small steps, line-casting between them to find the first thing it hits.
    ///
    /// Bins have no linear damping, so plain ballistics matches reality here. If drag is
    /// ever added to bins, this will start to lie and would need the same drag applied.
    /// </summary>
    public class ThrowArcPreview : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Whose throw to preview. Leave EMPTY to use the PlayerCarry on this " +
                 "object or its parents.")]
        [SerializeField] private PlayerCarry carry;

        [Tooltip("The line that draws the arc. Auto-assigned to the LineRenderer on this " +
                 "object.")]
        [SerializeField] private LineRenderer line;

        [Tooltip("Marker placed where the arc first hits something. Optional - the arc " +
                 "still draws without it, you just lose the landing spot.")]
        [SerializeField] private Transform impactMarker;

        [Header("Simulation")]
        [Tooltip("Seconds between simulated points. Default 0.045.\n\n" +
                 "Smaller = smoother curve and more accurate collisions, at more " +
                 "line-casts per frame.\n" +
                 "Larger (0.1) = visibly faceted, and the arc can tunnel through thin " +
                 "geometry like the hopper frame.")]
        [SerializeField] private float timeStep = 0.045f;

        [Tooltip("Maximum points in the arc. Default 60.\n\n" +
                 "At the default step that's 2.7 seconds of flight, well beyond any throw " +
                 "you can charge. It only matters for a throw aimed at the sky.")]
        [SerializeField] private int maxPoints = 60;

        [Tooltip("Distance the arc travels before collisions start being tested, in " +
                 "metres. Default 0.7.\n\n" +
                 "The bin is the thing being thrown, so without this the very first cast " +
                 "hits it and reports a landing distance of zero.\n\n" +
                 "Note this skips COLLISION only - the arc is still simulated from the " +
                 "bin's true position. Starting the simulation further forward instead " +
                 "would shift the whole curve and quietly overestimate the range, which " +
                 "makes the arc a liar.\n\n" +
                 "Must comfortably exceed half the bin's depth (0.34).")]
        [SerializeField] private float selfClearanceDistance = 0.7f;

        [Tooltip("Points closer than this to the camera aren't drawn, in metres. " +
                 "Default 1.4.\n\n" +
                 "Purely visual. The first stretch of the arc is behind the bin and your " +
                 "own arms, where it's occluded and useless anyway. Trimming it means the " +
                 "line appears to emerge from behind the bin instead of stabbing through it.\n\n" +
                 "0 draws the whole arc from the bin outward.")]
        [SerializeField] private float minDrawDistanceFromCamera = 1.4f;

        [Tooltip("What the arc can land on.\n\n" +
                 "Should exclude the Player layer, or the arc stops on your own capsule " +
                 "whenever you aim downward.")]
        [SerializeField] private LayerMask collisionLayers = ~0;

        [Header("Appearance")]
        [Tooltip("Arc colour at minimum charge. Default pale blue.")]
        [SerializeField] private Color weakColour = new Color(0.55f, 0.8f, 1f, 0.65f);

        [Tooltip("Arc colour at full charge. Default hot amber.\n\n" +
                 "Colour carries the power reading as well as the meter does, and you're " +
                 "looking at the arc, not the HUD.")]
        [SerializeField] private Color strongColour = new Color(1f, 0.55f, 0.1f, 0.95f);

        [Tooltip("Line width in metres. Default 0.06.")]
        [SerializeField] private float lineWidth = 0.06f;

        private readonly List<Vector3> _points = new List<Vector3>();
        private Camera _camera;

        private void Awake()
        {
            if (carry == null) carry = GetComponentInParent<PlayerCarry>();
            if (line == null) line = GetComponent<LineRenderer>();

            _camera = Camera.main;

            if (line != null)
            {
                line.useWorldSpace = true;
                line.widthMultiplier = lineWidth;
                line.positionCount = 0;
            }

            Hide();
        }

        private void LateUpdate()
        {
            // LateUpdate, not Update: the camera has finished moving by now, so the arc
            // matches where you're actually looking this frame rather than lagging it.
            if (carry == null || line == null || !carry.IsCharging || carry.Held == null)
            {
                Hide();
                return;
            }

            Simulate();
            Draw();
        }

        private void Simulate()
        {
            _points.Clear();

            Rigidbody body = carry.Held.Body;
            if (body == null) return;

            Vector3 velocity = carry.GetPredictedLaunchVelocity();
            Vector3 gravity = Physics.gravity;

            // Simulated from the bin's TRUE position, so the predicted landing is honest.
            Vector3 position = body.position;
            _points.Add(position);

            float travelled = 0f;

            for (int i = 1; i < maxPoints; i++)
            {
                // Standard kinematics per step, matching how the solver integrates.
                Vector3 next = position + velocity * timeStep + 0.5f * gravity * (timeStep * timeStep);
                velocity += gravity * timeStep;

                float stepLength = Vector3.Distance(position, next);

                // Collisions are ignored until we're clear of the bin itself - it's the
                // projectile, not an obstacle.
                if (travelled > selfClearanceDistance &&
                    Physics.Linecast(position, next, out RaycastHit hit,
                                     collisionLayers, QueryTriggerInteraction.Ignore))
                {
                    _points.Add(hit.point);
                    ShowImpact(hit.point, hit.normal);
                    return;
                }

                travelled += stepLength;
                _points.Add(next);
                position = next;
            }

            // Ran out of points without hitting anything - a throw into the sky.
            HideImpact();
        }

        private void Draw()
        {
            // Trim the near stretch that sits behind the bin and your arms. It's occluded
            // and unreadable there, and drawing it makes the line look like it's stabbing
            // through the thing you're holding.
            int start = GetFirstVisiblePointIndex();
            int count = _points.Count - start;

            if (count < 2)
            {
                Hide();
                return;
            }

            line.positionCount = count;
            for (int i = 0; i < count; i++) line.SetPosition(i, _points[start + i]);

            Color colour = Color.Lerp(weakColour, strongColour, carry.ChargeNormalized);
            line.startColor = colour;
            line.endColor = new Color(colour.r, colour.g, colour.b, colour.a * 0.35f);
            line.widthMultiplier = lineWidth;

            if (!line.enabled) line.enabled = true;
        }

        /// <summary>
        /// Index of the first arc point far enough from the camera to be worth drawing.
        ///
        /// Always leaves at least two points, so a throw aimed at your own feet still
        /// draws something rather than blinking out entirely.
        /// </summary>
        private int GetFirstVisiblePointIndex()
        {
            if (_camera == null || minDrawDistanceFromCamera <= 0f) return 0;

            float sqrMin = minDrawDistanceFromCamera * minDrawDistanceFromCamera;
            Vector3 eye = _camera.transform.position;

            int index = 0;
            while (index < _points.Count - 2 &&
                   (_points[index] - eye).sqrMagnitude < sqrMin)
            {
                index++;
            }

            return index;
        }

        private void ShowImpact(Vector3 point, Vector3 normal)
        {
            if (impactMarker == null) return;

            impactMarker.position = point + normal * 0.02f;

            // Lie flat against whatever was hit, so it reads as a mark on the ground
            // rather than a floating token.
            impactMarker.rotation = Quaternion.LookRotation(normal) * Quaternion.Euler(90f, 0f, 0f);

            if (!impactMarker.gameObject.activeSelf) impactMarker.gameObject.SetActive(true);
        }

        private void HideImpact()
        {
            if (impactMarker != null && impactMarker.gameObject.activeSelf)
                impactMarker.gameObject.SetActive(false);
        }

        private void Hide()
        {
            if (line != null && line.enabled)
            {
                line.positionCount = 0;
                line.enabled = false;
            }

            HideImpact();
        }
    }
}
